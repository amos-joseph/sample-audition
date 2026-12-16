using System.Runtime.Versioning;
using Avalonia.Headless.XUnit;
using SampleAudition.Core.Playback;
using SampleAudition.Desktop.Audio.Mac;
using SampleAudition.Desktop.Platform;

namespace SampleAudition.Desktop.Tests;

/// <summary>
/// Exercises the real macOS decoder and output (ExtAudioFile, default-output Audio Unit).
/// Skipped on other platforms. MP3 isn't covered: there's no encoder to make a test file with,
/// so it's on the manual checklist in docs/TESTING.md instead.
/// </summary>
[SupportedOSPlatform("macos")] // each test skips itself elsewhere
public sealed class MacDecoderTests : IDisposable
{
    private const int SampleRate = 44100;
    private const int Frames = 22050; // half a second
    private readonly string _dir = Directory.CreateTempSubdirectory("sa-mac-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    public static TheoryData<string, int> Files => new()
    {
        { "wav", 1 },
        { "wav", 2 },
        { "aiff", 1 },
        { "aiff", 2 },
        { "flac", 1 },
        { "flac", 2 },
    };

    private string Write(string format, int channels)
    {
        string path = Path.Combine(_dir, $"tone-{channels}ch.{format}");
        switch (format)
        {
            case "wav": TestSignals.WriteWav(path, SampleRate, channels, Frames); break;
            case "aiff": TestSignals.WriteAiff(path, SampleRate, channels, Frames); break;
            case "flac": TestSignals.WriteFlac(path, SampleRate, channels, Frames); break;
        }
        return path;
    }

    private static void RequireMac() => Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only");

    [Theory]
    [MemberData(nameof(Files))]
    public void Decodes_format_length_and_audio(string format, int channels)
    {
        RequireMac();

        using var reader = new MacAudioFileReader(Write(format, channels));

        Assert.Equal(SampleRate, reader.WaveFormat.SampleRate);
        Assert.Equal(channels, reader.WaveFormat.Channels);
        Assert.Equal(Frames, reader.LengthFrames);
        Assert.Equal(0.5, reader.TotalTime.TotalSeconds, precision: 3);

        var buffer = new float[4096 * channels];
        long total = 0;
        float peak = 0;
        int read;
        while ((read = reader.Read(buffer)) > 0)
        {
            total += read;
            for (int i = 0; i < read; i++) peak = Math.Max(peak, Math.Abs(buffer[i]));
        }
        Assert.Equal((long)Frames * channels, total);
        Assert.InRange(peak, TestSignals.Amplitude - 0.02, TestSignals.Amplitude + 0.02);
    }

    [Fact]
    public void Seeking_moves_the_read_position()
    {
        RequireMac();

        using var reader = new MacAudioFileReader(Write("wav", 2));
        reader.CurrentTime = TimeSpan.FromSeconds(0.25);

        Assert.Equal(0.25, reader.CurrentTime.TotalSeconds, precision: 3);
        var buffer = new float[2 * 1000];
        reader.Read(buffer);
        Assert.Equal(0.25 + 1000.0 / SampleRate, reader.CurrentTime.TotalSeconds, precision: 3);
    }

    [Fact]
    public void Waveform_peaks_reflect_the_audio()
    {
        RequireMac();

        var peaks = new MacPlatform().LoadWaveform(Write("flac", 2), CancellationToken.None);

        Assert.InRange(peaks.Max.Max(), TestSignals.Amplitude - 0.02, TestSignals.Amplitude + 0.02);
        Assert.InRange(peaks.Min.Min(), -TestSignals.Amplitude - 0.02, -TestSignals.Amplitude + 0.02);
    }

    [Fact]
    public void Non_audio_file_fails_with_a_readable_error()
    {
        RequireMac();

        string path = Path.Combine(_dir, "fake.wav");
        File.WriteAllText(path, "this is not audio");

        var error = Assert.ThrowsAny<IOException>(() => new MacAudioFileReader(path));
        Assert.DoesNotContain("Core Audio error", error.Message.Split('(')[0]);
    }

    [AvaloniaFact]
    public async Task Player_plays_to_the_end_and_reports_it()
    {
        RequireMac();

        using var player = new CoreAudioPlayer { Volume = 0 }; // silent: this runs on the real output device
        var ended = new TaskCompletionSource<PlaybackEndedEventArgs>();
        player.PlaybackEnded += (_, e) => ended.TrySetResult(e);

        var audio = await player.PrepareAsync(Write("wav", 1), CancellationToken.None);
        await player.StartAsync(audio, TimeSpan.Zero);
        Assert.Equal(0.5, player.Duration.TotalSeconds, precision: 3);

        var finished = await Task.WhenAny(ended.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(ended.Task, finished);
        Assert.Null(ended.Task.Result.Error);
        Assert.Equal(TimeSpan.Zero, player.Position); // stopped and released
    }
}
