using NAudio.Wave;
using SampleAudition.Core.Metadata;

namespace SampleAudition.Core.Tests;

public class WavParserTests
{
    private static SampleMetadata Parse(byte[] bytes) => MetadataReader.Read(new MemoryStream(bytes), AudioFormat.Wav);

    [Fact]
    public void Reads_16bit_stereo_pcm()
    {
        var md = Parse(TestAudio.Wav(new WaveFormat(44100, 16, 2), TimeSpan.FromSeconds(1.5)));

        Assert.Equal(AudioFormat.Wav, md.Format);
        Assert.Equal(44100, md.SampleRate);
        Assert.Equal(16, md.BitDepth);
        Assert.Equal(2, md.Channels);
        Assert.Equal(1.5, md.Duration!.Value.TotalSeconds, precision: 3);
        Assert.Null(md.Bpm);
        Assert.Null(md.Key);
    }

    [Fact]
    public void Reads_24bit_mono_pcm()
    {
        var md = Parse(TestAudio.Wav(new WaveFormat(48000, 24, 1), TimeSpan.FromSeconds(0.25)));

        Assert.Equal(48000, md.SampleRate);
        Assert.Equal(24, md.BitDepth);
        Assert.Equal(1, md.Channels);
        Assert.Equal(0.25, md.Duration!.Value.TotalSeconds, precision: 3);
    }

    [Fact]
    public void Reads_32bit_float()
    {
        var md = Parse(TestAudio.Wav(WaveFormat.CreateIeeeFloatWaveFormat(96000, 2), TimeSpan.FromSeconds(0.1)));

        Assert.Equal(96000, md.SampleRate);
        Assert.Equal(32, md.BitDepth);
    }

    [Fact]
    public void Reads_extensible_format_valid_bits()
    {
        var format = new WaveFormatExtensible(44100, 24, 2);
        var md = Parse(TestAudio.Wav(format, TimeSpan.FromSeconds(0.5)));

        Assert.Equal(24, md.BitDepth);
        Assert.Equal(0.5, md.Duration!.Value.TotalSeconds, precision: 3);
    }

    [Fact]
    public void Reads_tempo_and_root_note_from_acid_chunk()
    {
        // flags 0x02 = root note set; 0x3D = MIDI 61 = C#
        var acid = TestAudio.AcidChunk(flags: 0x02, rootNote: 0x3D, tempo: 128f);
        var md = Parse(TestAudio.Wav(new WaveFormat(44100, 16, 2), TimeSpan.FromSeconds(0.1), ("acid", acid)));

        Assert.Equal(128, md.Bpm);
        Assert.Equal("C#", md.Key);
    }

    [Fact]
    public void Ignores_acid_tempo_for_one_shots()
    {
        var acid = TestAudio.AcidChunk(flags: 0x01, rootNote: 60, tempo: 120f);
        var md = Parse(TestAudio.Wav(new WaveFormat(44100, 16, 1), TimeSpan.FromSeconds(0.1), ("acid", acid)));

        Assert.Null(md.Bpm);
        Assert.Null(md.Key); // root-note flag not set
    }

    [Fact]
    public void Id3_chunk_takes_priority_over_acid()
    {
        var acid = TestAudio.AcidChunk(flags: 0x02, rootNote: 60, tempo: 120f);
        var id3 = TestAudio.Id3Tag(3, 0, ("TBPM", "95"), ("TKEY", "F#m"));
        var md = Parse(TestAudio.Wav(new WaveFormat(44100, 16, 2), TimeSpan.FromSeconds(0.1), ("acid", acid), ("id3 ", id3)));

        Assert.Equal(95, md.Bpm);
        Assert.Equal("F#m", md.Key);
    }

    [Fact]
    public void Handles_odd_sized_chunks_with_padding()
    {
        var odd = new byte[7];
        var md = Parse(TestAudio.Wav(new WaveFormat(22050, 8, 1), TimeSpan.FromSeconds(1), ("junk", odd)));

        Assert.Equal(22050, md.SampleRate);
        Assert.Equal(1.0, md.Duration!.Value.TotalSeconds, precision: 3);
    }

    [Fact]
    public void Truncated_file_reports_duration_of_audio_actually_present()
    {
        var full = TestAudio.Wav(new WaveFormat(44100, 16, 2), TimeSpan.FromSeconds(2));
        var half = full[..(full.Length / 2)];

        var md = Parse(half);

        Assert.InRange(md.Duration!.Value.TotalSeconds, 0.9, 1.1);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' })]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 })]
    public void Rejects_garbage(byte[] bytes)
    {
        Assert.Throws<InvalidAudioFileException>(() => Parse(bytes));
    }

    [Fact]
    public void Rejects_wav_without_data_chunk()
    {
        var bytes = TestAudio.Wav(new WaveFormat(44100, 16, 2), TimeSpan.Zero);
        // Rename the "data" chunk so it's skipped as unknown.
        int dataIndex = IndexOf(bytes, "data"u8.ToArray());
        "zzzz"u8.CopyTo(bytes.AsSpan(dataIndex));

        Assert.Throws<InvalidAudioFileException>(() => Parse(bytes));
    }

    private static int IndexOf(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle);
}

public class AiffParserTests
{
    private static SampleMetadata Parse(byte[] bytes) => MetadataReader.Read(new MemoryStream(bytes), AudioFormat.Aiff);

    [Fact]
    public void Reads_comm_chunk()
    {
        var md = Parse(TestAudio.Aiff(channels: 2, frames: 44100, bits: 16, sampleRate: 44100));

        Assert.Equal(AudioFormat.Aiff, md.Format);
        Assert.Equal(44100, md.SampleRate);
        Assert.Equal(16, md.BitDepth);
        Assert.Equal(2, md.Channels);
        Assert.Equal(1.0, md.Duration!.Value.TotalSeconds, precision: 6);
    }

    [Theory]
    [InlineData(48000)]
    [InlineData(88200)]
    [InlineData(22050)]
    [InlineData(8000)]
    public void Decodes_extended_float_sample_rates(int rate)
    {
        var md = Parse(TestAudio.Aiff(1, (uint)rate / 2, 24, rate));

        Assert.Equal(rate, md.SampleRate);
        Assert.Equal(0.5, md.Duration!.Value.TotalSeconds, precision: 6);
    }

    [Fact]
    public void Reads_aifc_and_id3_chunk()
    {
        var id3 = TestAudio.Id3Tag(4, 3, ("TBPM", "174"), ("TKEY", "Dm"));
        var md = Parse(TestAudio.Aiff(2, 1000, 24, 48000, aifc: true, id3: id3));

        Assert.Equal(24, md.BitDepth);
        Assert.Equal(174, md.Bpm);
        Assert.Equal("Dm", md.Key);
    }

    [Fact]
    public void Rejects_non_aiff()
    {
        Assert.Throws<InvalidAudioFileException>(() => Parse("FORM\0\0\0\x04WAVE"u8.ToArray()));
    }
}

public class FlacParserTests
{
    private static SampleMetadata Parse(byte[] bytes) => MetadataReader.Read(new MemoryStream(bytes), AudioFormat.Flac);

    [Fact]
    public void Reads_streaminfo()
    {
        var md = Parse(TestAudio.Flac(sampleRate: 96000, channels: 2, bits: 24, totalSamples: 96000 * 3));

        Assert.Equal(AudioFormat.Flac, md.Format);
        Assert.Equal(96000, md.SampleRate);
        Assert.Equal(2, md.Channels);
        Assert.Equal(24, md.BitDepth);
        Assert.Equal(3.0, md.Duration!.Value.TotalSeconds, precision: 6);
    }

    [Fact]
    public void Unknown_total_samples_gives_null_duration()
    {
        var md = Parse(TestAudio.Flac(44100, 1, 16, totalSamples: 0));

        Assert.Null(md.Duration);
    }

    [Fact]
    public void Reads_bpm_and_key_from_vorbis_comments()
    {
        var md = Parse(TestAudio.Flac(44100, 2, 16, 44100, "TITLE=Loop", "bpm=140", "INITIALKEY=Gm"));

        Assert.Equal(140, md.Bpm);
        Assert.Equal("Gm", md.Key);
    }

    [Fact]
    public void Skips_leading_id3_tag()
    {
        var id3 = TestAudio.Id3Tag(3, 0, ("TBPM", "90"));
        var md = Parse([.. id3, .. TestAudio.Flac(48000, 2, 16, 48000)]);

        Assert.Equal(48000, md.SampleRate);
        Assert.Equal(90, md.Bpm);
    }

    [Fact]
    public void Rejects_non_flac()
    {
        Assert.Throws<InvalidAudioFileException>(() => Parse("OggS\0\0\0\0"u8.ToArray()));
    }
}

public class Mp3ParserTests
{
    private static SampleMetadata Parse(byte[] bytes) => MetadataReader.Read(new MemoryStream(bytes), AudioFormat.Mp3);

    [Fact]
    public void Estimates_cbr_duration_from_bitrate()
    {
        const int frames = 100;
        var md = Parse(TestAudio.Mp3Cbr(frames));

        Assert.Equal(AudioFormat.Mp3, md.Format);
        Assert.Equal(44100, md.SampleRate);
        Assert.Equal(2, md.Channels);
        Assert.Null(md.BitDepth);
        double expected = frames * TestAudio.Mp3FrameLength128k * 8.0 / 128_000;
        Assert.Equal(expected, md.Duration!.Value.TotalSeconds, precision: 3);
    }

    [Fact]
    public void Excludes_id3v1_tag_from_cbr_duration()
    {
        var with = Parse(TestAudio.Mp3Cbr(50, id3v1: true));
        var without = Parse(TestAudio.Mp3Cbr(50));

        Assert.Equal(without.Duration, with.Duration);
    }

    [Theory]
    [InlineData("Xing")]
    [InlineData("Info")]
    public void Uses_xing_frame_count(string marker)
    {
        var md = Parse(TestAudio.Mp3WithXing(declaredFrames: 1000, marker: marker));

        Assert.Equal(1000 * 1152 / 44100.0, md.Duration!.Value.TotalSeconds, precision: 6);
    }

    [Fact]
    public void Reads_id3v2_bpm_and_key_and_skips_tag()
    {
        var id3 = TestAudio.Id3Tag(3, 1, ("TIT2", "Some title"), ("TBPM", "122"), ("TKEY", "Am"));
        var md = Parse(TestAudio.Mp3Cbr(10, id3));

        Assert.Equal(122, md.Bpm);
        Assert.Equal("Am", md.Key);
        Assert.Equal(44100, md.SampleRate);
    }

    [Fact]
    public void Ignores_false_sync_in_junk_before_first_frame()
    {
        // 0xFF 0xFB looks like a frame header, but no valid frame follows it.
        byte[] junk = [0xFF, 0xFB, 0x90, 0x40, 1, 2, 3, 4, 5];
        var md = Parse([.. junk, .. TestAudio.Mp3Cbr(20)]);

        Assert.Equal(44100, md.SampleRate);
    }

    [Fact]
    public void Rejects_file_without_frames()
    {
        Assert.Throws<InvalidAudioFileException>(() => Parse(new byte[2048]));
    }
}

public class Id3v2ReaderTests
{
    [Theory]
    [InlineData(3, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 0)]
    [InlineData(4, 1)]
    [InlineData(4, 3)]
    public void Reads_text_frames_in_each_version_and_encoding(int version, byte encoding)
    {
        var tag = TestAudio.Id3Tag(version, encoding, ("TBPM", "128"), ("TKEY", "C#m"));

        var tags = Id3v2Reader.Parse(tag);

        Assert.Equal(128, tags.Bpm);
        Assert.Equal("C#m", tags.Key);
    }

    [Fact]
    public void Reads_v22_frames()
    {
        var tags = Id3v2Reader.Parse(TestAudio.Id3v22Tag(("TBP", "100"), ("TKE", "E")));

        Assert.Equal(100, tags.Bpm);
        Assert.Equal("E", tags.Key);
    }

    [Theory]
    [InlineData("120.5", 120.5)]
    [InlineData("120,5", 120.5)]
    [InlineData(" 90 ", 90.0)]
    [InlineData("fast", null)]
    [InlineData("0", null)]
    [InlineData("", null)]
    public void Parses_bpm_text(string text, double? expected)
    {
        Assert.Equal(expected, Id3v2Reader.ParseBpm(text));
    }

    [Fact]
    public void Reports_tag_size_including_header()
    {
        var tag = TestAudio.Id3Tag(3, 0, ("TBPM", "1"));
        var stream = new MemoryStream([.. tag, 0xFF, 0xFB]);

        Assert.True(Id3v2Reader.TryGetTagSize(stream, out int size));
        Assert.Equal(tag.Length, size);
        Assert.Equal(0, stream.Position);
    }
}

public class MetadataReaderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sa-md-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Reads_file_from_disk_by_extension()
    {
        string path = Path.Combine(_dir, "kick.WAV");
        File.WriteAllBytes(path, TestAudio.Wav(new WaveFormat(44100, 16, 1), TimeSpan.FromSeconds(0.5)));

        var md = MetadataReader.Read(path);

        Assert.Equal(AudioFormat.Wav, md.Format);
    }

    [Fact]
    public void Mislabelled_file_is_reported_as_invalid()
    {
        string path = Path.Combine(_dir, "actually-a-wav.mp3");
        File.WriteAllBytes(path, new byte[100]);

        Assert.Throws<InvalidAudioFileException>(() => MetadataReader.Read(path));
    }
}
