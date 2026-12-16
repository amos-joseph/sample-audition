using System.Runtime.Versioning;
using NAudio.Wave;
using static SampleAudition.Desktop.Audio.Mac.CoreAudioInterop;

namespace SampleAudition.Desktop.Audio.Mac;

/// <summary>
/// Decodes a file with macOS's ExtAudioFile (WAV, AIFF, MP3 and FLAC are all built in)
/// to interleaved 32-bit float at the file's own sample rate and channel count.
/// Thread-safe: playback reads on the audio thread while the UI seeks and polls the position.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe class MacAudioFileReader : ISampleProvider, IDisposable
{
    private readonly Lock _lock = new();
    private readonly int _channels;
    private IntPtr _file;

    public MacAudioFileReader(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("The file no longer exists.", path);

        IntPtr url = CreateFileUrl(path);
        try
        {
            Check(ExtAudioFileOpenURL(url, out _file), "ExtAudioFileOpenURL");
        }
        finally
        {
            CFRelease(url);
        }

        try
        {
            AudioStreamBasicDescription fileFormat;
            uint size = (uint)sizeof(AudioStreamBasicDescription);
            Check(ExtAudioFileGetProperty(_file, ExtAudioFileProperty_FileDataFormat, ref size, &fileFormat), "Read file format");
            if (fileFormat.SampleRate <= 0 || fileFormat.ChannelsPerFrame == 0)
                throw new InvalidDataException("The file has no audio.");

            _channels = (int)fileFormat.ChannelsPerFrame;
            var clientFormat = AudioStreamBasicDescription.Float32(fileFormat.SampleRate, _channels);
            Check(ExtAudioFileSetProperty(_file, ExtAudioFileProperty_ClientDataFormat, (uint)sizeof(AudioStreamBasicDescription), &clientFormat),
                "Set decode format");

            long frames;
            size = sizeof(long);
            Check(ExtAudioFileGetProperty(_file, ExtAudioFileProperty_FileLengthFrames, ref size, &frames), "Read length");

            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat((int)Math.Round(fileFormat.SampleRate), _channels);
            SampleRate = fileFormat.SampleRate;
            LengthFrames = Math.Max(0, frames);
        }
        catch
        {
            ExtAudioFileDispose(_file);
            _file = IntPtr.Zero;
            throw;
        }
    }

    public WaveFormat WaveFormat { get; }

    public double SampleRate { get; }

    /// <summary>Length in sample frames. For MP3 this can be a close estimate.</summary>
    public long LengthFrames { get; }

    public TimeSpan TotalTime => TimeSpan.FromSeconds(LengthFrames / SampleRate);

    /// <summary>Read position in frames.</summary>
    public long Position
    {
        get
        {
            lock (_lock)
            {
                if (_file == IntPtr.Zero) return 0;
                return ExtAudioFileTell(_file, out long frame) == 0 ? frame : 0;
            }
        }
        set
        {
            lock (_lock)
            {
                if (_file == IntPtr.Zero) return;
                Check(ExtAudioFileSeek(_file, Math.Clamp(value, 0, LengthFrames)), "ExtAudioFileSeek");
            }
        }
    }

    public TimeSpan CurrentTime
    {
        get => TimeSpan.FromSeconds(Position / SampleRate);
        set => Position = (long)(value.TotalSeconds * SampleRate);
    }

    public int Read(Span<float> buffer)
    {
        uint frames = (uint)(buffer.Length / _channels);
        if (frames == 0) return 0;

        lock (_lock)
        {
            if (_file == IntPtr.Zero) return 0;
            fixed (float* p = buffer)
            {
                var list = new AudioBufferList
                {
                    NumberBuffers = 1,
                    Buffer0 = new CoreAudioInterop.AudioBuffer
                    {
                        NumberChannels = (uint)_channels,
                        DataByteSize = frames * (uint)_channels * sizeof(float),
                        Data = p,
                    },
                };
                Check(ExtAudioFileRead(_file, ref frames, &list), "ExtAudioFileRead");
            }
        }
        return (int)frames * _channels;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_file == IntPtr.Zero) return;
            ExtAudioFileDispose(_file);
            _file = IntPtr.Zero;
        }
    }
}
