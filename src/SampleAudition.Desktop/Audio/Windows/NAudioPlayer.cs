using System.Runtime.Versioning;
using Avalonia.Threading;
using NAudio.Wave;
using SampleAudition.Core.Playback;

namespace SampleAudition.Desktop.Audio.Windows;

/// <summary>
/// Plays files through WASAPI shared mode on the default output device.
/// Uses automatic stream routing, so when the Windows default device changes (or is unplugged)
/// playback moves to the new default device without any code here.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class NAudioPlayer : IAudioPlayer
{
    /// <summary>Output buffer size. Lower means clicks start sounding sooner.</summary>
    private const int LatencyMilliseconds = 50;

    private WasapiPlayer? _output;
    private PreparedAudio? _current;
    private LoopingSampleProvider? _looping;
    private int _generation;
    private float _volume = 1f;
    private bool _loop;

    public event EventHandler<PlaybackEndedEventArgs>? PlaybackEnded;

    public Task<IPreparedAudio> PrepareAsync(string path, CancellationToken cancellationToken) =>
        // Decoders are created on a thread-pool (MTA) thread: Media Foundation readers
        // must not be created on the UI's STA thread and then read from the audio thread.
        Task.Run<IPreparedAudio>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new PreparedAudio(path, new AudioFileReader(path));
        }, cancellationToken);

    public async Task StartAsync(IPreparedAudio audio, TimeSpan startPosition)
    {
        var prepared = (PreparedAudio)audio;
        Stop();
        int generation = _generation;

        WasapiPlayer output;
        try
        {
            output = await new WasapiPlayerBuilder()
                .WithDefaultDeviceStreamRouting()
                .WithSharedMode()
                .WithLatency(LatencyMilliseconds)
                .BuildAsync();
        }
        catch
        {
            prepared.Dispose();
            throw;
        }

        if (generation != _generation)
        {
            // Stop() or another StartAsync() happened while the device was activating.
            await DisposeQuietlyAsync(output, prepared);
            return;
        }

        var reader = prepared.Reader;
        reader.Volume = _volume;
        if (startPosition > TimeSpan.Zero && startPosition < reader.TotalTime)
            reader.CurrentTime = startPosition;

        var looping = new LoopingSampleProvider(reader, () => reader.Position = 0) { Loop = _loop };
        try
        {
            output.Init(looping.ToWaveProvider());
        }
        catch
        {
            await DisposeQuietlyAsync(output, prepared);
            throw;
        }

        output.PlaybackStopped += (_, e) => Dispatcher.UIThread.Post(() => OnPlaybackStopped(generation, e.Exception));
        _output = output;
        _current = prepared;
        _looping = looping;
        output.Play();
    }

    public void Stop()
    {
        _generation++;
        var output = _output;
        var current = _current;
        _output = null;
        _current = null;
        _looping = null;

        if (output is not null) _ = DisposeQuietlyAsync(output, current);
        else current?.Dispose();
    }

    private void OnPlaybackStopped(int generation, Exception? error)
    {
        // Ignore the stop events caused by Stop() itself, or from an earlier sample.
        if (generation != _generation) return;
        Stop();
        PlaybackEnded?.Invoke(this, new PlaybackEndedEventArgs(error));
    }

    public TimeSpan Position => _current?.Reader.CurrentTime ?? TimeSpan.Zero;

    public TimeSpan Duration => _current?.Reader.TotalTime ?? TimeSpan.Zero;

    public void Seek(TimeSpan position)
    {
        if (_current is not { } current) return;
        var total = current.Reader.TotalTime;
        current.Reader.CurrentTime = position < TimeSpan.Zero ? TimeSpan.Zero : position > total ? total : position;
    }

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            if (_current is not null) _current.Reader.Volume = _volume;
        }
    }

    public bool Loop
    {
        get => _loop;
        set
        {
            _loop = value;
            if (_looping is not null) _looping.Loop = value;
        }
    }

    public void Dispose() => Stop();

    /// <summary>Stops the device without blocking the UI, then closes the file once nothing is reading it.</summary>
    private static async Task DisposeQuietlyAsync(WasapiPlayer output, PreparedAudio? audio)
    {
        try
        {
            await output.DisposeAsync();
        }
        catch
        {
            // A device that vanished mid-playback can fail to stop cleanly; nothing useful to do.
        }
        finally
        {
            audio?.Dispose();
        }
    }

    private sealed class PreparedAudio(string path, AudioFileReader reader) : IPreparedAudio
    {
        public string Path { get; } = path;
        public AudioFileReader Reader { get; } = reader;
        public TimeSpan Duration => Reader.TotalTime;
        public void Dispose() => Reader.Dispose();
    }
}
