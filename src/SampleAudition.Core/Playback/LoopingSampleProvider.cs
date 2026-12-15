using NAudio.Wave;

namespace SampleAudition.Core.Playback;

/// <summary>
/// Plays a source once, or repeats it from the start while <see cref="Loop"/> is true.
/// Loop can be switched on or off during playback.
/// </summary>
public sealed class LoopingSampleProvider(ISampleProvider source, Action rewind) : ISampleProvider
{
    private volatile bool _loop;

    public bool Loop
    {
        get => _loop;
        set => _loop = value;
    }

    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(Span<float> buffer)
    {
        int total = 0;
        bool rewoundWithoutData = false;
        while (total < buffer.Length)
        {
            int read = source.Read(buffer[total..]);
            if (read > 0)
            {
                total += read;
                rewoundWithoutData = false;
                continue;
            }

            // End of source. Stop unless looping; also stop if a rewind produced nothing (empty source).
            if (!_loop || rewoundWithoutData) break;
            rewind();
            rewoundWithoutData = true;
        }
        return total;
    }
}
