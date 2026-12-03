using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LibOpenMPT.Tools;

/// <summary>Decoded WAV data, always normalized to interleaved float.</summary>
public sealed class WavData
{
    public int SampleRate { get; init; }
    public int Channels { get; init; }
    public int BitsPerSample { get; init; }
    public bool IsFloat { get; init; }
    public float[] Samples { get; init; } = Array.Empty<float>();

    public long FrameCount => Channels > 0 ? Samples.LongLength / Channels : 0;
}

/// <summary>Minimal RIFF/WAVE reader and float32 writer used by the dev tools.</summary>
public static class WavIO
{
    public static WavData Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 12
            || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF"
            || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
        {
            throw new InvalidDataException("Not a RIFF/WAVE file: " + path);
        }

        int formatTag = 0;
        int channels = 0;
        int sampleRate = 0;
        int bitsPerSample = 0;
        byte[]? data = null;

        int pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            string id = Encoding.ASCII.GetString(bytes, pos, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(pos + 4, 4));
            pos += 8;
            if (size < 0 || pos + size > bytes.Length)
                size = Math.Max(0, bytes.Length - pos);

            if (id == "fmt " && size >= 16)
            {
                formatTag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos, 2));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos + 2, 2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(pos + 4, 4));
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos + 14, 2));
                if (formatTag == 0xFFFE && size >= 40)
                    formatTag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(pos + 24, 2));
            }
            else if (id == "data")
            {
                data = new byte[size];
                Buffer.BlockCopy(bytes, pos, data, 0, size);
            }

            pos += size;
            if ((size & 1) != 0)
                pos++;
        }

        if (channels <= 0 || sampleRate <= 0 || data == null)
            throw new InvalidDataException("Missing fmt/data chunk: " + path);

        bool isFloat = formatTag == 3;
        float[] samples;

        if (formatTag == 3)
        {
            if (bitsPerSample != 32)
                throw new InvalidDataException("Unsupported float WAV bit depth: " + bitsPerSample);
            samples = new float[data.Length / 4];
            for (int i = 0, o = 0; i + 4 <= data.Length; i += 4, o++)
                samples[o] = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(i, 4));
        }
        else if (formatTag == 1)
        {
            switch (bitsPerSample)
            {
                case 16:
                    samples = new float[data.Length / 2];
                    for (int i = 0, o = 0; i + 2 <= data.Length; i += 2, o++)
                        samples[o] = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(i, 2)) / 32768f;
                    break;
                case 24:
                    samples = new float[data.Length / 3];
                    for (int i = 0, o = 0; i + 3 <= data.Length; i += 3, o++)
                    {
                        int v = data[i] | (data[i + 1] << 8) | (data[i + 2] << 16);
                        if ((v & 0x800000) != 0)
                            v |= unchecked((int)0xFF000000);
                        samples[o] = v / 8388608f;
                    }
                    break;
                case 32:
                    samples = new float[data.Length / 4];
                    for (int i = 0, o = 0; i + 4 <= data.Length; i += 4, o++)
                        samples[o] = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i, 4)) / 2147483648f;
                    break;
                case 8:
                    samples = new float[data.Length];
                    for (int i = 0; i < data.Length; i++)
                        samples[i] = (data[i] - 128) / 128f;
                    break;
                default:
                    throw new InvalidDataException("Unsupported PCM bit depth: " + bitsPerSample);
            }
        }
        else
        {
            throw new InvalidDataException("Unsupported WAV format tag: " + formatTag);
        }

        return new WavData
        {
            SampleRate = sampleRate,
            Channels = channels,
            BitsPerSample = bitsPerSample,
            IsFloat = isFloat,
            Samples = samples,
        };
    }

    public static void WriteFloat32(string path, int sampleRate, int channels, ReadOnlySpan<float> interleaved)
    {
        using var writer = new WavWriter(path, sampleRate, channels);
        writer.Write(interleaved);
    }
}

/// <summary>Streaming 32-bit IEEE float WAV writer.</summary>
public sealed class WavWriter : IDisposable
{
    private const int HeaderSize = 44;

    private readonly FileStream _stream;
    private readonly int _channels;
    private readonly int _sampleRate;
    private long _dataBytes;
    private bool _finished;

    public WavWriter(string path, int sampleRate, int channels)
    {
        if (channels <= 0)
            throw new ArgumentOutOfRangeException(nameof(channels));
        _sampleRate = sampleRate;
        _channels = channels;

        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        _stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
        Span<byte> header = stackalloc byte[HeaderSize];
        header.Clear();

        WriteAscii(header.Slice(0, 4), "RIFF");
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(4, 4), 0);
        WriteAscii(header.Slice(8, 4), "WAVE");
        WriteAscii(header.Slice(12, 4), "fmt ");
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(16, 4), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(20, 2), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(22, 2), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(28, 4), sampleRate * channels * 4);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(32, 2), (ushort)(channels * 4));
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(34, 2), 32);
        WriteAscii(header.Slice(36, 4), "data");
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(40, 4), 0);

        _stream.Write(header);
    }

    public long DataBytes => _dataBytes;

    public long FrameCount => _channels > 0 ? _dataBytes / (_channels * 4) : 0;

    public void Write(ReadOnlySpan<float> interleaved)
    {
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(interleaved);
        _stream.Write(bytes);
        _dataBytes += bytes.Length;
    }

    private void Finish()
    {
        if (_finished)
            return;
        _finished = true;

        long riffSize = 36 + _dataBytes;
        Span<byte> value = stackalloc byte[4];

        _stream.Seek(4, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(value, checked((int)riffSize));
        _stream.Write(value);

        _stream.Seek(40, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(value, checked((int)_dataBytes));
        _stream.Write(value);

        _stream.Flush();
    }

    private static void WriteAscii(Span<byte> dest, string text)
    {
        for (int i = 0; i < dest.Length; i++)
            dest[i] = (byte)text[i];
    }

    public void Dispose()
    {
        Finish();
        _stream.Dispose();
    }
}

/// <summary>Streaming 16-bit integer PCM WAV writer.</summary>
public sealed class WavWriterInt16 : IDisposable
{
    private const int HeaderSize = 44;

    private readonly FileStream _stream;
    private readonly int _channels;
    private readonly int _sampleRate;
    private long _dataBytes;
    private bool _finished;

    public WavWriterInt16(string path, int sampleRate, int channels)
    {
        if (channels <= 0)
            throw new ArgumentOutOfRangeException(nameof(channels));
        _sampleRate = sampleRate;
        _channels = channels;

        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        _stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
        Span<byte> header = stackalloc byte[HeaderSize];
        header.Clear();

        WriteAscii(header.Slice(0, 4), "RIFF");
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(4, 4), 0);
        WriteAscii(header.Slice(8, 4), "WAVE");
        WriteAscii(header.Slice(12, 4), "fmt ");
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(16, 4), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(20, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(22, 2), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(28, 4), sampleRate * channels * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(32, 2), (ushort)(channels * 2));
        BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(34, 2), 16);
        WriteAscii(header.Slice(36, 4), "data");
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(40, 4), 0);

        _stream.Write(header);
    }

    public long DataBytes => _dataBytes;
    public long FrameCount => _channels > 0 ? _dataBytes / (_channels * 2) : 0;

    public void Write(ReadOnlySpan<short> interleaved)
    {
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(interleaved);
        _stream.Write(bytes);
        _dataBytes += bytes.Length;
    }

    private void Finish()
    {
        if (_finished)
            return;
        _finished = true;

        long riffSize = 36 + _dataBytes;
        Span<byte> value = stackalloc byte[4];

        _stream.Seek(4, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(value, checked((int)riffSize));
        _stream.Write(value);

        _stream.Seek(40, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(value, checked((int)_dataBytes));
        _stream.Write(value);

        _stream.Flush();
    }

    private static void WriteAscii(Span<byte> dest, string text)
    {
        for (int i = 0; i < dest.Length; i++)
            dest[i] = (byte)text[i];
    }

    public void Dispose()
    {
        Finish();
        _stream.Dispose();
    }
}
