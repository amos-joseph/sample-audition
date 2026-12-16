using NAudio.Wave;
using SampleAudition.Core.Playback;

namespace SampleAudition.Core.Tests;

public class StereoSampleProviderTests
{
    private sealed class ArraySource(float[] samples, int channels) : ISampleProvider
    {
        private int _position;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, channels);

        public int Read(Span<float> buffer)
        {
            int n = Math.Min(buffer.Length, samples.Length - _position);
            samples.AsSpan(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }
    }

    private static float[] ReadAll(ISampleProvider provider, int bufferSize = 64)
    {
        var result = new List<float>();
        var buffer = new float[bufferSize];
        int read;
        while ((read = provider.Read(buffer)) > 0) result.AddRange(buffer.AsSpan(0, read).ToArray());
        return [.. result];
    }

    [Fact]
    public void Mono_is_copied_to_both_channels()
    {
        var stereo = new StereoSampleProvider(new ArraySource([0.1f, 0.2f, 0.3f], 1));

        Assert.Equal(2, stereo.WaveFormat.Channels);
        Assert.Equal(44100, stereo.WaveFormat.SampleRate);
        Assert.Equal([0.1f, 0.1f, 0.2f, 0.2f, 0.3f, 0.3f], ReadAll(stereo));
    }

    [Fact]
    public void Stereo_passes_through_unchanged()
    {
        float[] samples = [0.1f, -0.1f, 0.2f, -0.2f];
        Assert.Equal(samples, ReadAll(new StereoSampleProvider(new ArraySource(samples, 2))));
    }

    [Fact]
    public void More_than_two_channels_keeps_the_first_two()
    {
        // Two frames of 4-channel audio (front L/R, then two others).
        var stereo = new StereoSampleProvider(new ArraySource([1, 2, 3, 4, 5, 6, 7, 8], 4));

        Assert.Equal([1f, 2f, 5f, 6f], ReadAll(stereo));
    }

    [Fact]
    public void Odd_sized_output_buffers_still_get_whole_frames()
    {
        var stereo = new StereoSampleProvider(new ArraySource([0.1f, 0.2f, 0.3f], 1));

        // A 3-sample buffer can only hold one whole stereo frame.
        Assert.Equal([0.1f, 0.1f, 0.2f, 0.2f, 0.3f, 0.3f], ReadAll(stereo, bufferSize: 3));
    }
}
