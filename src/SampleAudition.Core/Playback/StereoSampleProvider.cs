using NAudio.Wave;

namespace SampleAudition.Core.Playback;

/// <summary>
/// Presents any source as stereo: mono is copied to both channels, stereo passes through,
/// and multichannel files keep their first two channels (front left/right in WAV/AIFF/FLAC channel order).
/// Used by the macOS output, which is fed a fixed stereo stream so channel mapping never depends on the device.
/// </summary>
public sealed class StereoSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _sourceChannels;
    private float[] _scratch = [];

    public StereoSampleProvider(ISampleProvider source)
    {
        _source = source;
        _sourceChannels = Math.Max(1, source.WaveFormat.Channels);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        if (_sourceChannels == 2) return _source.Read(buffer[..(buffer.Length & ~1)]);

        int frames = buffer.Length / 2;
        int needed = frames * _sourceChannels;
        // Grows once to the largest buffer the output asks for, then stays allocation-free.
        if (_scratch.Length < needed) _scratch = new float[needed];

        int read = _source.Read(_scratch.AsSpan(0, needed));
        int framesRead = read / _sourceChannels;
        for (int f = 0; f < framesRead; f++)
        {
            int s = f * _sourceChannels;
            buffer[f * 2] = _scratch[s];
            buffer[f * 2 + 1] = _sourceChannels == 1 ? _scratch[s] : _scratch[s + 1];
        }
        return framesRead * 2;
    }
}
