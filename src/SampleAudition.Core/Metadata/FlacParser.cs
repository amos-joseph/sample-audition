using System.Buffers.Binary;
using System.Text;

namespace SampleAudition.Core.Metadata;

/// <summary>Reads the FLAC STREAMINFO block and BPM/key from Vorbis comments.</summary>
public static class FlacParser
{
    private const int BlockStreamInfo = 0;
    private const int BlockVorbisComment = 4;

    public static SampleMetadata Parse(Stream stream)
    {
        // Some taggers (incorrectly) put an ID3v2 tag before the FLAC marker.
        var tags = MusicTags.None;
        if (Id3v2Reader.TryGetTagSize(stream, out int id3Size))
        {
            if (id3Size <= WavParser.MaxTagChunkBytes)
                tags = Id3v2Reader.Parse(stream.ReadBytesOrThrow(id3Size, "the ID3 tag"));
            else
                stream.Skip(id3Size);
        }

        var marker = stream.ReadBytesOrThrow(4, "the FLAC marker");
        if (!FourCC.Is(marker, "fLaC")) throw new InvalidAudioFileException("Not a FLAC file.");

        int? sampleRate = null, channels = null, bitDepth = null;
        ulong totalSamples = 0;

        Span<byte> blockHeader = stackalloc byte[4];
        bool last = false;
        while (!last && stream.TryReadExactly(blockHeader))
        {
            last = (blockHeader[0] & 0x80) != 0;
            int type = blockHeader[0] & 0x7F;
            int length = (blockHeader[1] << 16) | (blockHeader[2] << 8) | blockHeader[3];
            long blockStart = stream.Position;

            if (type == BlockStreamInfo && length >= 18)
            {
                var info = stream.ReadBytesOrThrow(18, "STREAMINFO");
                // Bytes 10-17 pack: sample rate (20 bits), channels-1 (3), bits-1 (5), total samples (36).
                ulong packed = BinaryPrimitives.ReadUInt64BigEndian(info.AsSpan(10));
                sampleRate = (int)(packed >> 44);
                channels = (int)((packed >> 41) & 0x7) + 1;
                bitDepth = (int)((packed >> 36) & 0x1F) + 1;
                totalSamples = packed & 0xF_FFFF_FFFF;
            }
            else if (type == BlockVorbisComment && length <= WavParser.MaxTagChunkBytes)
            {
                tags = ParseVorbisComments(stream.ReadBytesOrThrow(length, "Vorbis comments")).Or(tags);
            }

            stream.Position = blockStart + length;
        }

        if (sampleRate is null or 0) throw new InvalidAudioFileException("FLAC file has no valid STREAMINFO block.");

        TimeSpan? duration = totalSamples > 0 ? TimeSpan.FromSeconds((double)totalSamples / sampleRate.Value) : null;
        return new SampleMetadata(AudioFormat.Flac, duration, sampleRate, bitDepth, channels, tags.Bpm, tags.Key);
    }

    /// <summary>Vorbis comments are little-endian: vendor string, then a count of "NAME=value" strings.</summary>
    internal static MusicTags ParseVorbisComments(ReadOnlySpan<byte> block)
    {
        double? bpm = null;
        string? key = null;
        try
        {
            int pos = 0;
            int vendorLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(block[pos..]));
            pos += 4 + vendorLength;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(block[pos..]);
            pos += 4;

            for (uint i = 0; i < count && pos + 4 <= block.Length; i++)
            {
                int length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(block[pos..]));
                pos += 4;
                if (length < 0 || pos + length > block.Length) break;
                string comment = Encoding.UTF8.GetString(block.Slice(pos, length));
                pos += length;

                int eq = comment.IndexOf('=');
                if (eq <= 0) continue;
                string name = comment[..eq].ToUpperInvariant();
                string value = comment[(eq + 1)..];

                if (name is "BPM" or "TEMPO") bpm ??= Id3v2Reader.ParseBpm(value);
                else if (name is "KEY" or "INITIALKEY") key ??= Id3v2Reader.NullIfEmpty(value);
            }
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
        {
            // Malformed comments: keep whatever was read so far.
        }

        return new MusicTags(bpm, key);
    }
}
