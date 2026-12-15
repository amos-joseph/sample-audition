using System.Buffers.Binary;

namespace SampleAudition.Core.Metadata;

/// <summary>Reads RIFF/WAVE (and RF64) headers, the ACID chunk and embedded ID3 chunks.</summary>
public static class WavParser
{
    private const ushort FormatPcm = 0x0001;
    private const ushort FormatIeeeFloat = 0x0003;
    private const ushort FormatExtensible = 0xFFFE;
    internal const int MaxTagChunkBytes = 16 * 1024 * 1024;

    public static SampleMetadata Parse(Stream stream)
    {
        var riff = stream.ReadBytesOrThrow(12, "the RIFF header");
        bool isRf64 = FourCC.Is(riff, "RF64") || FourCC.Is(riff, "BW64");
        if (!(FourCC.Is(riff, "RIFF") || isRf64) || !FourCC.Is(riff.AsSpan(8), "WAVE"))
            throw new InvalidAudioFileException("Not a WAV file.");

        ushort formatTag = 0, channels = 0, bitsPerSample = 0, validBits = 0;
        uint sampleRate = 0, byteRate = 0;
        bool haveFormat = false;
        long? dataSize = null, ds64DataSize = null;
        uint? factSamples = null;
        var tags = MusicTags.None;

        Span<byte> chunkHeader = stackalloc byte[8];
        while (stream.TryReadExactly(chunkHeader))
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader[4..]);
            long chunkSize = size;
            long chunkStart = stream.Position;

            if (FourCC.Is(chunkHeader, "fmt ") && size >= 16)
            {
                var fmt = stream.ReadBytesOrThrow((int)Math.Min(size, 64), "the format chunk");
                formatTag = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(2));
                sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(4));
                byteRate = BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(8));
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(14));
                if (formatTag == FormatExtensible && fmt.Length >= 20)
                    validBits = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(18));
                haveFormat = true;
            }
            else if (FourCC.Is(chunkHeader, "ds64") && size >= 24)
            {
                var ds64 = stream.ReadBytesOrThrow(24, "the ds64 chunk");
                ds64DataSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(ds64.AsSpan(8));
            }
            else if (FourCC.Is(chunkHeader, "fact") && size >= 4)
            {
                var fact = stream.ReadBytesOrThrow(4, "the fact chunk");
                factSamples = BinaryPrimitives.ReadUInt32LittleEndian(fact);
            }
            else if (FourCC.Is(chunkHeader, "data"))
            {
                if (isRf64 && size == uint.MaxValue && ds64DataSize is { } big) chunkSize = big;
                // A truncated file can't hold more audio than what's left on disk.
                dataSize = Math.Min(chunkSize, stream.Remaining());
            }
            else if (FourCC.Is(chunkHeader, "acid") && size >= 24)
            {
                tags = tags.Or(ParseAcid(stream.ReadBytesOrThrow(24, "the ACID chunk")));
            }
            else if ((FourCC.Is(chunkHeader, "id3 ") || FourCC.Is(chunkHeader, "ID3 ")) && size <= MaxTagChunkBytes)
            {
                // Explicit tags take priority over ACID data, which is often left at defaults.
                tags = Id3v2Reader.Parse(stream.ReadBytesOrThrow((int)size, "the ID3 chunk")).Or(tags);
            }

            // Chunks are word-aligned: odd sizes are followed by a pad byte.
            stream.Position = chunkStart + chunkSize + (chunkSize & 1);
        }

        if (!haveFormat) throw new InvalidAudioFileException("WAV file has no format chunk.");
        if (dataSize is null) throw new InvalidAudioFileException("WAV file has no audio data.");
        if (channels == 0 || sampleRate == 0) throw new InvalidAudioFileException("WAV format chunk is invalid.");

        TimeSpan? duration = null;
        bool isPcmLike = formatTag is FormatPcm or FormatIeeeFloat or FormatExtensible;
        if (!isPcmLike && factSamples is { } samples)
            duration = TimeSpan.FromSeconds((double)samples / sampleRate);
        else if (byteRate > 0)
            duration = TimeSpan.FromSeconds((double)dataSize.Value / byteRate);

        int? bitDepth = isPcmLike ? (validBits > 0 ? validBits : bitsPerSample) : null;
        return new SampleMetadata(AudioFormat.Wav, duration, (int)sampleRate, bitDepth, channels, tags.Bpm, tags.Key);
    }

    /// <summary>
    /// ACID chunk layout: flags (u32), root note (u16), unknown (u16), unknown (f32),
    /// beat count (u32), meter denominator (u16), meter numerator (u16), tempo (f32).
    /// </summary>
    internal static MusicTags ParseAcid(ReadOnlySpan<byte> acid)
    {
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(acid);
        ushort rootNote = BinaryPrimitives.ReadUInt16LittleEndian(acid[4..]);
        float tempo = BinaryPrimitives.ReadSingleLittleEndian(acid[20..]);

        bool oneShot = (flags & 0x01) != 0;
        bool rootNoteSet = (flags & 0x02) != 0;

        double? bpm = !oneShot && float.IsFinite(tempo) && tempo is > 0 and < 1000 ? Math.Round(tempo, 2) : null;
        string? key = rootNoteSet ? MusicalNotes.NameOf(rootNote) : null;
        return new MusicTags(bpm, key);
    }
}
