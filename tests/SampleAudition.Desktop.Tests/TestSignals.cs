using System.Buffers.Binary;

namespace SampleAudition.Desktop.Tests;

/// <summary>
/// Writes short, real (decodable) 16-bit sine-wave files for decoder tests. Every channel carries the
/// same 440 Hz tone at <see cref="Amplitude"/>, so decoded peaks should land close to that value.
/// </summary>
internal static class TestSignals
{
    public const double Amplitude = 0.5;
    private const double Frequency = 440;

    public static short[] Sine(int sampleRate, int channels, int frames)
    {
        var samples = new short[frames * channels];
        for (int f = 0; f < frames; f++)
        {
            short value = (short)Math.Round(Math.Sin(2 * Math.PI * Frequency * f / sampleRate) * Amplitude * short.MaxValue);
            for (int c = 0; c < channels; c++) samples[f * channels + c] = value;
        }
        return samples;
    }

    public static void WriteWav(string path, int sampleRate, int channels, int frames)
    {
        var samples = Sine(sampleRate, channels, frames);
        using var w = new BinaryWriter(File.Create(path));
        int dataBytes = samples.Length * 2;
        w.Write("RIFF"u8);
        w.Write(36 + dataBytes);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1); // PCM
        w.Write((short)channels);
        w.Write(sampleRate);
        w.Write(sampleRate * channels * 2);
        w.Write((short)(channels * 2));
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(dataBytes);
        foreach (short s in samples) w.Write(s);
    }

    public static void WriteAiff(string path, int sampleRate, int channels, int frames)
    {
        var samples = Sine(sampleRate, channels, frames);
        using var w = new BinaryWriter(File.Create(path));
        int dataBytes = samples.Length * 2;
        w.Write("FORM"u8);
        WriteBigEndian(w, 4 + (8 + 18) + (8 + 8 + dataBytes));
        w.Write("AIFF"u8);

        w.Write("COMM"u8);
        WriteBigEndian(w, 18);
        WriteBigEndian(w, (short)channels);
        WriteBigEndian(w, frames);
        WriteBigEndian(w, (short)16);
        w.Write(Extended80(sampleRate));

        w.Write("SSND"u8);
        WriteBigEndian(w, 8 + dataBytes);
        WriteBigEndian(w, 0); // offset
        WriteBigEndian(w, 0); // block size
        foreach (short s in samples) WriteBigEndian(w, s);
    }

    /// <summary>
    /// A valid FLAC file using only VERBATIM subframes (uncompressed samples), which every decoder
    /// must support. Keeps the test free of any native encoder.
    /// </summary>
    public static void WriteFlac(string path, int sampleRate, int channels, int frames)
    {
        const int blockSize = 4096;
        var samples = Sine(sampleRate, channels, frames);
        using var stream = File.Create(path);

        stream.Write("fLaC"u8);
        // METADATA_BLOCK_HEADER: last block, type 0 (STREAMINFO), 34 bytes.
        stream.Write([0x80, 0x00, 0x00, 34]);
        var info = new BitWriter();
        info.Write(blockSize, 16);      // min block size
        info.Write(blockSize, 16);      // max block size
        info.Write(0, 24);              // min frame size (unknown)
        info.Write(0, 24);              // max frame size (unknown)
        info.Write(sampleRate, 20);
        info.Write(channels - 1, 3);
        info.Write(16 - 1, 5);          // bits per sample
        info.Write(frames, 36);         // total samples per channel
        for (int i = 0; i < 16; i++) info.Write(0, 8); // MD5 unknown
        stream.Write(info.ToArray());

        int frameNumber = 0;
        for (int start = 0; start < frames; start += blockSize, frameNumber++)
        {
            int count = Math.Min(blockSize, frames - start);
            var frame = new BitWriter();
            frame.Write(0b11111111111110, 14); // sync
            frame.Write(0, 1);                  // reserved
            frame.Write(0, 1);                  // fixed block size
            frame.Write(0b0111, 4);             // block size: 16-bit value at end of header
            frame.Write(0b0000, 4);             // sample rate: from STREAMINFO
            frame.Write(channels - 1, 4);       // independent channels
            frame.Write(0b000, 3);              // sample size: from STREAMINFO
            frame.Write(0, 1);                  // reserved
            if (frameNumber >= 128) throw new NotSupportedException("Keep test files under 128 frames.");
            frame.Write(frameNumber, 8);        // UTF-8 coded frame number (single byte below 128)
            frame.Write(count - 1, 16);
            frame.Write(Crc8(frame.ToArray()), 8);

            for (int c = 0; c < channels; c++)
            {
                frame.Write(0, 1);              // padding
                frame.Write(0b000001, 6);       // VERBATIM
                frame.Write(0, 1);              // no wasted bits
                for (int i = 0; i < count; i++) frame.Write(samples[(start + i) * channels + c] & 0xFFFF, 16);
            }
            frame.PadToByte();
            byte[] body = frame.ToArray();
            stream.Write(body);
            ushort crc = Crc16(body);
            stream.Write([(byte)(crc >> 8), (byte)crc]);
        }
    }

    private static void WriteBigEndian(BinaryWriter w, int value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b, value);
        w.Write(b);
    }

    private static void WriteBigEndian(BinaryWriter w, short value)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteInt16BigEndian(b, value);
        w.Write(b);
    }

    /// <summary>IEEE 754 80-bit extended float, as used for AIFF sample rates.</summary>
    private static byte[] Extended80(double value)
    {
        int exponent = (int)Math.Floor(Math.Log2(value));
        ulong mantissa = (ulong)(value / Math.Pow(2, exponent) * (1UL << 63));
        var bytes = new byte[10];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)(exponent + 16383));
        BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(2), mantissa);
        return bytes;
    }

    internal static byte Crc8(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++) crc = (byte)((crc & 0x80) != 0 ? (crc << 1) ^ 0x07 : crc << 1);
        }
        return crc;
    }

    internal static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0;
        foreach (byte b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++) crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x8005 : crc << 1);
        }
        return crc;
    }

    /// <summary>MSB-first bit packer.</summary>
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _current;
        private int _bits;

        public void Write(long value, int bitCount)
        {
            for (int i = bitCount - 1; i >= 0; i--)
            {
                _current = (_current << 1) | (int)((value >> i) & 1);
                if (++_bits == 8)
                {
                    _bytes.Add((byte)_current);
                    _current = 0;
                    _bits = 0;
                }
            }
        }

        public void PadToByte()
        {
            while (_bits != 0) Write(0, 1);
        }

        public byte[] ToArray()
        {
            if (_bits != 0) throw new InvalidOperationException("Not byte-aligned.");
            return [.. _bytes];
        }
    }
}
