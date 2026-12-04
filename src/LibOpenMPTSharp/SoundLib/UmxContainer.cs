// Port of soundlib/ContainerUMX.cpp and UMXTools.cpp (UMX/Unreal package
// module ripper) for libopenmpt-sharp. BSD-3-Clause; see LICENSE-OPENMPT.

using System;
using System.Collections.Generic;

namespace LibOpenMPT.SoundLib;

/// <summary>Extracts the first "music" object from an Unreal UMX package.</summary>
internal static class UmxContainer
{
    private const uint Magic = 0x9E2A83C1; // little-endian bytes C1 83 2A 9E
    private const int HeaderSize = 36;

    private struct Cursor
    {
        public byte[] Data;
        public int Pos;

        public bool CanRead(int count) => Pos >= 0 && count >= 0 && Pos + count <= Data.Length;

        public byte ReadByte()
        {
            if (!CanRead(1))
                throw new InvalidOperationException("UMX truncated");
            return Data[Pos++];
        }

        public uint ReadUInt32()
        {
            if (!CanRead(4))
                throw new InvalidOperationException("UMX truncated");
            uint value = (uint)(Data[Pos] | (Data[Pos + 1] << 8) | (Data[Pos + 2] << 16) | (Data[Pos + 3] << 24));
            Pos += 4;
            return value;
        }

        public void Skip(int count)
        {
            if (!CanRead(count))
                throw new InvalidOperationException("UMX truncated");
            Pos += count;
        }

        public int ReadIndex()
        {
            byte b = ReadByte();
            bool signed = (b & 0x80) != 0;
            uint result = (uint)(b & 0x3F);
            int shift = 6;
            if ((b & 0x40) != 0)
            {
                do
                {
                    b = ReadByte();
                    uint data = (uint)(b & 0x7F) << shift;
                    result |= data;
                    shift += 7;
                } while ((b & 0x80) != 0 && shift < 32);
            }

            if (signed && result <= int.MaxValue)
                return -(int)result;
            if (signed)
                return int.MinValue;
            return (int)result;
        }

        public string ReadNameString(ushort packageVersion)
        {
            if (packageVersion >= 64)
            {
                int length = ReadIndex();
                if (length <= 0)
                    return string.Empty;
            }

            var chars = new List<char>();
            byte c;
            while ((c = ReadByte()) != 0)
            {
                if (c >= 'A' && c <= 'Z')
                    c = (byte)(c - 'A' + 'a');
                chars.Add((char)c);
            }
            Skip(4); // object flags
            return new string(chars.ToArray());
        }
    }

    public static bool TryExtract(byte[] data, out byte[] moduleData)
    {
        moduleData = Array.Empty<byte>();
        if (data == null || data.Length < HeaderSize)
            return false;

        var header = new Cursor { Data = data, Pos = 0 };
        if (header.ReadUInt32() != Magic)
            return false;
        ushort packageVersion = (ushort)(header.ReadByte() | (header.ReadByte() << 8));
        header.Skip(2); // license mode
        header.Skip(4); // flags
        uint nameCount = header.ReadUInt32();
        uint nameOffset = header.ReadUInt32();
        uint exportCount = header.ReadUInt32();
        uint exportOffset = header.ReadUInt32();
        uint importCount = header.ReadUInt32();
        uint importOffset = header.ReadUInt32();

        if (nameCount == 0 || exportCount == 0 || importCount == 0)
            return false;
        if (nameOffset < HeaderSize || exportOffset < HeaderSize || importOffset < HeaderSize)
            return false;
        if (nameOffset > data.Length || exportOffset > data.Length || importOffset > data.Length)
            return false;

        // Name table.
        var names = new List<string>();
        var nameCursor = new Cursor { Data = data, Pos = (int)nameOffset };
        for (uint i = 0; i < nameCount && nameCursor.CanRead(5); i++)
            names.Add(nameCursor.ReadNameString(packageVersion));

        int musicName = names.IndexOf("music");
        if (musicName < 0)
            return false;

        // Import table: keep the imported object names; export class indices
        // refer into this list.
        var classes = new List<int>();
        var importCursor = new Cursor { Data = data, Pos = (int)importOffset };
        for (uint i = 0; i < importCount && importCursor.CanRead(4); i++)
        {
            importCursor.ReadIndex(); // class package
            importCursor.ReadIndex(); // class name
            if (packageVersion >= 60)
                importCursor.Skip(4);
            else
                importCursor.ReadIndex();
            int objectName = importCursor.ReadIndex();
            if (objectName >= 0 && objectName < names.Count)
                classes.Add(objectName);
        }

        // Export table.
        var exportCursor = new Cursor { Data = data, Pos = (int)exportOffset };
        for (uint i = 0; i < exportCount && exportCursor.CanRead(8); i++)
        {
            int objClass = ~exportCursor.ReadIndex();
            exportCursor.ReadIndex(); // parent
            if (packageVersion >= 60)
                exportCursor.Skip(4);
            int objName = exportCursor.ReadIndex();
            exportCursor.Skip(4); // flags
            int objSize = exportCursor.ReadIndex();
            int objOffset = exportCursor.ReadIndex();
            if (objSize <= 0 || objOffset <= HeaderSize)
                continue;
            if (objClass < 0 || objClass >= classes.Count)
                continue;
            if (names[classes[objClass]] != "music")
                continue;
            if (objOffset > data.Length || objSize > data.Length - objOffset)
                continue;

            var chunk = new Cursor { Data = data, Pos = objOffset };
            try
            {
                if (packageVersion < 40)
                    chunk.Skip(8);
                if (packageVersion < 60)
                    chunk.Skip(16);

                chunk.ReadIndex(); // object properties ("none")

                if (packageVersion >= 120)
                {
                    chunk.ReadIndex();
                    chunk.Skip(8);
                }
                else if (packageVersion >= 100)
                {
                    chunk.Skip(4);
                    chunk.ReadIndex();
                    chunk.Skip(4);
                }
                else if (packageVersion >= 62)
                {
                    chunk.ReadIndex();
                    chunk.Skip(4);
                }
                else
                {
                    chunk.ReadIndex();
                }

                int size = chunk.ReadIndex();
                if (size <= 0 || !chunk.CanRead(size))
                    continue;

                moduleData = new byte[size];
                Array.Copy(data, chunk.Pos, moduleData, 0, size);
                return true;
            }
            catch (InvalidOperationException)
            {
                continue;
            }
        }

        return false;
    }
}

