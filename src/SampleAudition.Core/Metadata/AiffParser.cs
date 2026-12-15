using System.Buffers.Binary;

namespace SampleAudition.Core.Metadata;

/// <summary>Reads AIFF/AIFC headers (COMM chunk) and embedded ID3 chunks. AIFF is big-endian.</summary>
public static class AiffParser
{
    public static SampleMetadata Parse(Stream stream)
    {
        var form = stream.ReadBytesOrThrow(12, "the FORM header");
        if (!FourCC.Is(form, "FORM") || !(FourCC.Is(form.AsSpan(8), "AIFF") || FourCC.Is(form.AsSpan(8), "AIFC")))
            throw new InvalidAudioFileException("Not an AIFF file.");

        int? channels = null, bitDepth = null;
        uint frames = 0;
        double sampleRate = 0;
        var tags = MusicTags.None;

        Span<byte> chunkHeader = stackalloc byte[8];
        while (stream.TryReadExactly(chunkHeader))
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(chunkHeader[4..]);
            long chunkStart = stream.Position;

            if (FourCC.Is(chunkHeader, "COMM") && size >= 18)
            {
                var comm = stream.ReadBytesOrThrow(18, "the COMM chunk");
                channels = BinaryPrimitives.ReadInt16BigEndian(comm);
                frames = BinaryPrimitives.ReadUInt32BigEndian(comm.AsSpan(2));
                bitDepth = BinaryPrimitives.ReadInt16BigEndian(comm.AsSpan(6));
                sampleRate = BigEndian.ReadExtended(comm.AsSpan(8, 10));
            }
            else if ((FourCC.Is(chunkHeader, "ID3 ") || FourCC.Is(chunkHeader, "id3 ")) && size <= WavParser.MaxTagChunkBytes)
            {
                tags = tags.Or(Id3v2Reader.Parse(stream.ReadBytesOrThrow((int)size, "the ID3 chunk")));
            }

            stream.Position = chunkStart + size + (size & 1);
        }

        if (channels is null) throw new InvalidAudioFileException("AIFF file has no COMM chunk.");
        if (channels <= 0 || !double.IsFinite(sampleRate) || sampleRate <= 0)
            throw new InvalidAudioFileException("AIFF COMM chunk is invalid.");

        var duration = TimeSpan.FromSeconds(frames / sampleRate);
        return new SampleMetadata(AudioFormat.Aiff, duration, (int)Math.Round(sampleRate), bitDepth, channels, tags.Bpm, tags.Key);
    }
}
