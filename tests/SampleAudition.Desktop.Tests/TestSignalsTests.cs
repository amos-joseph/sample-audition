using SampleAudition.Core.Metadata;

namespace SampleAudition.Desktop.Tests;

/// <summary>
/// Checks the hand-written test files on every platform, so a macOS decoder failure
/// can be blamed on the decoder rather than a malformed fixture.
/// </summary>
public sealed class TestSignalsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sa-signals-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("wav", 1)]
    [InlineData("aiff", 2)]
    [InlineData("flac", 2)]
    public void Headers_parse_back_to_what_was_written(string format, int channels)
    {
        string path = Path.Combine(_dir, $"t.{format}");
        const int frames = 10000; // spans three FLAC blocks
        switch (format)
        {
            case "wav": TestSignals.WriteWav(path, 48000, channels, frames); break;
            case "aiff": TestSignals.WriteAiff(path, 48000, channels, frames); break;
            case "flac": TestSignals.WriteFlac(path, 48000, channels, frames); break;
        }

        var metadata = MetadataReader.Read(path);

        Assert.Equal(48000, metadata.SampleRate);
        Assert.Equal(channels, metadata.Channels);
        Assert.Equal(16, metadata.BitDepth);
        Assert.Equal(frames / 48000.0, metadata.Duration!.Value.TotalSeconds, precision: 4);
    }

    [Fact]
    public void Flac_checksums_match_the_standard_check_values()
    {
        // The FLAC spec's CRC-8 (poly 0x07) and CRC-16 (poly 0x8005, a.k.a. CRC-16/UMTS) of "123456789".
        Assert.Equal(0xF4, TestSignals.Crc8("123456789"u8));
        Assert.Equal(0xFEE8, TestSignals.Crc16("123456789"u8));
    }

    [Fact]
    public void Flac_file_size_matches_verbatim_layout()
    {
        string path = Path.Combine(_dir, "t.flac");
        TestSignals.WriteFlac(path, 44100, 2, 5000); // blocks of 4096 + 904

        // 4 (magic) + 4 + 34 (STREAMINFO) + per frame: 8 header bytes + 2 channels * (1 + 2 * n) + 2 CRC.
        long expected = 42 + (8 + 2 * (1 + 2 * 4096) + 2) + (8 + 2 * (1 + 2 * 904) + 2);
        Assert.Equal(expected, new FileInfo(path).Length);
    }
}
