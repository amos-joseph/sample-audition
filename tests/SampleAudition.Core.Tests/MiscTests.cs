using SampleAudition.Core.Listing;
using SampleAudition.Core.Metadata;
using SampleAudition.Core.Settings;
using SampleAudition.Core.Waveform;

namespace SampleAudition.Core.Tests;

public class WaveformPeaksTests
{
    [Fact]
    public void Computes_min_and_max_per_bucket()
    {
        float[] samples = [0.1f, -0.5f, 0.9f, 0.2f, -0.3f, -0.1f, 0.4f, 0.0f];
        var peaks = WaveformPeaks.Compute(new ArraySampleProvider(samples), totalFrames: 8, bucketCount: 2);

        Assert.Equal([-0.5f, -0.3f], peaks.Min);
        Assert.Equal([0.9f, 0.4f], peaks.Max);
    }

    [Fact]
    public void Combines_channels()
    {
        // Stereo frames: (L, R)
        float[] samples = [0.1f, -0.8f, 0.7f, 0.2f];
        var peaks = WaveformPeaks.Compute(new ArraySampleProvider(samples, channels: 2), totalFrames: 2, bucketCount: 1);

        Assert.Equal(-0.8f, peaks.Min[0]);
        Assert.Equal(0.7f, peaks.Max[0]);
    }

    [Fact]
    public void Short_files_use_one_bucket_per_frame()
    {
        var peaks = WaveformPeaks.Compute(new ArraySampleProvider([0.5f, -0.5f, 0.25f]), totalFrames: 3, bucketCount: 2048);

        Assert.Equal(3, peaks.BucketCount);
    }

    [Fact]
    public void Clamps_out_of_range_samples()
    {
        var peaks = WaveformPeaks.Compute(new ArraySampleProvider([1.7f, -2.0f]), totalFrames: 2, bucketCount: 1);

        Assert.Equal(-1f, peaks.Min[0]);
        Assert.Equal(1f, peaks.Max[0]);
    }

    [Fact]
    public void Underestimated_length_puts_extra_audio_in_last_bucket()
    {
        var peaks = WaveformPeaks.Compute(new ArraySampleProvider([0, 0, 0, 0, 0.9f]), totalFrames: 4, bucketCount: 2);

        Assert.Equal(0.9f, peaks.Max[1]);
    }

    [Fact]
    public void Honours_cancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            WaveformPeaks.Compute(new ArraySampleProvider(new float[100]), 100, 10, cts.Token));
    }
}

public class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sa-settings-").FullName;
    private string FilePath => Path.Combine(_dir, "nested", "settings.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Default_location_follows_platform_conventions()
    {
        string path = SettingsStore.CreateDefault().FilePath;
        string expectedFolder = OperatingSystem.IsMacOS()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        Assert.Equal(Path.Combine(expectedFolder, "SampleAudition", "settings.json"), path);
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var settings = new SettingsStore(FilePath).Load();

        Assert.Null(settings.LastFolder);
        Assert.Equal(0.8, settings.Volume);
    }

    [Fact]
    public void Round_trips_all_values()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings
        {
            LastFolder = @"D:\Samples\Kicks",
            Volume = 0.5,
            Loop = true,
            Window = new WindowPlacement { Left = 10, Top = 20, Width = 1200, Height = 800, Maximized = true },
            TreeWidth = 300,
            WaveformHeight = 140,
            ColumnWidths = { ["Name"] = 250, ["Bpm"] = 60 },
            SortColumn = "Duration",
            SortDescending = true,
        });

        var loaded = store.Load();

        Assert.Equal(@"D:\Samples\Kicks", loaded.LastFolder);
        Assert.Equal(0.5, loaded.Volume);
        Assert.True(loaded.Loop);
        Assert.Equal(1200, loaded.Window!.Width);
        Assert.True(loaded.Window.Maximized);
        Assert.Equal(300, loaded.TreeWidth);
        Assert.Equal(250, loaded.ColumnWidths["Name"]);
        Assert.Equal("Duration", loaded.SortColumn);
        Assert.True(loaded.SortDescending);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ not json");

        Assert.Equal(0.8, new SettingsStore(FilePath).Load().Volume);
    }
}

public class DisplayFormatTests
{
    [Theory]
    [InlineData(2.354, "0:02.35")]
    [InlineData(0.0, "0:00.00")]
    [InlineData(59.999, "1:00.00")]
    [InlineData(65.5, "1:05.50")]
    [InlineData(3725.0, "1:02:05")]
    public void Formats_duration(double seconds, string expected)
    {
        Assert.Equal(expected, DisplayFormat.Duration(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Missing_values_are_blank()
    {
        Assert.Equal("", DisplayFormat.Duration(null));
        Assert.Equal("", DisplayFormat.SampleRate(null));
        Assert.Equal("", DisplayFormat.BitDepth(null));
        Assert.Equal("", DisplayFormat.Channels(null));
        Assert.Equal("", DisplayFormat.Bpm(null));
        Assert.Equal("", DisplayFormat.FileSize(null));
    }

    [Theory]
    [InlineData(44100, "44.1 kHz")]
    [InlineData(48000, "48 kHz")]
    [InlineData(22050, "22.05 kHz")]
    public void Formats_sample_rate(int hz, string expected) => Assert.Equal(expected, DisplayFormat.SampleRate(hz));

    [Theory]
    [InlineData(1, "Mono")]
    [InlineData(2, "Stereo")]
    [InlineData(6, "6 ch")]
    public void Formats_channels(int n, string expected) => Assert.Equal(expected, DisplayFormat.Channels(n));

    [Theory]
    [InlineData(512L, "512 B")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(35_000_000L, "33 MB")]
    public void Formats_file_size(long bytes, string expected) => Assert.Equal(expected, DisplayFormat.FileSize(bytes));

    [Fact]
    public void Formats_bpm() => Assert.Equal("120.5", DisplayFormat.Bpm(120.5));
}

public class EntryComparerTests
{
    private sealed record Entry(string Name, bool IsFolder = false, long? SizeBytes = null, SampleMetadata? Metadata = null) : ISortableEntry;

    private static SampleMetadata Md(double? seconds = null, double? bpm = null) =>
        new(AudioFormat.Wav, seconds is { } s ? TimeSpan.FromSeconds(s) : null, 44100, 16, 2, bpm);

    private static string[] Sort(IEnumerable<Entry> entries, SortColumn column, bool descending = false) =>
        entries.Order(new EntryComparer(column, descending)).Select(e => e.Name).ToArray();

    [Fact]
    public void Folders_always_come_first_sorted_by_name()
    {
        Entry[] entries = [new("b.wav", SizeBytes: 1), new("Zed", IsFolder: true), new("Alpha", IsFolder: true), new("a.wav", SizeBytes: 2)];

        Assert.Equal(["Alpha", "Zed", "a.wav", "b.wav"], Sort(entries, SortColumn.Size, descending: true));
        Assert.Equal(["Alpha", "Zed", "b.wav", "a.wav"], Sort(entries, SortColumn.Name, descending: true));
    }

    [Fact]
    public void Sorts_by_duration_with_missing_values_last_in_both_directions()
    {
        Entry[] entries = [new("long", Metadata: Md(5)), new("unknown"), new("short", Metadata: Md(1)), new("nodur", Metadata: Md())];

        Assert.Equal(["short", "long", "nodur", "unknown"], Sort(entries, SortColumn.Duration));
        Assert.Equal(["long", "short", "nodur", "unknown"], Sort(entries, SortColumn.Duration, descending: true));
    }

    [Fact]
    public void Ties_fall_back_to_name()
    {
        Entry[] entries = [new("kick 10", Metadata: Md(bpm: 120)), new("kick 2", Metadata: Md(bpm: 120))];

        Assert.Equal(["kick 2", "kick 10"], Sort(entries, SortColumn.Bpm));
        Assert.Equal(["kick 2", "kick 10"], Sort(entries, SortColumn.Bpm, descending: true));
    }

    [Theory]
    [InlineData("Kick 01.wav", "kick", true)]
    [InlineData("Kick 01.wav", " KICK ", true)]
    [InlineData("Kick 01.wav", "snare", false)]
    [InlineData("Kick 01.wav", "", true)]
    [InlineData("Kick 01.wav", null, true)]
    public void Filter_matches_case_insensitive_substring(string name, string? filter, bool expected)
    {
        Assert.Equal(expected, NameFilter.Matches(name, filter));
    }
}
