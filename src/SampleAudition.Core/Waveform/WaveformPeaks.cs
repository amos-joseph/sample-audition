using NAudio.Wave;

namespace SampleAudition.Core.Waveform;

/// <summary>
/// A downsampled waveform: for each bucket, the minimum and maximum sample value across all channels.
/// Values are in the range [-1, 1].
/// </summary>
public sealed class WaveformPeaks
{
    public WaveformPeaks(float[] min, float[] max)
    {
        if (min.Length != max.Length) throw new ArgumentException("Min and max arrays must be the same length.");
        Min = min;
        Max = max;
    }

    public float[] Min { get; }
    public float[] Max { get; }
    public int BucketCount => Min.Length;

    /// <summary>Default resolution: enough for a full-width panel on a 4K screen.</summary>
    public const int DefaultBucketCount = 2048;

    /// <summary>
    /// Reads the whole of <paramref name="source"/> and reduces it to <paramref name="bucketCount"/> min/max pairs.
    /// <paramref name="totalFrames"/> (samples per channel) is used to size buckets; if it's an estimate,
    /// leftover audio goes in the last bucket and any shortfall leaves trailing buckets flat.
    /// </summary>
    public static WaveformPeaks Compute(
        ISampleProvider source,
        long totalFrames,
        int bucketCount = DefaultBucketCount,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bucketCount);
        int channels = Math.Max(1, source.WaveFormat.Channels);

        // Short files get one bucket per frame rather than empty buckets.
        if (totalFrames > 0 && totalFrames < bucketCount) bucketCount = (int)totalFrames;
        totalFrames = Math.Max(totalFrames, 1);

        var min = new float[bucketCount];
        var max = new float[bucketCount];
        var touched = new bool[bucketCount];

        var buffer = new float[channels * 8192];
        long frame = 0;
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int frames = read / channels;
            for (int f = 0; f < frames; f++, frame++)
            {
                int bucket = (int)Math.Min(bucketCount - 1, frame * bucketCount / totalFrames);
                int baseIndex = f * channels;
                for (int c = 0; c < channels; c++)
                {
                    float s = buffer[baseIndex + c];
                    if (!touched[bucket])
                    {
                        min[bucket] = max[bucket] = s;
                        touched[bucket] = true;
                    }
                    else if (s < min[bucket]) min[bucket] = s;
                    else if (s > max[bucket]) max[bucket] = s;
                }
            }
        }

        for (int i = 0; i < bucketCount; i++)
        {
            min[i] = Math.Clamp(min[i], -1f, 1f);
            max[i] = Math.Clamp(max[i], -1f, 1f);
        }

        return new WaveformPeaks(min, max);
    }
}
