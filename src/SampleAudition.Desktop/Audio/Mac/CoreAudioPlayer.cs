using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Threading;
using NAudio.Wave;
using SampleAudition.Core.Playback;
using static SampleAudition.Desktop.Audio.Mac.CoreAudioInterop;

namespace SampleAudition.Desktop.Audio.Mac;

/// <summary>
/// Plays files on macOS through the default-output Audio Unit, which always renders to the
/// system's current default device and moves to the new one when the user switches outputs.
/// Decoding is done by <see cref="MacAudioFileReader"/>; the unit resamples to the device rate.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe class CoreAudioPlayer : IAudioPlayer
{
    private ActivePlayback? _current;
    private int _generation;
    private float _volume = 1f;
    private bool _loop;

    public event EventHandler<PlaybackEndedEventArgs>? PlaybackEnded;

    public Task<IPreparedAudio> PrepareAsync(string path, CancellationToken cancellationToken) =>
        Task.Run<IPreparedAudio>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new PreparedAudio(path, new MacAudioFileReader(path));
        }, cancellationToken);

    public Task StartAsync(IPreparedAudio audio, TimeSpan startPosition)
    {
        var prepared = (PreparedAudio)audio;
        Stop();
        int generation = _generation;

        try
        {
            var reader = prepared.Reader;
            if (startPosition > TimeSpan.Zero && startPosition < reader.TotalTime) reader.CurrentTime = startPosition;

            var looping = new LoopingSampleProvider(reader, () => reader.Position = 0) { Loop = _loop };
            var state = new RenderState(new StereoSampleProvider(looping), _volume);
            state.Ended += () => Dispatcher.UIThread.Post(() => OnPlaybackEnded(generation, state.Error));

            _current = ActivePlayback.Start(prepared, looping, state, reader.SampleRate);
        }
        catch
        {
            prepared.Dispose();
            throw;
        }
        return Task.CompletedTask;
    }

    public void Stop()
    {
        _generation++;
        var current = _current;
        _current = null;
        current?.Dispose();
    }

    private void OnPlaybackEnded(int generation, Exception? error)
    {
        // Ignore ends from an earlier sample that was already replaced or stopped.
        if (generation != _generation) return;
        Stop();
        PlaybackEnded?.Invoke(this, new PlaybackEndedEventArgs(error));
    }

    public TimeSpan Position => _current?.Prepared.Reader.CurrentTime ?? TimeSpan.Zero;

    public TimeSpan Duration => _current?.Prepared.Reader.TotalTime ?? TimeSpan.Zero;

    public void Seek(TimeSpan position)
    {
        if (_current is not { } current) return;
        var total = current.Prepared.Reader.TotalTime;
        current.Prepared.Reader.CurrentTime = position < TimeSpan.Zero ? TimeSpan.Zero : position > total ? total : position;
    }

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            if (_current is not null) _current.State.Volume = _volume;
        }
    }

    public bool Loop
    {
        get => _loop;
        set
        {
            _loop = value;
            if (_current is not null) _current.Looping.Loop = value;
        }
    }

    public void Dispose() => Stop();

    // ---------------------------------------------------------------- Render thread

    /// <summary>Everything the real-time render callback touches. Reached through a GCHandle.</summary>
    private sealed class RenderState(ISampleProvider source, float volume)
    {
        private int _ended;

        public ISampleProvider Source { get; } = source;
        public volatile float Volume = volume;
        public Exception? Error { get; private set; }
        public bool HasEnded => Volatile.Read(ref _ended) != 0;

        /// <summary>Raised once, on the audio thread, when the source runs out or fails.</summary>
        public event Action? Ended;

        public void SignalEnd(Exception? error)
        {
            if (Interlocked.Exchange(ref _ended, 1) != 0) return;
            Error = error;
            Ended?.Invoke();
        }
    }

    /// <summary>Called by Core Audio on its real-time thread whenever the device needs more audio.</summary>
    [UnmanagedCallersOnly]
    private static int Render(void* refCon, uint* actionFlags, void* timeStamp, uint busNumber, uint frameCount, AudioBufferList* data)
    {
        if (data->NumberBuffers != 1) return 0;
        var output = new Span<float>(data->Buffer0.Data, (int)(data->Buffer0.DataByteSize / sizeof(float)));
        int filled = 0;

        if (GCHandle.FromIntPtr((IntPtr)refCon).Target is RenderState { HasEnded: false } state)
        {
            Exception? error = null;
            try
            {
                while (filled < output.Length)
                {
                    int read = state.Source.Read(output[filled..]);
                    if (read <= 0) break;
                    filled += read;
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }

            float volume = state.Volume;
            if (volume != 1f)
            {
                for (int i = 0; i < filled; i++) output[i] *= volume;
            }
            if (filled < output.Length) state.SignalEnd(error);
        }

        output[filled..].Clear();
        if (filled == 0) *actionFlags |= AudioUnitRenderAction_OutputIsSilence;
        return 0;
    }

    // ---------------------------------------------------------------- Output unit lifetime

    private sealed class ActivePlayback : IDisposable
    {
        private IntPtr _unit;
        private GCHandle _stateHandle;

        private ActivePlayback(PreparedAudio prepared, LoopingSampleProvider looping, RenderState state)
        {
            Prepared = prepared;
            Looping = looping;
            State = state;
        }

        public PreparedAudio Prepared { get; }
        public LoopingSampleProvider Looping { get; }
        public RenderState State { get; }

        public static ActivePlayback Start(PreparedAudio prepared, LoopingSampleProvider looping, RenderState state, double sampleRate)
        {
            var playback = new ActivePlayback(prepared, looping, state);
            try
            {
                playback.Open(sampleRate);
            }
            catch
            {
                playback.CloseUnit();
                throw;
            }
            return playback;
        }

        private void Open(double sampleRate)
        {
            var description = new AudioComponentDescription
            {
                ComponentType = AudioUnitType_Output,
                ComponentSubType = AudioUnitSubType_DefaultOutput,
                ComponentManufacturer = AudioUnitManufacturer_Apple,
            };
            IntPtr component = AudioComponentFindNext(IntPtr.Zero, &description);
            if (component == IntPtr.Zero) throw new IOException("No audio output is available.");

            Check(AudioComponentInstanceNew(component, out _unit), "AudioComponentInstanceNew");

            // We always feed interleaved float stereo at the file's rate; the unit converts to the device format.
            var format = AudioStreamBasicDescription.Float32(sampleRate, channels: 2);
            Check(AudioUnitSetProperty(_unit, AudioUnitProperty_StreamFormat, AudioUnitScope_Input, 0,
                &format, (uint)sizeof(AudioStreamBasicDescription)), "Set output format");

            _stateHandle = GCHandle.Alloc(State);
            var callback = new AURenderCallbackStruct
            {
                InputProc = &Render,
                InputProcRefCon = (void*)GCHandle.ToIntPtr(_stateHandle),
            };
            Check(AudioUnitSetProperty(_unit, AudioUnitProperty_SetRenderCallback, AudioUnitScope_Input, 0,
                &callback, (uint)sizeof(AURenderCallbackStruct)), "Set render callback");

            Check(AudioUnitInitialize(_unit), "AudioUnitInitialize");
            Check(AudioOutputUnitStart(_unit), "AudioOutputUnitStart");
        }

        /// <summary>Stops the device first (no more callbacks after this returns), then releases everything.</summary>
        private void CloseUnit()
        {
            if (_unit != IntPtr.Zero)
            {
                AudioOutputUnitStop(_unit);
                AudioUnitUninitialize(_unit);
                AudioComponentInstanceDispose(_unit);
                _unit = IntPtr.Zero;
            }
            if (_stateHandle.IsAllocated) _stateHandle.Free();
        }

        public void Dispose()
        {
            CloseUnit();
            Prepared.Dispose();
        }
    }

    private sealed class PreparedAudio(string path, MacAudioFileReader reader) : IPreparedAudio
    {
        public string Path { get; } = path;
        public MacAudioFileReader Reader { get; } = reader;
        public TimeSpan Duration => Reader.TotalTime;
        public void Dispose() => Reader.Dispose();
    }
}
