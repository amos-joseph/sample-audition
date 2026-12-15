using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace SampleAudition.Core.Metadata;

/// <summary>The tag values the app cares about.</summary>
public readonly record struct MusicTags(double? Bpm, string? Key)
{
    public static readonly MusicTags None = new(null, null);

    /// <summary>Fills in values missing here from <paramref name="other"/>.</summary>
    public MusicTags Or(MusicTags other) => new(Bpm ?? other.Bpm, Key ?? other.Key);
}

/// <summary>Reads BPM (TBPM) and key (TKEY) from ID3v2.2, 2.3 and 2.4 tags.</summary>
public static class Id3v2Reader
{
    public const int HeaderSize = 10;

    /// <summary>
    /// If the stream is positioned at an ID3v2 tag, returns its total size in bytes
    /// (header + body + optional footer). The stream position is restored.
    /// </summary>
    public static bool TryGetTagSize(Stream stream, out int totalSize)
    {
        totalSize = 0;
        long start = stream.Position;
        Span<byte> header = stackalloc byte[HeaderSize];
        bool ok = stream.TryReadExactly(header);
        stream.Position = start;
        if (!ok || !IsHeader(header)) return false;

        int bodySize = ReadSyncSafe(header[6..10]);
        bool hasFooter = header[3] == 4 && (header[5] & 0x10) != 0;
        totalSize = HeaderSize + bodySize + (hasFooter ? 10 : 0);
        return true;
    }

    public static bool IsHeader(ReadOnlySpan<byte> h) =>
        h.Length >= HeaderSize
        && h[0] == 'I' && h[1] == 'D' && h[2] == '3'
        && h[3] is >= 2 and <= 4 && h[4] != 0xFF
        && (h[6] | h[7] | h[8] | h[9]) < 0x80;

    /// <summary>Parses a complete tag (starting with the "ID3" header).</summary>
    public static MusicTags Parse(ReadOnlySpan<byte> tag)
    {
        if (!IsHeader(tag)) return MusicTags.None;

        int version = tag[3];
        byte flags = tag[5];
        int bodySize = Math.Min(ReadSyncSafe(tag[6..10]), tag.Length - HeaderSize);
        byte[] body = tag.Slice(HeaderSize, bodySize).ToArray();

        // ID3v2.2/2.3 apply unsynchronisation to the whole tag.
        if (version < 4 && (flags & 0x80) != 0) body = RemoveUnsynchronisation(body);

        int pos = 0;
        if ((flags & 0x40) != 0 && version >= 3) pos = SkipExtendedHeader(body, version);

        int idLength = version == 2 ? 3 : 4;
        int frameHeaderLength = version == 2 ? 6 : 10;
        double? bpm = null;
        string? key = null;

        while (pos + frameHeaderLength <= body.Length)
        {
            var header = body.AsSpan(pos, frameHeaderLength);
            if (header[0] == 0) break; // padding

            string id = Encoding.ASCII.GetString(header[..idLength]);
            int size = version switch
            {
                2 => (header[3] << 16) | (header[4] << 8) | header[5],
                3 => (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(header[4..8]), int.MaxValue),
                _ => ReadSyncSafe(header[4..8]),
            };
            pos += frameHeaderLength;
            if (size <= 0 || pos + size > body.Length) break;

            var data = body.AsSpan(pos, size);
            if (version == 4)
            {
                byte formatFlags = header[9];
                if ((formatFlags & 0x01) != 0 && data.Length >= 4) data = data[4..]; // data length indicator
                if ((formatFlags & 0x02) != 0) data = RemoveUnsynchronisation(data.ToArray());
            }

            if (id is "TBPM" or "TBP")
                bpm ??= ParseBpm(DecodeText(data));
            else if (id is "TKEY" or "TKE")
                key ??= NullIfEmpty(DecodeText(data));

            pos += size;
        }

        return new MusicTags(bpm, key);
    }

    internal static double? ParseBpm(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim().Replace(',', '.');
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v < 1000
            ? v
            : null;
    }

    internal static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string DecodeText(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return "";
        byte encoding = data[0];
        var text = data[1..];
        string s = encoding switch
        {
            0 => Encoding.Latin1.GetString(text),
            1 => DecodeUtf16WithBom(text),
            2 => Encoding.BigEndianUnicode.GetString(text),
            3 => Encoding.UTF8.GetString(text),
            _ => Encoding.Latin1.GetString(text),
        };
        // Multiple values are null-separated; take the first.
        int nul = s.IndexOf('\0');
        return nul >= 0 ? s[..nul] : s;
    }

    private static string DecodeUtf16WithBom(ReadOnlySpan<byte> text)
    {
        if (text.Length >= 2 && text[0] == 0xFE && text[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(text[2..]);
        if (text.Length >= 2 && text[0] == 0xFF && text[1] == 0xFE) return Encoding.Unicode.GetString(text[2..]);
        return Encoding.Unicode.GetString(text);
    }

    private static int SkipExtendedHeader(byte[] body, int version)
    {
        if (body.Length < 4) return body.Length;
        int size = version == 3
            ? (int)BinaryPrimitives.ReadUInt32BigEndian(body) + 4 // v2.3 size excludes the size field
            : ReadSyncSafe(body.AsSpan(0, 4));                     // v2.4 size includes it
        return Math.Clamp(size, 0, body.Length);
    }

    private static byte[] RemoveUnsynchronisation(byte[] data)
    {
        var result = new List<byte>(data.Length);
        for (int i = 0; i < data.Length; i++)
        {
            result.Add(data[i]);
            if (data[i] == 0xFF && i + 1 < data.Length && data[i + 1] == 0x00) i++;
        }
        return result.ToArray();
    }

    internal static int ReadSyncSafe(ReadOnlySpan<byte> b) =>
        ((b[0] & 0x7F) << 21) | ((b[1] & 0x7F) << 14) | ((b[2] & 0x7F) << 7) | (b[3] & 0x7F);
}
