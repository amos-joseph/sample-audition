using System.Buffers.Binary;

namespace SampleAudition.Core.Metadata;

internal static class StreamExtensions
{
    /// <summary>Reads exactly <paramref name="buffer"/>.Length bytes, or returns false at end of stream.</summary>
    public static bool TryReadExactly(this Stream stream, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = stream.Read(buffer[total..]);
            if (n == 0) return false;
            total += n;
        }
        return true;
    }

    public static byte[] ReadBytesOrThrow(this Stream stream, int count, string what)
    {
        var bytes = new byte[count];
        if (!stream.TryReadExactly(bytes))
            throw new InvalidAudioFileException($"File ends unexpectedly while reading {what}.");
        return bytes;
    }

    /// <summary>Skips forward; seeking past the end is allowed and is detected by the next read.</summary>
    public static void Skip(this Stream stream, long count) => stream.Seek(count, SeekOrigin.Current);

    public static long Remaining(this Stream stream) => Math.Max(0, stream.Length - stream.Position);
}

internal static class FourCC
{
    public static string Read(ReadOnlySpan<byte> bytes) =>
        string.Create(4, bytes[..4].ToArray(), static (span, b) =>
        {
            for (int i = 0; i < 4; i++) span[i] = (char)b[i];
        });

    public static bool Is(ReadOnlySpan<byte> bytes, string id) =>
        bytes.Length >= 4 && bytes[0] == id[0] && bytes[1] == id[1] && bytes[2] == id[2] && bytes[3] == id[3];
}

internal static class MusicalNotes
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>Note name for a MIDI note number, ignoring octave.</summary>
    public static string NameOf(int midiNote) => Names[((midiNote % 12) + 12) % 12];
}

internal static class BigEndian
{
    /// <summary>Decodes an 80-bit IEEE 754 extended-precision float (used for AIFF sample rates).</summary>
    public static double ReadExtended(ReadOnlySpan<byte> b)
    {
        int exponent = ((b[0] & 0x7F) << 8) | b[1];
        ulong mantissa = BinaryPrimitives.ReadUInt64BigEndian(b[2..10]);
        if (exponent == 0 && mantissa == 0) return 0;
        if (exponent == 0x7FFF) return double.NaN;
        double value = mantissa * Math.Pow(2, exponent - 16383 - 63);
        return (b[0] & 0x80) != 0 ? -value : value;
    }
}
