using System.Buffers.Binary;

namespace SampleAudition.Core.Metadata;

/// <summary>
/// Reads MPEG Layer III frame headers, Xing/Info/VBRI headers for duration, and ID3v2 BPM/key.
/// </summary>
public static class Mp3Parser
{
    private const int MaxSyncSearchBytes = 256 * 1024;

    private static readonly int[] BitratesV1 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] BitratesV2 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    internal readonly record struct FrameHeader(
        int MpegVersionId, // 3 = MPEG1, 2 = MPEG2, 0 = MPEG2.5
        int BitrateKbps,
        int SampleRate,
        bool Padding,
        int Channels)
    {
        public bool IsMpeg1 => MpegVersionId == 3;
        public int SamplesPerFrame => IsMpeg1 ? 1152 : 576;
        public int FrameLength => (IsMpeg1 ? 144 : 72) * BitrateKbps * 1000 / SampleRate + (Padding ? 1 : 0);
        public int SideInfoLength => IsMpeg1 ? (Channels == 1 ? 17 : 32) : (Channels == 1 ? 9 : 17);
    }

    public static SampleMetadata Parse(Stream stream)
    {
        var tags = MusicTags.None;

        // There can be more than one ID3v2 tag (e.g. a tag appended after an update).
        while (Id3v2Reader.TryGetTagSize(stream, out int tagSize))
        {
            if (tagSize <= WavParser.MaxTagChunkBytes)
                tags = tags.Or(Id3v2Reader.Parse(stream.ReadBytesOrThrow(tagSize, "the ID3 tag")));
            else
                stream.Skip(tagSize);
        }

        long searchStart = stream.Position;
        int searchLength = (int)Math.Min(MaxSyncSearchBytes, stream.Remaining());
        var buffer = new byte[searchLength];
        if (!stream.TryReadExactly(buffer)) throw new InvalidAudioFileException("Could not read MP3 data.");

        int frameOffset = FindFirstFrame(buffer, out var header);
        if (frameOffset < 0) throw new InvalidAudioFileException("No MPEG Layer III audio frames found.");

        long audioStart = searchStart + frameOffset;
        TimeSpan? duration = ReadVbrFrameCount(buffer.AsSpan(frameOffset), header) is { } frames
            ? TimeSpan.FromSeconds((double)frames * header.SamplesPerFrame / header.SampleRate)
            : EstimateCbrDuration(stream, audioStart, header);

        return new SampleMetadata(AudioFormat.Mp3, duration, header.SampleRate, null, header.Channels, tags.Bpm, tags.Key);
    }

    /// <summary>Finds a frame header that is followed by another valid header, to avoid false syncs.</summary>
    internal static int FindFirstFrame(ReadOnlySpan<byte> data, out FrameHeader header)
    {
        for (int i = 0; i + 4 <= data.Length; i++)
        {
            if (data[i] != 0xFF || !TryParseHeader(data[i..], out header)) continue;

            int next = i + header.FrameLength;
            // Accept a lone frame at the very end of the data (very short files).
            if (next + 4 > data.Length) return i;
            if (TryParseHeader(data[next..], out var nextHeader)
                && nextHeader.SampleRate == header.SampleRate
                && nextHeader.MpegVersionId == header.MpegVersionId)
                return i;
        }

        header = default;
        return -1;
    }

    internal static bool TryParseHeader(ReadOnlySpan<byte> b, out FrameHeader header)
    {
        header = default;
        if (b.Length < 4 || b[0] != 0xFF || (b[1] & 0xE0) != 0xE0) return false;

        int versionId = (b[1] >> 3) & 0x3;
        int layer = (b[1] >> 1) & 0x3;
        int bitrateIndex = (b[2] >> 4) & 0xF;
        int sampleRateIndex = (b[2] >> 2) & 0x3;
        bool padding = ((b[2] >> 1) & 0x1) != 0;
        int channelMode = (b[3] >> 6) & 0x3;

        if (versionId == 1 || layer != 1 /* Layer III */ || bitrateIndex is 0 or 15 || sampleRateIndex == 3) return false;

        int baseRate = sampleRateIndex switch { 0 => 44100, 1 => 48000, _ => 32000 };
        int sampleRate = versionId switch { 3 => baseRate, 2 => baseRate / 2, _ => baseRate / 4 };
        int bitrate = (versionId == 3 ? BitratesV1 : BitratesV2)[bitrateIndex];

        header = new FrameHeader(versionId, bitrate, sampleRate, padding, channelMode == 3 ? 1 : 2);
        return true;
    }

    /// <summary>Total frame count from a Xing/Info or VBRI header in the first frame, if present.</summary>
    internal static long? ReadVbrFrameCount(ReadOnlySpan<byte> frame, FrameHeader header)
    {
        int xingOffset = 4 + header.SideInfoLength;
        if (frame.Length >= xingOffset + 12
            && (FourCC.Is(frame[xingOffset..], "Xing") || FourCC.Is(frame[xingOffset..], "Info")))
        {
            uint flags = BinaryPrimitives.ReadUInt32BigEndian(frame[(xingOffset + 4)..]);
            if ((flags & 0x1) != 0)
            {
                uint frames = BinaryPrimitives.ReadUInt32BigEndian(frame[(xingOffset + 8)..]);
                return frames > 0 ? frames : null;
            }
        }

        const int vbriOffset = 4 + 32;
        if (frame.Length >= vbriOffset + 18 && FourCC.Is(frame[vbriOffset..], "VBRI"))
        {
            uint frames = BinaryPrimitives.ReadUInt32BigEndian(frame[(vbriOffset + 14)..]);
            return frames > 0 ? frames : null;
        }

        return null;
    }

    private static TimeSpan? EstimateCbrDuration(Stream stream, long audioStart, FrameHeader header)
    {
        long audioEnd = stream.Length;
        if (audioEnd - 128 >= audioStart)
        {
            stream.Position = audioEnd - 128;
            Span<byte> tag = stackalloc byte[3];
            if (stream.TryReadExactly(tag) && tag[0] == 'T' && tag[1] == 'A' && tag[2] == 'G') audioEnd -= 128;
        }

        long audioBytes = audioEnd - audioStart;
        if (audioBytes <= 0 || header.BitrateKbps <= 0) return null;
        return TimeSpan.FromSeconds(audioBytes * 8.0 / (header.BitrateKbps * 1000.0));
    }
}
