// Port of soundlib/Load_xm.cpp and XMTools.cpp for FastTracker II modules
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    private struct XmFileHeader
    {
        public string signature;
        public string songName;
        public string trackerName;
        public ushort version;
        public uint size;
        public ushort orders;
        public ushort restartPos;
        public ushort channels;
        public ushort patterns;
        public ushort instruments;
        public ushort flags;
        public ushort speed;
        public ushort tempo;
    }

    private struct XmSampleHeader
    {
        public uint length;      // in bytes
        public uint loopStart;   // in bytes
        public uint loopLength;  // in bytes
        public byte vol;
        public sbyte finetune;
        public byte flags;
        public byte pan;
        public sbyte relnote;
        public byte reserved;
        public string name;
    }

    private static XmFileHeader ReadXmHeader(FileReader file)
    {
        var header = new XmFileHeader();
        header.signature = file.ReadString(17, 17, StringReadMode.MaybeNullTerminated);
        header.songName = file.ReadString(20, 20, StringReadMode.SpacePadded);
        file.Skip(1); // 0x1A
        header.trackerName = file.ReadString(20, 20, StringReadMode.SpacePadded);
        header.version = file.ReadUInt16LE();
        header.size = file.ReadUInt32LE();
        header.orders = file.ReadUInt16LE();
        header.restartPos = file.ReadUInt16LE();
        header.channels = file.ReadUInt16LE();
        header.patterns = file.ReadUInt16LE();
        header.instruments = file.ReadUInt16LE();
        header.flags = file.ReadUInt16LE();
        header.speed = file.ReadUInt16LE();
        header.tempo = file.ReadUInt16LE();
        return header;
    }

    private static XmSampleHeader ReadXmSampleHeader(FileReader file)
    {
        var s = new XmSampleHeader();
        s.length = file.ReadUInt32LE();
        s.loopStart = file.ReadUInt32LE();
        s.loopLength = file.ReadUInt32LE();
        s.vol = file.ReadUInt8();
        s.finetune = file.ReadInt8();
        s.flags = file.ReadUInt8();
        s.pan = file.ReadUInt8();
        s.relnote = file.ReadInt8();
        s.reserved = file.ReadUInt8();
        s.name = file.ReadString(22, 22, StringReadMode.SpacePadded);
        return s;
    }

    private static void ConvertXmSampleHeader(ref ModSample sample, in XmSampleHeader h)
    {
        sample.Initialize(ModType.XM);
        sample.nVolume = (ushort)Math.Min((int)h.vol * 4, 256);
        sample.nPan = h.pan;
        sample.uFlags = SampleFlags.CHN_PANNING;
        sample.nFineTune = h.finetune;
        sample.RelativeTone = h.relnote;

        sample.nLength = h.length;
        sample.nLoopStart = h.loopStart;
        sample.nLoopEnd = h.loopStart + h.loopLength;

        bool is16 = (h.flags & 0x10) != 0;
        bool isStereo = (h.flags & 0x20) != 0;
        if (is16)
        {
            sample.nLength /= 2;
            sample.nLoopStart /= 2;
            sample.nLoopEnd /= 2;
        }
        if (isStereo)
        {
            sample.nLength /= 2;
            sample.nLoopStart /= 2;
            sample.nLoopEnd /= 2;
        }

        if ((h.flags & 0x03) != 0 && sample.nLoopEnd > sample.nLoopStart)
        {
            sample.uFlags |= SampleFlags.CHN_LOOP;
            if ((h.flags & 0x02) != 0)
                sample.uFlags |= SampleFlags.CHN_PINGPONGLOOP;
        }

        sample.filename = string.Empty;
    }

    private static void ReadXmSampleData(ModSample sample, in XmSampleHeader h, FileReader file)
    {
        if (sample.nLength == 0 || h.length == 0)
            return;

        bool is16 = (h.flags & 0x10) != 0;
        bool isStereo = (h.flags & 0x20) != 0;
        if (h.reserved == 0xAD && !is16 && !isStereo)
            return; // MODPlugin ADPCM is not supported.

        sample.uFlags |= is16 ? SampleFlags.CHN_16BIT : 0;
        sample.uFlags |= isStereo ? SampleFlags.CHN_STEREO : 0;
        if (!sample.AllocateSample())
            return;

        int length = (int)Math.Min(sample.nLength, 0x10000000u);
        int channels = isStereo ? 2 : 1;
        byte[] data = file.ReadBytes((int)h.length);

        if (is16)
        {
            short[] dst = sample.Data16!;
            for (int ch = 0; ch < channels; ch++)
            {
                short acc = 0;
                int block = ch * length * 2;
                for (int i = 0; i < length; i++)
                {
                    int src = block + i * 2;
                    if (src + 1 >= data.Length)
                        break;
                    short delta = unchecked((short)(data[src] | (data[src + 1] << 8)));
                    acc = unchecked((short)(acc + delta));
                    dst[i * channels + ch] = acc;
                }
            }
        }
        else
        {
            sbyte[] dst = sample.Data8!;
            for (int ch = 0; ch < channels; ch++)
            {
                sbyte acc = 0;
                int block = ch * length;
                for (int i = 0; i < length; i++)
                {
                    int src = block + i;
                    if (src >= data.Length)
                        break;
                    acc = unchecked((sbyte)(acc + (sbyte)data[src]));
                    dst[i * channels + ch] = acc;
                }
            }
        }
    }

    private static void ConvertXmEnvelope(InstrumentEnvelope env, byte[] source, int points, byte flags,
                                          byte sustain, byte loopStart, byte loopEnd)
    {
        env.Clear();
        int count = Math.Min(points, 12);
        for (int i = 0; i < count; i++)
        {
            int tick = source[i * 4] | (source[i * 4 + 1] << 8);
            byte value = source[i * 4 + 2];
            if (i > 0 && tick < env[i - 1].tick && (tick & 0xFF00) == 0)
            {
                tick |= env[i - 1].tick & 0xFF00;
                if (tick < env[i - 1].tick)
                    tick += 0x100;
            }
            env.Add(new EnvelopeNode((ushort)tick, value));
        }

        env.dwFlags = 0;
        if ((flags & 0x01) != 0 && env.Count > 0)
            env.dwFlags |= EnvelopeFlags.ENV_ENABLED;
        if (sustain < 12)
        {
            if ((flags & 0x02) != 0)
                env.dwFlags |= EnvelopeFlags.ENV_SUSTAIN;
            env.nSustainStart = env.nSustainEnd = sustain;
        }
        if (loopEnd < 12 && loopEnd >= loopStart)
        {
            if ((flags & 0x04) != 0)
                env.dwFlags |= EnvelopeFlags.ENV_LOOP;
            env.nLoopStart = loopStart;
            env.nLoopEnd = loopEnd;
        }
    }

    public bool ReadXM(FileReader file)
    {
        file.Seek(0);
        if (!file.CanRead(80))
            return false;

        XmFileHeader header = ReadXmHeader(file);
        
        if (header.signature != "Extended Module:"
            || header.channels == 0
            || header.channels > SndDefs.MAX_BASECHANNELS)
        {
            return false;
        }

        InitializeGlobals(ModType.XM, header.channels);
        m_nMinPeriod = 1;
        m_nMaxPeriod = 31999;
        // XM mix levels are assigned directly by the loader in libopenmpt, so
        // the play config keeps Compatible (linear) panning unless a loader
        // path explicitly enables the FT2 pan law.
        // XM panning/mix levels are FT2-style only for genuine FT2 modules;
        // IT2XM and other clones use the default (linear) Compatible config.
        // Decided after patterns are parsed (see below).
        // FT2 super-soft ramping is only enabled for genuine FT2 modules. The
        // final decision is deferred until patterns are parsed, because
        // Phoenix/Hornet's IT2XM (and old UNMO3) can fingerprint via their
        // non-standard pattern packing even when the header claims FT2.
        bool ft2Candidate = header.version >= 0x0104
                            && header.trackerName.StartsWith("FastTracker", StringComparison.OrdinalIgnoreCase);

        m_songName = header.songName;
        Order.Current.RestartPos = header.restartPos;
        m_nInstruments = (ushort)Math.Min((int)header.instruments, SndDefs.MAX_INSTRUMENTS - 1);

        if (header.speed != 0)
            Order.Current.SetDefaultSpeed(header.speed);
        if (header.tempo != 0)
            Order.Current.SetDefaultTempoInt((uint)Util.Clip(header.tempo, 32, 255));

        m_SongFlags = 0;
        if ((header.flags & 0x01) != 0)
            m_SongFlags |= SongFlags.SONG_LINEARSLIDES;
        if ((header.flags & 0x1000) != 0)
            m_SongFlags |= SongFlags.SONG_EXFILTERRANGE;
        m_nSamplePreAmp = 48;

        byte[] orders = file.ReadBytes(header.orders);
        ReadOrderFromArray(orders, orders.Length);
        if (header.orders == 0)
            Order.Current.Resize(1);

        file.Seek((int)(header.size + 60));

        bool sawIt2XmPacking = false;
        if (header.version >= 0x0104)
        {
            sawIt2XmPacking = ReadXmPatterns(file, header);
        }

        EnsureInstrumentSlots(m_nInstruments);

        for (int instr = 1; instr <= m_nInstruments; instr++)
        {
            ModInstrument instrument = Instruments[instr];
            if (!file.CanRead(4))
                continue;

            uint headerSize = file.ReadUInt32LE();
            if (headerSize == 0)
                headerSize = 263;
            file.Seek(file.Position - 4);

            byte[] instrData = file.ReadBytes((int)headerSize);
            if (instrData.Length < 4)
                continue;

            ModInstrument parsed = instrument;
            parsed.name = ReadAscii(instrData, 4, 22);
            byte type = instrData.Length > 26 ? instrData[26] : (byte)0;
            ushort numSamples = instrData.Length > 28
                ? (ushort)(instrData[27] | (instrData[28] << 8))
                : (ushort)0;

            // XMInstrument starts at offset 33.
            const int insOffset = 33;
            byte[] volEnv = new byte[48];
            byte[] panEnv = new byte[48];
            byte xmVibType = 0, xmVibSweep = 0, xmVibDepth = 0, xmVibRate = 0;
            if (instrData.Length >= insOffset + 230)
            {
                for (int i = 0; i < 96; i++)
                {
                    byte map = instrData[insOffset + i];
                    parsed.Keyboard[i + 12] = (ushort)(map < numSamples ? map : 0);
                }
                Buffer.BlockCopy(instrData, insOffset + 96, volEnv, 0, 48);
                Buffer.BlockCopy(instrData, insOffset + 144, panEnv, 0, 48);

                byte volPoints = instrData[insOffset + 192];
                byte panPoints = instrData[insOffset + 193];
                byte volSustain = instrData[insOffset + 194];
                byte volLoopStart = instrData[insOffset + 195];
                byte volLoopEnd = instrData[insOffset + 196];
                byte panSustain = instrData[insOffset + 197];
                byte panLoopStart = instrData[insOffset + 198];
                byte panLoopEnd = instrData[insOffset + 199];
                byte volFlags = instrData[insOffset + 200];
                byte panFlags = instrData[insOffset + 201];
                parsed.nFadeOut = (ushort)(instrData[insOffset + 206] | (instrData[insOffset + 207] << 8));
                parsed.midiPWD = instrData.Length > insOffset + 213 ? (sbyte)instrData[insOffset + 213] : (sbyte)2;

                // Sample auto-vibrato settings (applied to every sample of
                // this instrument, native ApplyAutoVibratoToMPT).
                xmVibType = instrData[insOffset + 202];
                xmVibSweep = instrData[insOffset + 203];
                xmVibDepth = instrData[insOffset + 204];
                xmVibRate = instrData[insOffset + 205];

                ConvertXmEnvelope(parsed.VolEnv, volEnv, volPoints, volFlags, volSustain, volLoopStart, volLoopEnd);
                ConvertXmEnvelope(parsed.PanEnv, panEnv, panPoints, panFlags, panSustain, panLoopStart, panLoopEnd);
            }
            else
            {
                for (int i = 0; i < 128; i++)
                    parsed.Keyboard[i] = 0;
            }
            parsed.nMidiProgram = type;
            parsed.Sanitize(ModType.XM);
            instrument.name = parsed.name;

            if (numSamples > 0)
            {
                int firstSlot = GetNumSamples() + 1;
                int slotCount = Math.Min((int)numSamples, 32);
                EnsureSampleSlots(firstSlot + slotCount - 1);
                m_nMaxSample = (ushort)Math.Max(m_nMaxSample, firstSlot + slotCount - 1);

                for (int k = 0; k < 128; k++)
                {
                    ushort map = instrument.Keyboard[k];
                    if (map < slotCount)
                        instrument.Keyboard[k] = (ushort)(firstSlot + map);
                    else
                        instrument.Keyboard[k] = 0;
                }

                var sampleHeaders = new XmSampleHeader[slotCount];
                for (int s = 0; s < slotCount; s++)
                {
                    sampleHeaders[s] = file.CanRead(40) ? ReadXmSampleHeader(file) : default;
                    int slot = firstSlot + s;
                    ModSample sample = Samples[slot];
                    ConvertXmSampleHeader(ref sample, sampleHeaders[s]);
                    // XM instrument auto-vibrato is stored on the samples.
                    sample.nVibType = (VibratoType)xmVibType;
                    sample.nVibSweep = xmVibSweep;
                    sample.nVibDepth = xmVibDepth;
                    sample.nVibRate = xmVibRate;
                    SampleNames[slot] = sampleHeaders[s].name;
                }

                if (header.version >= 0x0104)
                {
                    for (int s = 0; s < slotCount; s++)
                    {
                        int slot = firstSlot + s;
                        ReadXmSampleData(Samples[slot], sampleHeaders[s], file);
                    }
                }
            }
        }

        m_nMaxPattern = header.patterns;
        if (ft2Candidate && !sawIt2XmPacking)
        {
            m_PlayConfig.PanningMode = PanningMode.FT2Panning;
            m_playBehaviourSet(PlayBehaviour.kFT2VolumeRamping);
        }

        // OpenMPT/MPT extended song properties may follow the sample data,
        // optionally preceded by the song message, MIDI config, names and
        // extended instrument properties.
        ReadPostSampleChunks(file);
        LoadExtendedSongProperties(file);
        return true;
    }

    private bool ReadXmPatterns(FileReader file, in XmFileHeader header)
    {
        bool it2xm = false;
        for (int pat = 0; pat < header.patterns; pat++)
        {
            int curPos = file.Position;
            if (!file.CanRead(9))
                break;

            uint patternHeaderSize = file.ReadUInt32LE();
            if (patternHeaderSize < 8)
                break;
            file.Skip(1); // packing type
            uint rows = header.version == 0x0102
                ? (uint)(file.ReadUInt8() + 1)
                : file.ReadUInt16LE();
            ushort packedSize = file.ReadUInt16LE();

            if (rows == 0)
                rows = 64;
            else if (rows > SndDefs.MAX_PATTERN_ROWS)
                rows = SndDefs.MAX_PATTERN_ROWS;

            file.Seek(curPos + (int)patternHeaderSize);
            Pattern pattern = InsertPattern((ushort)pat, rows);
            if (packedSize == 0)
                continue;

            byte[] data = file.ReadBytes(packedSize);
            int offset = 0;
            uint total = rows * GetNumChannels();
            for (uint cell = 0; cell < total; cell++)
            {
                if (offset >= data.Length)
                    break;

                ref ModCommand m = ref pattern.Commands[cell];
                byte info = data[offset++];
                byte vol = 0, command = 0;
                if ((info & 0x80) != 0)
                {
                    // Phoenix/Hornet's IT2XM and old UNMO3 use a pack byte even
                    // when every field of the cell is present (0x9F), which
                    // genuine FT2 never writes.
                    if (info == 0x9F)
                        it2xm = true;
                    if ((info & 0x01) != 0 && offset < data.Length)
                        m.note = data[offset++];
                }
                else
                {
                    m.note = info;
                    info = 0xFF;
                }

                if ((info & 0x02) != 0 && offset < data.Length)
                    m.instr = data[offset++];
                if ((info & 0x04) != 0 && offset < data.Length)
                    vol = data[offset++];
                if ((info & 0x08) != 0 && offset < data.Length)
                    command = data[offset++];
                if ((info & 0x10) != 0 && offset < data.Length)
                    m.param = data[offset++];

                if (m.note == 97)
                    m.note = ModCommand.NOTE_KEYOFF;
                else if (m.note > 0 && m.note < 97)
                    m.note = (byte)(m.note + 12);
                else
                    m.note = ModCommand.NOTE_NONE;

                if (command != 0 || m.param != 0)
                    ConvertModCommand(ref m, command, m.param);

                if (m.instr == 0xFF)
                    m.instr = 0;

                if (vol >= 0x10 && vol <= 0x50)
                {
                    m.volcmd = VolumeCommand.VOLCMD_VOLUME;
                    m.vol = (byte)(vol - 0x10);
                }
                else if (vol >= 0x60)
                {
                    VolumeCommand[] translation =
                    {
                        VolumeCommand.VOLCMD_VOLSLIDEDOWN, VolumeCommand.VOLCMD_VOLSLIDEUP,
                        VolumeCommand.VOLCMD_FINEVOLDOWN, VolumeCommand.VOLCMD_FINEVOLUP,
                        VolumeCommand.VOLCMD_VIBRATOSPEED, VolumeCommand.VOLCMD_VIBRATODEPTH,
                        VolumeCommand.VOLCMD_PANNING, VolumeCommand.VOLCMD_PANSLIDELEFT,
                        VolumeCommand.VOLCMD_PANSLIDERIGHT, VolumeCommand.VOLCMD_TONEPORTAMENTO,
                    };
                    m.volcmd = translation[(vol - 0x60) >> 4];
                    m.vol = (byte)(vol & 0x0F);
                    if (m.volcmd == VolumeCommand.VOLCMD_PANNING)
                        m.vol = (byte)(m.vol * 4);
                }
            }
        }
        return it2xm;
    }

    private static string ReadAscii(byte[] data, int offset, int length)
    {
        if (offset >= data.Length)
            return string.Empty;
        int end = Math.Min(data.Length, offset + length);
        int count = 0;
        while (offset + count < end && data[offset + count] != 0)
            count++;
        while (count > 0 && data[offset + count - 1] == (byte)' ')
            count--;
        var chars = new char[count]; for (int i = 0; i < count; i++) chars[i] = (char)data[offset + i]; return new string(chars);
    }
}














