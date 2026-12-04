// Port of soundlib/Load_s3m.cpp and S3MTools.cpp for Scream Tracker 3 modules
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    private const byte S3M_END_OF_ROW = 0x00;
    private const byte S3M_CHANNEL_MASK = 0x1F;
    private const byte S3M_NOTE_PRESENT = 0x20;
    private const byte S3M_VOLUME_PRESENT = 0x40;
    private const byte S3M_EFFECT_PRESENT = 0x80;
    private const byte S3M_NOTE_OFF = 0xFE;
    private const byte S3M_NOTE_NONE = 0xFF;

    private struct S3MFileHeader
    {
        public string name;
        public byte fileType;
        public ushort ordNum;
        public ushort smpNum;
        public ushort patNum;
        public ushort flags;
        public ushort cwtv;
        public ushort formatVersion;
        public byte globalVol;
        public byte speed;
        public byte tempo;
        public byte masterVolume;
        public byte ultraClicks;
        public byte usePanningTable;
        public ushort reserved2;
        public uint reserved3;
        public byte[] channels;
    }

    private struct S3MSampleHeader
    {
        public byte sampleType;
        public string filename;
        public byte[] dataPointer;
        public uint length;
        public uint loopStart;
        public uint loopEnd;
        public byte defaultVolume;
        public byte pack;
        public byte flags;
        public uint c5speed;
        public ushort gusAddress;
        public string name;
    }

    private static S3MFileHeader ReadS3MFileHeaderExplicit(FileReader file)
    {
        var header = new S3MFileHeader();
        header.name = file.ReadString(28, 28, StringReadMode.NullTerminated);
        file.Skip(1); // dosEof
        header.fileType = file.ReadUInt8();
        file.Skip(2); // reserved1
        header.ordNum = file.ReadUInt16LE();
        header.smpNum = file.ReadUInt16LE();
        header.patNum = file.ReadUInt16LE();
        header.flags = file.ReadUInt16LE();
        header.cwtv = file.ReadUInt16LE();
        header.formatVersion = file.ReadUInt16LE();
        file.Skip(4); // magic
        header.globalVol = file.ReadUInt8();
        header.speed = file.ReadUInt8();
        header.tempo = file.ReadUInt8();
        header.masterVolume = file.ReadUInt8();
        header.ultraClicks = file.ReadUInt8();
        header.usePanningTable = file.ReadUInt8();
        header.reserved2 = file.ReadUInt16LE();
        header.reserved3 = file.ReadUInt32LE();
        file.Skip(2); // reserved4
        file.Skip(2); // special
        header.channels = file.ReadBytes(32);
        return header;
    }

    private static S3MSampleHeader ReadS3MSampleHeader(FileReader file)
    {
        var header = new S3MSampleHeader();
        header.sampleType = file.ReadUInt8();
        header.filename = file.ReadString(12, 12, StringReadMode.MaybeNullTerminated);
        header.dataPointer = file.ReadBytes(3);
        header.length = file.ReadUInt32LE();
        header.loopStart = file.ReadUInt32LE();
        header.loopEnd = file.ReadUInt32LE();
        header.defaultVolume = file.ReadUInt8();
        file.Skip(1); // reserved1
        header.pack = file.ReadUInt8();
        header.flags = file.ReadUInt8();
        header.c5speed = file.ReadUInt32LE();
        file.Skip(4); // reserved2
        header.gusAddress = file.ReadUInt16LE();
        file.Skip(2); // sb512
        file.Skip(4); // lastUsedPos
        header.name = file.ReadString(28, 28, StringReadMode.MaybeNullTerminated);
        file.Skip(4); // magic
        return header;
    }

    public static void S3MConvert(ref ModCommand m, byte command, byte param, bool fromIT)
    {
        m.param = param;
        switch (command | 0x40)
        {
            case (byte)'@':
                m.command = m.param != 0 ? EffectCommand.CMD_DUMMY : EffectCommand.CMD_NONE;
                break;
            case (byte)'A': m.command = EffectCommand.CMD_SPEED; break;
            case (byte)'B': m.command = EffectCommand.CMD_POSITIONJUMP; break;
            case (byte)'C':
                m.command = EffectCommand.CMD_PATTERNBREAK;
                if (!fromIT)
                    m.param = (byte)(((m.param >> 4) * 10) + (m.param & 0x0F));
                break;
            case (byte)'D': m.command = EffectCommand.CMD_VOLUMESLIDE; break;
            case (byte)'E': m.command = EffectCommand.CMD_PORTAMENTODOWN; break;
            case (byte)'F': m.command = EffectCommand.CMD_PORTAMENTOUP; break;
            case (byte)'G': m.command = EffectCommand.CMD_TONEPORTAMENTO; break;
            case (byte)'H': m.command = EffectCommand.CMD_VIBRATO; break;
            case (byte)'I': m.command = EffectCommand.CMD_TREMOR; break;
            case (byte)'J': m.command = EffectCommand.CMD_ARPEGGIO; break;
            case (byte)'K': m.command = EffectCommand.CMD_VIBRATOVOL; break;
            case (byte)'L': m.command = EffectCommand.CMD_TONEPORTAVOL; break;
            case (byte)'M': m.command = EffectCommand.CMD_CHANNELVOLUME; break;
            case (byte)'N': m.command = EffectCommand.CMD_CHANNELVOLSLIDE; break;
            case (byte)'O': m.command = EffectCommand.CMD_OFFSET; break;
            case (byte)'P': m.command = EffectCommand.CMD_PANNINGSLIDE; break;
            case (byte)'Q': m.command = EffectCommand.CMD_RETRIG; break;
            case (byte)'R': m.command = EffectCommand.CMD_TREMOLO; break;
            case (byte)'S': m.command = EffectCommand.CMD_S3MCMDEX; break;
            case (byte)'T': m.command = EffectCommand.CMD_TEMPO; break;
            case (byte)'U': m.command = EffectCommand.CMD_FINEVIBRATO; break;
            case (byte)'V': m.command = EffectCommand.CMD_GLOBALVOLUME; break;
            case (byte)'W': m.command = EffectCommand.CMD_GLOBALVOLSLIDE; break;
            case (byte)'X': m.command = EffectCommand.CMD_PANNING8; break;
            case (byte)'Y': m.command = EffectCommand.CMD_PANBRELLO; break;
            case (byte)'Z': m.command = EffectCommand.CMD_MIDI; break;
            case (byte)'\\': m.command = fromIT ? EffectCommand.CMD_SMOOTHMIDI : EffectCommand.CMD_MIDI; break;
            case (byte)']': m.command = fromIT ? EffectCommand.CMD_DELAYCUT : EffectCommand.CMD_NONE; break;
            case (byte)'[': m.command = fromIT ? EffectCommand.CMD_XPARAM : EffectCommand.CMD_NONE; break;
            case (byte)'^': m.command = fromIT ? EffectCommand.CMD_FINETUNE : EffectCommand.CMD_NONE; break;
            case (byte)'_': m.command = fromIT ? EffectCommand.CMD_FINETUNE_SMOOTH : EffectCommand.CMD_NONE; break;
            default: m.command = EffectCommand.CMD_NONE; break;
        }
    }

    private static void ConvertS3MSampleHeader(ref ModSample sample, in S3MSampleHeader header, bool isST3)
    {
        sample.Initialize(ModType.S3M);
        sample.filename = header.filename;

        if (header.sampleType == 1 || header.sampleType == 0)
        {
            if (header.sampleType == 1)
            {
                sample.nLength = header.length;
                sample.nLoopStart = Math.Min(header.loopStart, unchecked(sample.nLength - 1));
                sample.nLoopEnd = Math.Min(header.loopEnd, sample.nLength);
                if ((header.flags & 0x01) != 0)
                    sample.uFlags |= SampleFlags.CHN_LOOP;
            }

            if (sample.nLoopEnd < 2 || sample.nLoopStart >= sample.nLoopEnd
                || sample.nLoopEnd - sample.nLoopStart < 1)
            {
                sample.nLoopStart = sample.nLoopEnd = 0;
                sample.uFlags = 0;
            }
        }

        sample.nVolume = (ushort)(Math.Min(header.defaultVolume, (byte)64) * 4);
        sample.nC5Speed = header.c5speed;
        if (isST3)
        {
            if (header.sampleType == 2)
                sample.nC5Speed &= 0xFFFF;
            else
                Util.LimitMax(ref sample.nC5Speed, ushort.MaxValue);
        }
        if (sample.nC5Speed == 0)
            sample.nC5Speed = 8363;
        else if (sample.nC5Speed < 1024)
            sample.nC5Speed = 1024;
    }

    private static uint GetS3MSampleOffset(in S3MSampleHeader header) =>
        ((uint)header.dataPointer[1] << 4)
        | ((uint)header.dataPointer[2] << 12)
        | ((uint)header.dataPointer[0] << 20);

    private static void ReadS3MSampleData(ModSample sample, in S3MSampleHeader header, bool signedSamples, FileReader file)
    {
        if (header.length == 0 || sample.nLength == 0)
            return;

        bool is16Bit = (header.flags & 0x04) != 0;
        bool isStereo = (header.flags & 0x02) != 0;
        sample.uFlags |= is16Bit ? SampleFlags.CHN_16BIT : 0;
        sample.uFlags |= isStereo ? SampleFlags.CHN_STEREO : 0;

        if (!sample.AllocateSample())
            return;

        int channels = isStereo ? 2 : 1;
        int length = (int)sample.nLength;
        int total = length * channels;
        byte[] data = file.ReadBytes(is16Bit ? total * 2 : total);

        if (is16Bit)
        {
            short[] dst = sample.Data16!;
            for (int ch = 0; ch < channels; ch++)
            {
                for (int i = 0; i < length; i++)
                {
                    int src = (ch * length + i) * 2;
                    if (src + 1 >= data.Length)
                        break;
                    ushort raw = (ushort)(data[src] | (data[src + 1] << 8));
                    dst[i * channels + ch] = signedSamples
                        ? unchecked((short)raw)
                        : unchecked((short)(raw - 0x8000));
                }
            }
        }
        else
        {
            sbyte[] dst = sample.Data8!;
            for (int ch = 0; ch < channels; ch++)
            {
                for (int i = 0; i < length; i++)
                {
                    int src = ch * length + i;
                    if (src >= data.Length)
                        break;
                    dst[i * channels + ch] = signedSamples
                        ? unchecked((sbyte)data[src])
                        : unchecked((sbyte)(data[src] - 0x80));
                }
            }
        }
    }

    public bool ReadS3M(FileReader file)
    {
        file.Seek(0);
        if (!file.CanRead(96))
            return false;

        S3MFileHeader fileHeader = ReadS3MFileHeaderExplicit(file);
        if (fileHeader.fileType != 0x10
            || (fileHeader.formatVersion != 0x01 && fileHeader.formatVersion != 0x02))
        {
            return false;
        }

        int headerAdditional = fileHeader.ordNum + (fileHeader.smpNum + fileHeader.patNum) * 2;
        if (!file.CanRead(headerAdditional))
            return false;

        ushort numChannels = 4;
        for (int i = 0; i < 32; i++)
        {
            if (fileHeader.channels[i] != 0xFF)
                numChannels = (ushort)(i + 1);
        }

        InitializeGlobals(ModType.S3M, numChannels);
        m_nMinPeriod = 64;
        m_nMaxPeriod = 32767;

        // Order list
        byte[] orders = file.ReadBytes(fileHeader.ordNum);
        ReadOrderFromArray(orders, fileHeader.ordNum, 0xFF, 0xFE);

        // Sample and pattern parapointers
        var sampleOffsets = new ushort[fileHeader.smpNum];
        for (int i = 0; i < sampleOffsets.Length; i++)
            sampleOffsets[i] = file.ReadUInt16LE();
        var patternOffsets = new ushort[fileHeader.patNum];
        for (int i = 0; i < patternOffsets.Length; i++)
            patternOffsets[i] = file.ReadUInt16LE();

        bool usePanningTable = fileHeader.usePanningTable == 0xFC;

        bool isST3 = false;
        bool nonCompatTracker = false;
        bool isSchism = false;

        switch (fileHeader.cwtv & 0xF000)
        {
            case 0x1000: // Scream Tracker
                if (fileHeader.cwtv == 0x1320 && fileHeader.reserved2 == 0
                    && fileHeader.ultraClicks == 0 && fileHeader.flags == 0 && !usePanningTable)
                {
                    // PlayerPRO / Velvet Studio / early IT; leave isST3 false.
                }
                else
                {
                    isST3 = true;
                }
                break;
            case 0x2000: // Imago Orpheus / PlayerPRO
                nonCompatTracker = true;
                break;
            case 0x3000: // Impulse Tracker
                nonCompatTracker = true;
                m_playBehaviourSet(PlayBehaviour.kPeriodsAreHertz);
                m_playBehaviourSet(PlayBehaviour.kITRetrigger);
                m_playBehaviourSet(PlayBehaviour.kITShortSampleRetrig);
                m_playBehaviourSet(PlayBehaviour.kST3SampleSwap);
                m_playBehaviourSet(PlayBehaviour.kITPortaNoNote);
                m_playBehaviourSet(PlayBehaviour.kITPortamentoSwapResetsPos);
                m_nMinPeriod = 1;
                break;
            case 0x4000: // Schism Tracker / BeRoTracker old
                nonCompatTracker = true;
                isSchism = true;
                m_nMinPeriod = 1;
                break;
            case 0x5000: // OpenMPT / others
                break;
            case 0x6000: // BeRoTracker
                m_playBehaviourSet(PlayBehaviour.kST3LimitPeriod);
                break;
        }

        if (nonCompatTracker)
        {
            m_playBehaviourReset(PlayBehaviour.kST3NoMutedChannels);
            m_playBehaviourReset(PlayBehaviour.kST3EffectMemory);
            m_playBehaviourReset(PlayBehaviour.kST3PortaSampleChange);
            m_playBehaviourReset(PlayBehaviour.kST3VibratoMemory);
            m_playBehaviourReset(PlayBehaviour.KST3PortaAfterArpeggio);
            m_playBehaviourReset(PlayBehaviour.kST3OffsetWithoutInstrument);
            m_playBehaviourReset(PlayBehaviour.kApplyUpperPeriodLimit);
        }
        if (fileHeader.cwtv <= 0x1301)
            m_playBehaviourReset(PlayBehaviour.kST3TonePortaWithAdlibNote);

        m_songName = fileHeader.name;

        if ((fileHeader.flags & 0x10) != 0)
            m_SongFlags |= SongFlags.SONG_AMIGALIMITS;
        if ((fileHeader.flags & 0x01) != 0)
            m_SongFlags |= SongFlags.SONG_S3MOLDVIBRATO;
        if (fileHeader.cwtv == 0x1300 || (fileHeader.flags & 0x40) != 0)
            m_SongFlags |= SongFlags.SONG_FASTVOLSLIDES;

        if (fileHeader.speed == 0 || (fileHeader.speed == 255 && isST3))
            Order.Current.SetDefaultSpeed(6);
        else
            Order.Current.SetDefaultSpeed(fileHeader.speed);

        if (fileHeader.tempo < 33)
            Order.Current.SetDefaultTempoInt(isST3 ? 125u : 32u);
        else
            Order.Current.SetDefaultTempoInt(fileHeader.tempo);

        m_nDefaultGlobalVolume = Math.Min(fileHeader.globalVol, (byte)64) * 4u;
        if (m_nDefaultGlobalVolume == 0 && fileHeader.cwtv < 0x1320)
            m_nDefaultGlobalVolume = SndDefs.MAX_GLOBAL_VOLUME;

        if (fileHeader.formatVersion == 0x01 && fileHeader.masterVolume < 8)
            m_nSamplePreAmp = (uint)Math.Min((fileHeader.masterVolume + 1) * 0x10, 0x7F);
        else if (fileHeader.masterVolume == 2 || fileHeader.masterVolume == (2 | 0x10))
            m_nSamplePreAmp = 0x20;
        else if ((fileHeader.masterVolume & 0x7F) == 0)
            m_nSamplePreAmp = 48;
        else
            m_nSamplePreAmp = Math.Max((uint)(fileHeader.masterVolume & 0x7F), 0x10);

        bool isStereo = (fileHeader.masterVolume & 0x80) != 0
                        || (fileHeader.cwtv & 0xF000) == 0x5000;
        if (!isStereo)
            m_nSamplePreAmp = Util.MulDivRUnsigned(m_nSamplePreAmp, 8, 11);

        // Channel setup
        var isAdlibChannel = new bool[32];
        for (ushort i = 0; i < GetNumChannels(); i++)
        {
            byte channelByte = fileHeader.channels[i];
            byte ctype = (byte)(channelByte & ~0x80);
            if (channelByte != 0xFF && isStereo)
                ChnSettings[i].nPan = (ushort)((ctype & 8) != 0 ? 0xCC : 0x33);
            if ((channelByte & 0x80) != 0)
                ChnSettings[i].dwFlags = ChannelFlags.CHN_MUTE;
            if (ctype >= 16 && ctype <= 29)
            {
                ChnSettings[i].nPan = 128;
                isAdlibChannel[i] = true;
            }
        }

        if (usePanningTable)
        {
            byte[] pan = file.ReadBytes(32);
            for (ushort i = 0; i < GetNumChannels() && i < pan.Length; i++)
            {
                if ((pan[i] & 0x20) != 0 && (!isST3 || !isAdlibChannel[i]))
                    ChnSettings[i].nPan = (ushort)(((pan[i] & 0x0F) * 256 + 8) / 15);
            }
        }

        // Sample headers
        EnsureSampleSlots(fileHeader.smpNum);
        m_nMaxSample = fileHeader.smpNum;
        bool anySamples = false;
        ushort gusAddresses = 0;
        for (int smp = 0; smp < fileHeader.smpNum; smp++)
        {
            if (!file.Seek(sampleOffsets[smp] * 16) || !file.CanRead(80))
                continue;

            S3MSampleHeader sampleHeader = ReadS3MSampleHeader(file);
            ModSample sample = Samples[smp + 1];
            ConvertS3MSampleHeader(ref sample, sampleHeader, isST3);
            SampleNames[smp + 1] = sampleHeader.name;

            if (sampleHeader.sampleType < 2)
            {
                if (sampleHeader.length != 0)
                {
                    if (file.Seek((int)GetS3MSampleOffset(sampleHeader)))
                        ReadS3MSampleData(sample, sampleHeader, fileHeader.formatVersion == 0x01, file);
                    anySamples = true;
                }
                gusAddresses |= sampleHeader.gusAddress;
            }
        }

        bool useGUS = gusAddresses > 1;
        if (isST3 && anySamples && gusAddresses == 0 && fileHeader.cwtv != 0x1300)
        {
            // Claims to be ST3 but has no GUS addresses: not really ST3.
            isST3 = false;
        }
        else if (isST3)
        {
            m_playBehaviourSet(PlayBehaviour.kST3PortaSampleChange, useGUS);
            m_playBehaviourSet(PlayBehaviour.kST3SampleSwap, !useGUS);
            m_playBehaviourSet(PlayBehaviour.kITShortSampleRetrig, !useGUS);
            if (useGUS)
                m_nSamplePreAmp = 48;
        }
        if (isST3)
            m_playBehaviourSet(PlayBehaviour.kS3MIgnoreCombinedFineSlides);

        // Patterns
        int readPatterns = Math.Min((int)fileHeader.patNum, 255);
        bool pixPlayPanning = fileHeader.cwtv < 0x1320;
        int zxxCountRight = 0, zxxCountLeft = 0;

        for (int pat = 0; pat < readPatterns; pat++)
        {
            Pattern pattern = InsertPattern((ushort)pat, 64);
            if (patternOffsets[pat] == 0 || !file.Seek(patternOffsets[pat] * 16))
                continue;

            file.Skip(2); // pattern length indication

            uint row = 0;
            while (row < 64)
            {
                byte info = file.ReadUInt8();
                if (info == S3M_END_OF_ROW)
                {
                    row++;
                    continue;
                }

                ushort channel = (ushort)(info & S3M_CHANNEL_MASK);
                ModCommand dummy = new ModCommand();
                ref ModCommand m = ref (channel < GetNumChannels()
                    ? ref pattern.GetCommand(row, channel)
                    : ref dummy);

                if ((info & S3M_NOTE_PRESENT) != 0)
                {
                    byte note = file.ReadUInt8();
                    byte instr = file.ReadUInt8();
                    if (note < 0xF0)
                    {
                        int n = (note & 0x0F) + 12 * (note >> 4) + 12 + ModCommand.NOTE_MIN;
                        m.note = (byte)Util.Clip(n, ModCommand.NOTE_MIN, ModCommand.NOTE_MAX);
                    }
                    else if (note == S3M_NOTE_OFF)
                    {
                        m.note = ModCommand.NOTE_NOTECUT;
                    }
                    else if (note == S3M_NOTE_NONE)
                    {
                        m.note = ModCommand.NOTE_NONE;
                    }
                    m.instr = instr;
                }

                if ((info & S3M_VOLUME_PRESENT) != 0)
                {
                    byte volume = file.ReadUInt8();
                    if (volume >= 128 && volume <= 192)
                    {
                        m.volcmd = VolumeCommand.VOLCMD_PANNING;
                        m.vol = (byte)(volume - 128);
                    }
                    else
                    {
                        m.volcmd = VolumeCommand.VOLCMD_VOLUME;
                        m.vol = Math.Min(volume, (byte)64);
                    }
                }

                if ((info & S3M_EFFECT_PRESENT) != 0)
                {
                    byte command = file.ReadUInt8();
                    byte param = file.ReadUInt8();
                    S3MConvert(ref m, command, param, false);

                    if (m.command == EffectCommand.CMD_S3MCMDEX
                        && (m.param & 0xF0) == 0xA0 && fileHeader.cwtv < 0x1320)
                    {
                        byte ctype = (byte)(fileHeader.channels[channel] & 0x7F);
                        if (useGUS || ctype >= 0x10)
                            m.command = EffectCommand.CMD_DUMMY;
                        else if (m.param == 0xA0 || m.param == 0xA2)
                            m.param = (byte)((ctype & 8) != 0 ? 0x8C : 0x83);
                        else if (m.param == 0xA1 || m.param == 0xA3)
                            m.param = (byte)((ctype & 8) != 0 ? 0x83 : 0x8C);
                        else if (m.param <= 0xA7)
                            m.param = 0x88;
                        else
                            m.command = EffectCommand.CMD_DUMMY;
                    }
                    else if (m.command == EffectCommand.CMD_MIDI)
                    {
                        if (m.param > 0x0F)
                        {
                            pixPlayPanning = false;
                        }
                        else
                        {
                            if (m.param < 0x08)
                                zxxCountLeft++;
                            else if (m.param > 0x08)
                                zxxCountRight++;
                        }
                    }
                    else if (m.command == EffectCommand.CMD_OFFSET && m.param == 0
                             && isST3 && fileHeader.cwtv <= 0x1301)
                    {
                        m.command = EffectCommand.CMD_DUMMY;
                    }
                }
            }
        }

        if (pixPlayPanning && zxxCountLeft + zxxCountRight >= GetNumChannels()
            && (-zxxCountLeft + zxxCountRight) < GetNumChannels())
        {
            foreach (Pattern pattern in Patterns)
            {
                if (!pattern.IsValid())
                    continue;
                for (int i = 0; i < pattern.Commands.Length; i++)
                {
                    ref ModCommand cell = ref pattern.Commands[i];
                    if (cell.command == EffectCommand.CMD_MIDI)
                    {
                        cell.command = EffectCommand.CMD_S3MCMDEX;
                        cell.param |= 0x80;
                    }
                }
            }
        }

        m_nMaxPattern = (ushort)Math.Min((int)fileHeader.patNum, 255);
        _ = isSchism;
        return true;
    }
}
