// Port of the memory FileReader subset used by the loaders
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;
using System.Buffers.Binary;

namespace LibOpenMPT;

internal enum StringReadMode
{
    SpacePadded,
    NullTerminated,
    MaybeNullTerminated,
}

/// <summary>
/// Little-endian, bounds-checked reader over a byte array. Positions are
/// absolute offsets into the underlying data, like OpenMPT's FileReader.
/// </summary>
internal sealed class FileReader
{
    private readonly byte[] _data;
    private readonly int _start;
    private readonly int _length;
    private int _position;

    public FileReader(byte[] data)
        : this(data, 0, data.Length)
    {
    }

    public FileReader(byte[] data, int start, int length)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));
        if (start < 0 || start > data.Length)
            throw new ArgumentOutOfRangeException(nameof(start));
        if (length < 0 || start + length > data.Length)
            throw new ArgumentOutOfRangeException(nameof(length));
        _data = data;
        _start = start;
        _length = length;
        _position = start;
    }

    public int Position => _position;
    public int Length => _length;
    public int BytesLeft => _start + _length - _position;
    public bool IsValid => _data != null;

    public bool LengthIsAtLeast(int length) => _length >= length;
    public bool CanRead(int count) => count >= 0 && _position + count <= _start + _length;

    public bool Seek(int position)
    {
        if (position < _start || position > _start + _length)
        {
            _position = position < _start ? _start : _start + _length;
            return false;
        }
        _position = position;
        return true;
    }

    public void Skip(int count)
    {
        _position += count;
        if (_position > _start + _length)
            _position = _start + _length;
        if (_position < _start)
            _position = _start;
    }

    public bool Read(Span<byte> destination)
    {
        int available = Math.Max(0, Math.Min(destination.Length, BytesLeft));
        if (available > 0)
        {
            _data.AsSpan(_position, available).CopyTo(destination);
            _position += available;
        }
        return available == destination.Length;
    }

    public byte[] ReadBytes(int count)
    {
        int available = Math.Max(0, Math.Min(count, BytesLeft));
        var result = new byte[available];
        if (available > 0)
        {
            Array.Copy(_data, _position, result, 0, available);
            _position += available;
        }
        return result;
    }

    public bool ReadArray(Span<byte> destination) => Read(destination);

    public byte ReadUInt8()
    {
        if (BytesLeft < 1)
            return 0;
        return _data[_position++];
    }

    public sbyte ReadInt8() => unchecked((sbyte)ReadUInt8());

    public ushort ReadUInt16LE() => (ushort)ReadTruncatedUIntLE(2);
    public ushort ReadUInt16BE() => (ushort)ReadTruncatedUIntBE(2);
    public short ReadInt16LE() => unchecked((short)ReadUInt16LE());
    public short ReadInt16BE() => unchecked((short)ReadUInt16BE());

    public uint ReadUint24LE() => ReadTruncatedUIntLE(3);
    public uint ReadUint24BE() => ReadTruncatedUIntBE(3);

    public uint ReadUInt32LE() => ReadTruncatedUIntLE(4);
    public uint ReadUInt32BE() => ReadTruncatedUIntBE(4);
    public int ReadInt32LE() => unchecked((int)ReadUInt32LE());
    public int ReadInt32BE() => unchecked((int)ReadUInt32BE());

    public uint ReadTruncatedUIntLE(int count)
    {
        uint value = 0;
        for (int i = 0; i < count; i++)
        {
            if (BytesLeft <= 0)
                break;
            value |= (uint)_data[_position++] << (8 * i);
        }
        return value;
    }

    public uint ReadTruncatedUIntBE(int count)
    {
        uint value = 0;
        for (int i = 0; i < count; i++)
        {
            if (BytesLeft <= 0)
                break;
            value = (value << 8) | _data[_position++];
        }
        return value;
    }

    public bool ReadMagic(string magic)
    {
        if (magic == null)
            throw new ArgumentNullException(nameof(magic));
        if (!CanRead(magic.Length))
            return false;
        for (int i = 0; i < magic.Length; i++)
        {
            if (_data[_position + i] != (byte)magic[i])
                return false;
        }
        _position += magic.Length;
        return true;
    }

    public bool ReadNullString(out string value, int maxLength = int.MaxValue)
    {
        value = string.Empty;
        int start = _position;
        int end = start;
        int limit = Math.Min(_start + _length, start + maxLength);
        while (end < limit && _data[end] != 0)
            end++;
        value = Latin1(_data, start, end - start);
        bool terminated = end < limit;
        _position = terminated ? end + 1 : end;
        return terminated;
    }

    public string ReadString(int length, int maxLength = int.MaxValue, StringReadMode mode = StringReadMode.SpacePadded)
    {
        int count = Math.Min(Math.Min(length, maxLength), Math.Max(0, BytesLeft));
        int start = _position;
        _position += count;
        if (count <= 0)
            return string.Empty;

        int end = start + count;
        if (mode == StringReadMode.NullTerminated || mode == StringReadMode.MaybeNullTerminated)
        {
            int nullIndex = Array.IndexOf(_data, (byte)0, start, count);
            if (nullIndex >= 0)
                end = nullIndex;
            else if (mode == StringReadMode.NullTerminated)
                end = start;
        }
        if (mode == StringReadMode.SpacePadded)
        {
            while (end > start && (_data[end - 1] == (byte)' ' || _data[end - 1] == 0))
                end--;
        }
        else if (mode == StringReadMode.MaybeNullTerminated)
        {
            while (end > start && _data[end - 1] == (byte)' ')
                end--;
        }

        return Latin1(_data, start, end - start);
    }

    public FileReader GetChunk(int size)
    {
        int available = Math.Max(0, Math.Min(size, BytesLeft));
        var chunk = new FileReader(_data, _position, available);
        _position += available;
        return chunk;
    }

    public FileReader GetChunkAt(int offset, int size)
    {
        if (offset < _start || offset > _start + _length)
            offset = _start;
        int available = Math.Max(0, Math.Min(size, _start + _length - offset));
        return new FileReader(_data, offset, available);
    }

    public FileReader GetChunkAtCurrentPosition(int size) => GetChunk(size);

    public byte[] GetData() => _data;

    private static string Latin1(byte[] data, int start, int count)
    {
        if (count <= 0)
            return string.Empty;
        var chars = new char[count];
        for (int i = 0; i < count; i++)
            chars[i] = (char)data[start + i];
        return new string(chars);
    }
}
