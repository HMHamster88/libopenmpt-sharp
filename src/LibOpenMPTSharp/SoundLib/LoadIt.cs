// Port of soundlib/Load_it.cpp and ITTools.cpp for Impulse Tracker modules
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    private struct ItFileHeader
    {
        public string id;
        public string songName;
        public byte highlightMinor;
        public byte highlightMajor;
        public ushort ordNum;
        public ushort insNum;
        public ushort smpNum;
        public ushort patNum;
        public ushort cwtv;
        public ushort cmwt;
        public ushort flags;
        public ushort special;
        public byte globalVol;
        public byte mv;
        public byte speed;
        public byte tempo;
        public byte sep;
        public byte pwd;
        public ushort msgLength;
        public uint msgOffset;
        public uint reserved;
        public byte[] chnPan;
        public byte[] chnVol;
    }

    private struct ItSampleHeader
    {
        public string id;
        public string filename;
        public byte gvl;
        public byte flags;
        public byte vol;
        public string name;
        public byte cvt;
        public byte dfp;
        public uint length;
        public uint loopBegin;
        public uint loopEnd;
        public uint c5Speed;
        public uint susBegin;
        public uint susEnd;
        public uint samplePointer;
        public byte vis;
        public byte vid;
        public byte vir;
        public byte vit;
    }

    private static ItFileHeader ReadItHeader(FileReader file)
    {
        var h = new ItFileHeader();
        h.id = file.ReadString(4, 4, StringReadMode.MaybeNullTerminated);
        h.songName = file.ReadString(26, 26, StringReadMode.NullTerminated);
        h.highlightMinor = file.ReadUInt8();
        h.highlightMajor = file.ReadUInt8();
        h.ordNum = file.ReadUInt16LE();
        h.insNum = file.ReadUInt16LE();
        h.smpNum = file.ReadUInt16LE();
        h.patNum = file.ReadUInt16LE();
        h.cwtv = file.ReadUInt16LE();
        h.cmwt = file.ReadUInt16LE();
        h.flags = file.ReadUInt16LE();
        h.special = file.ReadUInt16LE();
        h.globalVol = file.ReadUInt8();
        h.mv = file.ReadUInt8();
        h.speed = file.ReadUInt8();
        h.tempo = file.ReadUInt8();
        h.sep = file.ReadUInt8();
        h.pwd = file.ReadUInt8();
        h.msgLength = file.ReadUInt16LE();
        h.msgOffset = file.ReadUInt32LE();
        h.reserved = file.ReadUInt32LE();
        h.chnPan = file.ReadBytes(64);
        h.chnVol = file.ReadBytes(64);
        return h;
    }

    private static ItSampleHeader ReadItSampleHeader(FileReader file)
    {
        var s = new ItSampleHeader();
        s.id = file.ReadString(4, 4, StringReadMode.MaybeNullTerminated);
        s.filename = file.ReadString(13, 13, StringReadMode.NullTerminated);
        s.gvl = file.ReadUInt8();
        s.flags = file.ReadUInt8();
        s.vol = file.ReadUInt8();
        s.name = file.ReadString(26, 26, StringReadMode.NullTerminated);
        s.cvt = file.ReadUInt8();
        s.dfp = file.ReadUInt8();
        s.length = file.ReadUInt32LE();
        s.loopBegin = file.ReadUInt32LE();
        s.loopEnd = file.ReadUInt32LE();
        s.c5Speed = file.ReadUInt32LE();
        s.susBegin = file.ReadUInt32LE();
        s.susEnd = file.ReadUInt32LE();
        s.samplePointer = file.ReadUInt32LE();
        s.vis = file.ReadUInt8();
        s.vid = file.ReadUInt8();
        s.vir = file.ReadUInt8();
        s.vit = file.ReadUInt8();
        return s;
    }

    private static void ConvertItSampleHeader(ref ModSample sample, in ItSampleHeader h)
    {
        sample.Initialize(ModType.IT);
        sample.SetDefaultCuePoints();
        sample.filename = h.filename;
        sample.nVolume = (ushort)Math.Min(h.vol * 4, 256);
        sample.nGlobalVol = Math.Min(h.gvl, (byte)64);
        sample.nPan = (ushort)Math.Min((h.dfp & 0x7F) * 4, 256);
        if ((h.dfp & 0x80) != 0)
            sample.uFlags |= SampleFlags.CHN_PANNING;

        if ((h.flags & 0x10) != 0) sample.uFlags |= SampleFlags.CHN_LOOP;
        if ((h.flags & 0x20) != 0) sample.uFlags |= SampleFlags.CHN_SUSTAINLOOP;
        if ((h.flags & 0x40) != 0) sample.uFlags |= SampleFlags.CHN_PINGPONGLOOP;
        if ((h.flags & 0x80) != 0) sample.uFlags |= SampleFlags.CHN_PINGPONGSUSTAIN;

        sample.nC5Speed = h.c5Speed;
        if (sample.nC5Speed == 0) sample.nC5Speed = 8363;
        if (sample.nC5Speed < 256) sample.nC5Speed = 256;

        sample.nLength = h.length;
        sample.nLoopStart = h.loopBegin;
        sample.nLoopEnd = h.loopEnd;
        sample.nSustainStart = h.susBegin;
        sample.nSustainEnd = h.susEnd;
        sample.SanitizeLoops();

        sample.nVibType = (VibratoType)ItToXmVibrato(h.vit & 7);
        sample.nVibRate = h.vis;
        sample.nVibDepth = (byte)(h.vid & 0x7F);
        sample.nVibSweep = h.vir;
    }

    private static int ItToXmVibrato(int type) => type switch
    {
        0 => 0, // sine
        1 => 3, // ramp down
        2 => 2, // square
        3 => 4, // random
        4 => 1, // ramp up
        _ => 0,
    };

    private static void ConvertItEnvelope(InstrumentEnvelope env, byte[] data, int offset,
        int envOffset, int maxNodes)
    {
        byte flags = data[offset];
        byte num = data[offset + 1];
        byte lpb = data[offset + 2];
        byte lpe = data[offset + 3];
        byte slb = data[offset + 4];
        byte sle = data[offset + 5];

        env.dwFlags = 0;
        if ((flags & 0x01) != 0) env.dwFlags |= EnvelopeFlags.ENV_ENABLED;
        if ((flags & 0x02) != 0) env.dwFlags |= EnvelopeFlags.ENV_LOOP;
        if ((flags & 0x04) != 0) env.dwFlags |= EnvelopeFlags.ENV_SUSTAIN;
        if ((flags & 0x08) != 0) env.dwFlags |= EnvelopeFlags.ENV_CARRY;
        if ((flags & 0x80) != 0) env.dwFlags |= EnvelopeFlags.ENV_FILTER;

        env.Clear();
        int count = Math.Min(num, maxNodes);
        for (int i = 0; i < count; i++)
        {
            sbyte value = (sbyte)data[offset + 6 + i * 3];
            ushort tick = (ushort)(data[offset + 7 + i * 3] | (data[offset + 8 + i * 3] << 8));
            int v = Util.Clip(value + envOffset, 0, 64);
            if (i > 0 && tick < env[i - 1].tick && (tick & 0xFF00) == 0)
            {
                tick |= (ushort)(env[i - 1].tick & 0xFF00);
                if (tick < env[i - 1].tick)
                    tick += 0x100;
            }
            env.Add(new EnvelopeNode(tick, (byte)v));
        }

        env.nLoopStart = (byte)Math.Min(lpb, maxNodes);
        env.nLoopEnd = (byte)Util.Clip(lpe, env.nLoopStart, maxNodes);
        env.nSustainStart = (byte)Math.Min(slb, maxNodes);
        env.nSustainEnd = (byte)Util.Clip(sle, env.nSustainStart, maxNodes);
    }

    private void ConvertItInstrument(ModInstrument ins, byte[] data)
    {
        ins.name = ReadLatin1(data, 32, 26);
        ins.filename = ReadLatin1(data, 4, 13);
        ushort fadeout = (ushort)(data[20] | (data[21] << 8));
        ins.nFadeOut = (ushort)(fadeout << 5);
        ins.nGlobalVol = (ushort)Math.Min(data[24] / 2, 64);
        ushort pan = (ushort)((data[25] & 0x7F) * 4);
        ins.nPan = pan > 256 ? (ushort)128 : pan;
        ins.dwFlags = (data[25] & 0x80) == 0 ? InstrumentFlags.INS_SETPANNING : 0;

        ins.nVolSwing = Math.Min(data[26], (byte)100);
        ins.nPanSwing = Math.Min(data[27], (byte)64);

        ins.nNNA = (NewNoteAction)Math.Min(data[17], (byte)3);
        ins.nDCT = (DuplicateCheckType)Math.Min(data[18], (byte)4);
        ins.nDNA = (DuplicateNoteAction)Math.Min(data[19], (byte)2);

        ins.nPPS = unchecked((sbyte)data[22]);
        ins.nPPC = data[23];
        ins.SetCutoff((byte)(data[58] & 0x7F), (data[58] & 0x80) != 0);
        ins.SetResonance((byte)(data[59] & 0x7F), (data[59] & 0x80) != 0);
        ins.nMidiChannel = data[60];
        if (ins.nMidiChannel >= 128)
        {
            ins.nMixPlug = (byte)(ins.nMidiChannel - 128);
            ins.nMidiChannel = 0;
        }
        ins.nMidiProgram = data[61] < 128 ? (byte)(data[61] + 1) : (byte)0;

        ConvertItEnvelope(ins.VolEnv, data, 304, 0, 25);
        ConvertItEnvelope(ins.PanEnv, data, 386, 32, 25);
        ConvertItEnvelope(ins.PitchEnv, data, 468, 32, 25);

        for (int i = 0; i < 120; i++)
        {
            byte note = data[64 + i * 2];
            byte smp = data[65 + i * 2];
            ins.Keyboard[i] = smp;
            ins.NoteMap[i] = note < 120 ? (byte)(note + ModCommand.NOTE_MIN) : (byte)(i + ModCommand.NOTE_MIN);
        }

        ins.Sanitize(ModType.IT);
    }

    private static string ReadLatin1(byte[] data, int offset, int length)
    {
        int end = Math.Min(data.Length, offset + length);
        while (end > offset && (data[end - 1] == 0 || data[end - 1] == (byte)' '))
            end--;
        var chars = new char[end - offset];
        for (int i = 0; i < chars.Length; i++)
            chars[i] = (char)data[offset + i];
        return new string(chars);
    }

    private sealed class ItBitReader
    {
        private readonly byte[] _data;
        private int _pos;
        private uint _buf;
        private int _bits;

        public ItBitReader(byte[] data) => _data = data;

        public int ReadBits(int count)
        {
            while (_bits < count)
            {
                if (_pos >= _data.Length)
                    throw new InvalidOperationException("IT sample data truncated");
                _buf |= (uint)_data[_pos++] << _bits;
                _bits += 8;
            }
            uint value = _buf & ((1u << count) - 1);
            _buf >>= count;
            _bits -= count;
            return (int)value;
        }
    }

    private static bool ReadItSampleData(ModSample sample, in ItSampleHeader h, ushort cwtv, FileReader file)
    {
        if (sample.nLength == 0 || h.samplePointer == 0)
            return false;

        bool is16 = (h.flags & 0x02) != 0;
        bool isStereo = (h.flags & 0x04) != 0 && cwtv >= 0x214;
        bool compressed = (h.flags & 0x08) != 0;
        bool isSigned = (h.cvt & 0x01) != 0;
        bool bigEndian = (h.cvt & 0x02) != 0;
        bool delta = (h.cvt & 0x04) != 0;

        sample.uFlags |= is16 ? SampleFlags.CHN_16BIT : 0;
        sample.uFlags |= isStereo ? SampleFlags.CHN_STEREO : 0;
        if (!sample.AllocateSample())
            return false;

        int channels = isStereo ? 2 : 1;
        int length = (int)Math.Min(sample.nLength, 0x10000000u);

        if (compressed)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                int written = 0;
                while (written < length)
                {
                    if (!file.CanRead(2))
                        break;
                    int blockSize = file.ReadUInt16LE();
                    if (blockSize == 0)
                        continue;
                    byte[] block = file.ReadBytes(blockSize);
                    try
                    {
                        var reader = new ItBitReader(block);
                        if (is16)
                            DecodeItBlock16(sample.Data16!, ch, channels, length, ref written, reader, delta);
                        else
                            DecodeItBlock8(sample.Data8!, ch, channels, length, ref written, reader, delta);
                    }
                    catch (InvalidOperationException)
                    {
                        // Truncated block: continue with the next one.
                    }
                }
            }
            return true;
        }

        int bytesPerSample = is16 ? 2 : 1;
        int blockBytes = length * bytesPerSample;
        byte[] raw = file.ReadBytes(blockBytes * channels);
        if (is16)
        {
            short[] dst = sample.Data16!;
            for (int ch = 0; ch < channels; ch++)
            {
                int acc = 0;
                int block = ch * blockBytes;
                for (int i = 0; i < length; i++)
                {
                    int src = block + i * 2;
                    if (src + 1 >= raw.Length)
                        break;
                    ushort u = bigEndian
                        ? (ushort)((raw[src] << 8) | raw[src + 1])
                        : (ushort)(raw[src] | (raw[src + 1] << 8));
                    int v = isSigned ? unchecked((short)u) : unchecked((short)(u - 0x8000));
                    if (delta)
                    {
                        acc = unchecked((short)(acc + v));
                        v = acc;
                    }
                    dst[i * channels + ch] = unchecked((short)v);
                }
            }
        }
        else
        {
            sbyte[] dst = sample.Data8!;
            for (int ch = 0; ch < channels; ch++)
            {
                int acc = 0;
                int block = ch * blockBytes;
                for (int i = 0; i < length; i++)
                {
                    int src = block + i;
                    if (src >= raw.Length)
                        break;
                    int v = isSigned ? unchecked((sbyte)raw[src]) : raw[src] - 0x80;
                    if (delta)
                    {
                        acc = unchecked((sbyte)(acc + v));
                        v = acc;
                    }
                    dst[i * channels + ch] = unchecked((sbyte)v);
                }
            }
        }
        return true;
    }

    private static void DecodeItBlock8(sbyte[] dst, int channel, int channels, int length,
        ref int written, ItBitReader reader, bool it215)
    {
        int width = 9;
        int mem1 = 0, mem2 = 0;
        int start = written;
        int blockSamples = Math.Min(length - written, 0x8000);
        while (written - start < blockSamples)
        {
            if (width > 9)
                return;
            int v = reader.ReadBits(width);
            int topBit = 1 << (width - 1);
            if (width <= 6)
            {
                if (v == topBit)
                    width = ChangeItWidth(width, reader.ReadBits(3));
                else
                    WriteItSample8(dst, channel, channels, ref written, v, topBit, ref mem1, ref mem2, it215);
            }
            else if (width < 9)
            {
                if (v >= topBit - 4 && v <= topBit + 3)
                    width = ChangeItWidth(width, v - (topBit - 4));
                else
                    WriteItSample8(dst, channel, channels, ref written, v, topBit, ref mem1, ref mem2, it215);
            }
            else
            {
                if ((v & topBit) != 0)
                    width = (v & ~topBit) + 1;
                else
                    WriteItSample8(dst, channel, channels, ref written, v & ~topBit, 0, ref mem1, ref mem2, it215);
            }
            if (width > 9)
                break;
        }
    }

    private static void DecodeItBlock16(short[] dst, int channel, int channels, int length,
        ref int written, ItBitReader reader, bool it215)
    {
        int width = 17;
        int mem1 = 0, mem2 = 0;
        int start = written;
        int blockSamples = Math.Min(length - written, 0x8000 / 2);
        while (written - start < blockSamples)
        {
            if (width > 17)
                return;
            int v = reader.ReadBits(width);
            int topBit = 1 << (width - 1);
            if (width <= 6)
            {
                if (v == topBit)
                    width = ChangeItWidth(width, reader.ReadBits(4));
                else
                    WriteItSample16(dst, channel, channels, ref written, v, topBit, ref mem1, ref mem2, it215);
            }
            else if (width < 17)
            {
                if (v >= topBit - 8 && v <= topBit + 7)
                    width = ChangeItWidth(width, v - (topBit - 8));
                else
                    WriteItSample16(dst, channel, channels, ref written, v, topBit, ref mem1, ref mem2, it215);
            }
            else
            {
                if ((v & topBit) != 0)
                    width = (v & ~topBit) + 1;
                else
                    WriteItSample16(dst, channel, channels, ref written, v & ~topBit, 0, ref mem1, ref mem2, it215);
            }
            if (width > 17)
                break;
        }
    }

    private static int ChangeItWidth(int current, int width)
    {
        width++;
        if (width >= current)
            width++;
        return width;
    }

    private static void WriteItSample8(sbyte[] dst, int channel, int channels, ref int written,
        int v, int topBit, ref int mem1, ref int mem2, bool it215)
    {
        if ((v & topBit) != 0)
            v -= topBit << 1;
        mem1 += v;
        mem2 += mem1;
        dst[written * channels + channel] = unchecked((sbyte)(it215 ? mem2 : mem1));
        written++;
    }

    private static void WriteItSample16(short[] dst, int channel, int channels, ref int written,
        int v, int topBit, ref int mem1, ref int mem2, bool it215)
    {
        if ((v & topBit) != 0)
            v -= topBit << 1;
        mem1 += v;
        mem2 += mem1;
        dst[written * channels + channel] = unchecked((short)(it215 ? mem2 : mem1));
        written++;
    }

    public bool ReadIT(FileReader file)
    {
        file.Seek(0);
        if (!file.CanRead(192))
            return false;

        ItFileHeader header = ReadItHeader(file);
        if (header.id != "IMPM")
            return false;

        InitializeGlobals(ModType.IT, 1);
        m_songName = header.songName;
        m_nMinPeriod = 0;
        m_nMaxPeriod = int.MaxValue;
        headerCwtv = header.cwtv;

        m_SongFlags = 0;
        if ((header.flags & 0x08) != 0) m_SongFlags |= SongFlags.SONG_LINEARSLIDES;
        if ((header.flags & 0x10) != 0) m_SongFlags |= SongFlags.SONG_ITOLDEFFECTS;
        if ((header.flags & 0x20) != 0) m_SongFlags |= SongFlags.SONG_ITCOMPATGXX;
        if ((header.flags & 0x1000) != 0) m_SongFlags |= SongFlags.SONG_EXFILTERRANGE;

        m_nDefaultGlobalVolume = (uint)Math.Min(header.globalVol << 1, 256);
        if (header.speed != 0)
            Order.Current.SetDefaultSpeed(header.speed);
        Order.Current.SetDefaultTempoInt(Math.Max((uint)31, header.tempo));
        m_nSamplePreAmp = Math.Min(header.mv, (byte)128);
        // ChibiTracker (cwtv/cmwt 0x0214, reserved "CHBI") uses half the preamp
        // and does not have the short-sample retrigger quirk.
        if (header.cwtv == 0x0214 && header.cmwt == 0x0214 && header.reserved == 0x49424843u)
        {
            m_playBehaviourSet(PlayBehaviour.kITShortSampleRetrig, false);
            m_nSamplePreAmp /= 2;
        }

        byte[] orders = file.ReadBytes(header.ordNum);
        ReadOrderFromArray(orders, header.ordNum, 0xFF, 0xFE);

        var insPos = new uint[header.insNum];
        for (int i = 0; i < insPos.Length; i++) insPos[i] = file.ReadUInt32LE();
        var smpPos = new uint[header.smpNum];
        for (int i = 0; i < smpPos.Length; i++) smpPos[i] = file.ReadUInt32LE();
        var patPos = new uint[header.patNum];
        for (int i = 0; i < patPos.Length; i++) patPos[i] = file.ReadUInt32LE();

        // Pre-scan patterns to find the used channel count.
        ushort numChannels = 1;
        for (int pat = 0; pat < patPos.Length; pat++)
        {
            if (patPos[pat] == 0 || !file.Seek((int)patPos[pat]) || !file.CanRead(8))
                continue;
            int len = file.ReadUInt16LE();
            int rows = file.ReadUInt16LE();
            file.Skip(4);
            if (rows < 1 || rows > SndDefs.MAX_PATTERN_ROWS)
                continue;
            byte[] data = file.ReadBytes(len);
            int off = 0;
            var mask = new byte[numChannels];
            int row = 0;
            while (row < rows && off < data.Length)
            {
                byte b = data[off++];
                if (b == 0) { row++; continue; }
                int ch = b & 0x7F;
                if (ch != 0) ch--;
                if (ch >= mask.Length)
                    Array.Resize(ref mask, ch + 1);
                if ((b & 0x80) != 0 && off < data.Length)
                    mask[ch] = data[off++];
                if ((mask[ch] & 0x0F) != 0)
                {
                    if (ch >= numChannels && ch < SndDefs.MAX_BASECHANNELS)
                        numChannels = (ushort)(ch + 1);
                    int skip = ItMaskToSkips[mask[ch] & 0x0F];
                    off += skip;
                }
            }
        }
        ResizeChannels(numChannels);

        // Channel panning / volumes.
        for (ushort i = 0; i < Math.Min(numChannels, (ushort)64); i++)
        {
            if (header.chnPan[i] == 0xFF)
                continue;
            ChnSettings[i].nVolume = Math.Min(header.chnVol[i], (byte)64);
            if ((header.chnPan[i] & 0x80) != 0)
                ChnSettings[i].dwFlags |= ChannelFlags.CHN_MUTE;
            byte n = (byte)(header.chnPan[i] & 0x7F);
            if (n <= 64)
                ChnSettings[i].nPan = (ushort)(n * 4);
            if (n == 100)
                ChnSettings[i].dwFlags |= ChannelFlags.CHN_SURROUND;
        }

        // Instruments.
        m_nInstruments = (header.flags & 0x04) != 0
            ? (ushort)Math.Min((int)header.insNum, SndDefs.MAX_INSTRUMENTS - 1)
            : (ushort)0;
        EnsureInstrumentSlots(m_nInstruments);
        for (int i = 0; i < m_nInstruments; i++)
        {
            if (insPos[i] == 0 || !file.Seek((int)insPos[i]) || !file.CanRead(554))
                continue;
            byte[] data = file.ReadBytes(554);
            if (data[0] != (byte)'I' || data[1] != (byte)'M' || data[2] != (byte)'P' || data[3] != (byte)'I')
                continue;
            ConvertItInstrument(Instruments[i + 1], data);
        }

        // Samples.
        EnsureSampleSlots(header.smpNum);
        m_nMaxSample = header.smpNum;
        var sampleHeaders = new ItSampleHeader[header.smpNum];
        for (int i = 0; i < header.smpNum; i++)
        {
            if (smpPos[i] == 0 || !file.Seek((int)smpPos[i]) || !file.CanRead(80))
                continue;
            sampleHeaders[i] = ReadItSampleHeader(file);
            ModSample sample = Samples[i + 1];
            ConvertItSampleHeader(ref sample, sampleHeaders[i]);
            SampleNames[i + 1] = sampleHeaders[i].name;
        }
        for (int i = 0; i < header.smpNum; i++)
        {
            if (sampleHeaders[i].samplePointer == 0)
                continue;
            if (!file.Seek((int)sampleHeaders[i].samplePointer))
                continue;
            ReadItSampleData(Samples[i + 1], sampleHeaders[i], header.cwtv, file);
        }

        // Patterns.
        for (int pat = 0; pat < patPos.Length; pat++)
        {
            if (patPos[pat] == 0 || !file.Seek((int)patPos[pat]) || !file.CanRead(8))
            {
                InsertPattern((ushort)pat, 64);
                continue;
            }
            int len = file.ReadUInt16LE();
            int rows = file.ReadUInt16LE();
            file.Skip(4);
            if (rows < 1 || rows > SndDefs.MAX_PATTERN_ROWS)
                continue;
            Pattern pattern = InsertPattern((ushort)pat, (uint)rows);
            byte[] data = file.ReadBytes(len);
            DecodeItPattern(pattern, data, rows);
        }

        m_nMaxPattern = header.patNum;
        return true;
    }

    private static readonly int[] ItMaskToSkips = { 0, 1, 1, 2, 1, 2, 2, 3, 2, 3, 3, 4, 3, 4, 4, 5 };

    private void DecodeItPattern(Pattern pattern, byte[] data, int rows)
    {
        int channels = GetNumChannels();
        var mask = new byte[channels];
        var last = new ModCommand[channels];
        int off = 0;
        int row = 0;
        while (row < rows && off < data.Length)
        {
            byte b = data[off++];
            if (b == 0)
            {
                row++;
                continue;
            }
            int ch = b & 0x7F;
            if (ch != 0) ch--;
            if (ch >= mask.Length)
            {
                Array.Resize(ref mask, ch + 1);
                Array.Resize(ref last, ch + 1);
            }
            if ((b & 0x80) != 0 && off < data.Length)
                mask[ch] = data[off++];

            if (ch >= channels)
            {
                // Channel not used by the song; consume the cell but discard it.
                int skip = 0;
                skip += (mask[ch] & 0x10) != 0 ? 0 : 0;
                if ((mask[ch] & 1) != 0) skip++;
                if ((mask[ch] & 2) != 0) skip++;
                if ((mask[ch] & 4) != 0) skip++;
                if ((mask[ch] & 8) != 0) skip += 2;
                off += skip;
                continue;
            }

            ref ModCommand m = ref pattern.GetCommand((uint)row, (ushort)ch);

            if ((mask[ch] & 0x10) != 0) m.note = last[ch].note;
            if ((mask[ch] & 0x20) != 0) m.instr = last[ch].instr;
            if ((mask[ch] & 0x40) != 0) { m.volcmd = last[ch].volcmd; m.vol = last[ch].vol; }
            if ((mask[ch] & 0x80) != 0) { m.command = last[ch].command; m.param = last[ch].param; }

            if ((mask[ch] & 1) != 0 && off < data.Length)
            {
                byte note = data[off++];
                if (note < 0x80) note = (byte)(note + ModCommand.NOTE_MIN);
                else if (note == 0xFF) note = ModCommand.NOTE_KEYOFF;
                else if (note == 0xFE) note = ModCommand.NOTE_NOTECUT;
                else if (note == 0xFD) note = ModCommand.NOTE_NONE;
                else note = ModCommand.NOTE_FADE;
                m.note = note;
                last[ch].note = note;
            }
            if ((mask[ch] & 2) != 0 && off < data.Length)
            {
                m.instr = data[off++];
                last[ch].instr = m.instr;
            }
            if ((mask[ch] & 4) != 0 && off < data.Length)
            {
                byte vol = data[off++];
                if (vol <= 64) { m.volcmd = VolumeCommand.VOLCMD_VOLUME; m.vol = vol; }
                else if (vol >= 128 && vol <= 192) { m.volcmd = VolumeCommand.VOLCMD_PANNING; m.vol = (byte)(vol - 128); }
                else if (vol < 75) { m.volcmd = VolumeCommand.VOLCMD_FINEVOLUP; m.vol = (byte)(vol - 65); }
                else if (vol < 85) { m.volcmd = VolumeCommand.VOLCMD_FINEVOLDOWN; m.vol = (byte)(vol - 75); }
                else if (vol < 95) { m.volcmd = VolumeCommand.VOLCMD_VOLSLIDEUP; m.vol = (byte)(vol - 85); }
                else if (vol < 105) { m.volcmd = VolumeCommand.VOLCMD_VOLSLIDEDOWN; m.vol = (byte)(vol - 95); }
                else if (vol < 115) { m.volcmd = VolumeCommand.VOLCMD_PORTADOWN; m.vol = (byte)(vol - 105); }
                else if (vol < 125) { m.volcmd = VolumeCommand.VOLCMD_PORTAUP; m.vol = (byte)(vol - 115); }
                else if (vol >= 193 && vol <= 202) { m.volcmd = VolumeCommand.VOLCMD_TONEPORTAMENTO; m.vol = (byte)(vol - 193); }
                else if (vol >= 203 && vol <= 212) { m.volcmd = VolumeCommand.VOLCMD_VIBRATODEPTH; m.vol = (byte)(vol - 203); }
                else if (vol >= 223 && vol <= 232) { m.volcmd = VolumeCommand.VOLCMD_OFFSET; m.vol = (byte)(vol - 223); }
                last[ch].volcmd = m.volcmd;
                last[ch].vol = m.vol;
            }
            if ((mask[ch] & 8) != 0 && off + 1 < data.Length)
            {
                byte command = data[off++];
                byte param = data[off++];
                S3MConvert(ref m, command, param, true);
                if (m.command == EffectCommand.CMD_S3MCMDEX && (m.param & 0xF0) == 0xA0 && headerCwtv < 0x0200)
                    m.command = EffectCommand.CMD_DUMMY;
                last[ch].command = m.command;
                last[ch].param = m.param;
            }
        }
    }

    // Set by ReadIT for the pattern decoder's IT 1.x high-offset quirk.
    private ushort headerCwtv;
}
