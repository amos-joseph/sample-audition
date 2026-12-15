using System.Buffers.Binary;
using System.Text;
using NAudio.Wave;

namespace SampleAudition.Core.Tests;

/// <summary>Builds small, real audio files in memory for parser tests.</summary>
internal static class TestAudio
{
    public static byte[] Wav(WaveFormat format, TimeSpan duration, params (string Id, byte[] Data)[] extraChunks)
    {
        var ms = new MemoryStream();
        using (var writer = new WaveFileWriter(new IgnoreDisposeStream(ms), format))
        {
            foreach (var (id, data) in extraChunks) writer.AddChunk(id, data, ChunkPosition.BeforeData);
            int bytes = (int)(format.AverageBytesPerSecond * duration.TotalSeconds);
            bytes -= bytes % format.BlockAlign;
            writer.Write(new byte[bytes], 0, bytes);
        }
        return ms.ToArray();
    }

    public static byte[] AcidChunk(uint flags, ushort rootNote, float tempo)
    {
        var b = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(b, flags);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), rootNote);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), 4); // beats
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(16), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(18), 4);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(20), tempo);
        return b;
    }

    /// <summary>An ID3v2.3 or 2.4 tag with the given text frames (encoding byte chosen by <paramref name="textEncoding"/>).</summary>
    public static byte[] Id3Tag(int version, byte textEncoding, params (string Id, string Text)[] frames)
    {
        var body = new MemoryStream();
        foreach (var (id, text) in frames)
        {
            byte[] textBytes = textEncoding switch
            {
                0 => Encoding.Latin1.GetBytes(text),
                1 => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)],
                3 => Encoding.UTF8.GetBytes(text),
                _ => throw new ArgumentOutOfRangeException(nameof(textEncoding)),
            };
            int size = 1 + textBytes.Length;
            body.Write(Encoding.ASCII.GetBytes(id));
            var sizeBytes = new byte[4];
            if (version == 4) WriteSyncSafe(sizeBytes, size);
            else BinaryPrimitives.WriteInt32BigEndian(sizeBytes, size);
            body.Write(sizeBytes);
            body.Write([0, 0]); // flags
            body.WriteByte(textEncoding);
            body.Write(textBytes);
        }
        body.Write(new byte[16]); // padding

        var header = new byte[10];
        header[0] = (byte)'I'; header[1] = (byte)'D'; header[2] = (byte)'3';
        header[3] = (byte)version;
        WriteSyncSafe(header.AsSpan(6), (int)body.Length);
        return [.. header, .. body.ToArray()];
    }

    /// <summary>An ID3v2.2 tag (3-character frame IDs, 3-byte sizes).</summary>
    public static byte[] Id3v22Tag(params (string Id, string Text)[] frames)
    {
        var body = new MemoryStream();
        foreach (var (id, text) in frames)
        {
            var textBytes = Encoding.Latin1.GetBytes(text);
            int size = 1 + textBytes.Length;
            body.Write(Encoding.ASCII.GetBytes(id));
            body.Write([(byte)(size >> 16), (byte)(size >> 8), (byte)size]);
            body.WriteByte(0);
            body.Write(textBytes);
        }
        var header = new byte[10];
        header[0] = (byte)'I'; header[1] = (byte)'D'; header[2] = (byte)'3'; header[3] = 2;
        WriteSyncSafe(header.AsSpan(6), (int)body.Length);
        return [.. header, .. body.ToArray()];
    }

    public static byte[] Aiff(short channels, uint frames, short bits, double sampleRate, bool aifc = false, byte[]? id3 = null)
    {
        var chunks = new MemoryStream();

        var comm = new byte[aifc ? 24 : 18];
        BinaryPrimitives.WriteInt16BigEndian(comm, channels);
        BinaryPrimitives.WriteUInt32BigEndian(comm.AsSpan(2), frames);
        BinaryPrimitives.WriteInt16BigEndian(comm.AsSpan(6), bits);
        WriteExtended(comm.AsSpan(8), sampleRate);
        if (aifc) Encoding.ASCII.GetBytes("NONE").CopyTo(comm, 18);
        WriteChunkBE(chunks, "COMM", comm);

        if (id3 is not null) WriteChunkBE(chunks, "ID3 ", id3);

        int dataBytes = (int)(frames * channels * (bits / 8));
        WriteChunkBE(chunks, "SSND", new byte[8 + dataBytes]);

        var file = new MemoryStream();
        file.Write("FORM"u8);
        var size = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(size, (int)chunks.Length + 4);
        file.Write(size);
        file.Write(aifc ? "AIFC"u8 : "AIFF"u8);
        chunks.WriteTo(file);
        return file.ToArray();
    }

    public static byte[] Flac(int sampleRate, int channels, int bits, ulong totalSamples, params string[] comments)
    {
        var file = new MemoryStream();
        file.Write("fLaC"u8);

        var info = new byte[34];
        BinaryPrimitives.WriteUInt16BigEndian(info, 4096);
        BinaryPrimitives.WriteUInt16BigEndian(info.AsSpan(2), 4096);
        ulong packed = ((ulong)sampleRate << 44) | ((ulong)(channels - 1) << 41) | ((ulong)(bits - 1) << 36) | totalSamples;
        BinaryPrimitives.WriteUInt64BigEndian(info.AsSpan(10), packed);
        WriteFlacBlock(file, 0, info, last: comments.Length == 0);

        if (comments.Length > 0)
        {
            var vc = new MemoryStream();
            var vendor = "test"u8.ToArray();
            WriteUInt32LE(vc, (uint)vendor.Length);
            vc.Write(vendor);
            WriteUInt32LE(vc, (uint)comments.Length);
            foreach (var c in comments)
            {
                var bytes = Encoding.UTF8.GetBytes(c);
                WriteUInt32LE(vc, (uint)bytes.Length);
                vc.Write(bytes);
            }
            WriteFlacBlock(file, 4, vc.ToArray(), last: true);
        }

        file.Write(new byte[64]); // stand-in for audio frames
        return file.ToArray();
    }

    /// <summary>MPEG-1 Layer III, 44.1 kHz, joint stereo, 128 kbps: 417 bytes per frame (no padding).</summary>
    public static readonly byte[] Mp3FrameHeader128k = [0xFF, 0xFB, 0x90, 0x40];
    public const int Mp3FrameLength128k = 417;

    public static byte[] Mp3Cbr(int frameCount, byte[]? id3 = null, bool id3v1 = false)
    {
        var file = new MemoryStream();
        if (id3 is not null) file.Write(id3);
        for (int i = 0; i < frameCount; i++)
        {
            var frame = new byte[Mp3FrameLength128k];
            Mp3FrameHeader128k.CopyTo(frame, 0);
            file.Write(frame);
        }
        if (id3v1)
        {
            var tag = new byte[128];
            "TAG"u8.CopyTo(tag);
            file.Write(tag);
        }
        return file.ToArray();
    }

    /// <summary>A VBR-style file: the first frame carries a Xing header claiming <paramref name="declaredFrames"/>.</summary>
    public static byte[] Mp3WithXing(uint declaredFrames, int actualFrames = 4, string marker = "Xing")
    {
        var data = Mp3Cbr(actualFrames);
        const int xingOffset = 4 + 32; // MPEG-1 stereo side info
        Encoding.ASCII.GetBytes(marker).CopyTo(data, xingOffset);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(xingOffset + 4), 0x1); // frames field present
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(xingOffset + 8), declaredFrames);
        return data;
    }

    private static void WriteSyncSafe(Span<byte> b, int value)
    {
        b[0] = (byte)((value >> 21) & 0x7F);
        b[1] = (byte)((value >> 14) & 0x7F);
        b[2] = (byte)((value >> 7) & 0x7F);
        b[3] = (byte)(value & 0x7F);
    }

    private static void WriteChunkBE(Stream s, string id, byte[] data)
    {
        s.Write(Encoding.ASCII.GetBytes(id));
        var size = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(size, data.Length);
        s.Write(size);
        s.Write(data);
        if ((data.Length & 1) != 0) s.WriteByte(0);
    }

    private static void WriteFlacBlock(Stream s, int type, byte[] data, bool last)
    {
        s.WriteByte((byte)((last ? 0x80 : 0) | type));
        s.Write([(byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length]);
        s.Write(data);
    }

    private static void WriteUInt32LE(Stream s, uint v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        s.Write(b);
    }

    /// <summary>Encodes an 80-bit extended float (positive values only).</summary>
    private static void WriteExtended(Span<byte> b, double value)
    {
        int exponent = (int)Math.Floor(Math.Log2(value));
        ulong mantissa = (ulong)(value / Math.Pow(2, exponent - 63));
        int biased = exponent + 16383;
        b[0] = (byte)(biased >> 8);
        b[1] = (byte)biased;
        BinaryPrimitives.WriteUInt64BigEndian(b[2..], mantissa);
    }

    /// <summary>Lets WaveFileWriter "dispose" a MemoryStream without closing it.</summary>
    private sealed class IgnoreDisposeStream(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        protected override void Dispose(bool disposing) => inner.Flush();
    }
}
