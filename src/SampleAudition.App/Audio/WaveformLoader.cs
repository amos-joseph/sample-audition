using NAudio.Wave;
using SampleAudition.Core.Waveform;

namespace SampleAudition.App.Audio;

internal static class WaveformLoader
{
    /// <summary>Decodes the whole file and reduces it to peaks. Call from a background thread.</summary>
    public static WaveformPeaks Load(string path, CancellationToken cancellationToken)
    {
        using var reader = new AudioFileReader(path);
        // AudioFileReader outputs 32-bit float, so Length / (4 bytes * channels) is the frame count.
        long frames = reader.Length / (sizeof(float) * Math.Max(1, reader.WaveFormat.Channels));
        return WaveformPeaks.Compute(reader, frames, WaveformPeaks.DefaultBucketCount, cancellationToken);
    }
}
