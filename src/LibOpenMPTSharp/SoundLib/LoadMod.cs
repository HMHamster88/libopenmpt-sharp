// Port of soundlib/Load_mod.cpp for the standard MOD variants
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    internal struct MODMagicResult
    {
        public string madeWithTracker;
        public uint invalidByteThreshold;
        public ushort patternDataOffset;
        public ushort numChannels;
        public bool isNoiseTracker;
        public bool isStartrekker;
        public bool isGenericMultiChannel;
        public bool setMODVBlankTiming;
        public bool swapBytes;
    }

    internal static bool CheckMODMagic(byte[] magic, out MODMagicResult result)
    {
        result = new MODMagicResult
        {
            invalidByteThreshold = MODSampleHeader.INVALID_BYTE_THRESHOLD,
            patternDataOffset = 1084,
        };

        bool Is(string text) => MODTools.IsMagic(magic, text);

        if (Is("M.K.") || Is("M!K!") || Is("PATT") || Is("NSMS") || Is("LARD"))
        {
            result.madeWithTracker = "Generic ProTracker or compatible";
            result.numChannels = 4;
        }
        else if (Is("M&K!") || Is("FEST") || Is("N.T."))
        {
            result.madeWithTracker = Is("N.T.") ? "NoiseTracker" : "His Master's NoiseTracker";
            result.isNoiseTracker = true;
            result.setMODVBlankTiming = true;
            result.numChannels = 4;
        }
        else if (Is("OKTA") || Is("OCTA"))
        {
            result.madeWithTracker = "Oktalyzer";
            result.numChannels = 8;
        }
        else if (Is("CD81") || Is("CD61"))
        {
            result.madeWithTracker = "Octalyser (Atari)";
            result.numChannels = (ushort)(magic[2] - '0');
        }
        else if (magic[0] == (byte)'M' && magic[1] == 0 && magic[2] == 0 && magic[3] == 0)
        {
            result.madeWithTracker = "Inconexia demo (delta samples)";
            result.invalidByteThreshold = MODSampleHeader.INVALID_BYTE_FRAGILE_THRESHOLD;
            result.numChannels = 4;
        }
        else if (magic[0] == (byte)'8' && magic[1] == 0 && magic[2] == 0 && magic[3] == 0)
        {
            result.madeWithTracker = "Inconexia demo (delta samples)";
            result.invalidByteThreshold = MODSampleHeader.INVALID_BYTE_FRAGILE_THRESHOLD;
            result.numChannels = 8;
        }
        else if (magic[0] == (byte)'F' && magic[1] == (byte)'A' && magic[2] == (byte)'0'
                 && magic[3] >= (byte)'4' && magic[3] <= (byte)'8')
        {
            result.madeWithTracker = "Digital Tracker";
            result.numChannels = (ushort)(magic[3] - '0');
            result.patternDataOffset = 1088;
        }
        else if (((magic[0] == (byte)'F' && magic[1] == (byte)'L' && magic[2] == (byte)'T')
                  || (magic[0] == (byte)'E' && magic[1] == (byte)'X' && magic[2] == (byte)'O'))
                 && (magic[3] == (byte)'4' || magic[3] == (byte)'8'))
        {
            result.madeWithTracker = "Startrekker";
            result.isStartrekker = true;
            result.setMODVBlankTiming = true;
            result.numChannels = (ushort)(magic[3] - '0');
        }
        else if (magic[0] >= (byte)'1' && magic[0] <= (byte)'9'
                 && magic[1] == (byte)'C' && magic[2] == (byte)'H' && magic[3] == (byte)'N')
        {
            result.madeWithTracker = "Generic MOD-compatible Tracker";
            result.isGenericMultiChannel = true;
            result.numChannels = (ushort)(magic[0] - '0');
        }
        else if (magic[0] >= (byte)'1' && magic[0] <= (byte)'9'
                 && magic[1] >= (byte)'0' && magic[1] <= (byte)'9'
                 && ((magic[2] == (byte)'C' && magic[3] == (byte)'H')
                     || (magic[2] == (byte)'C' && magic[3] == (byte)'N')))
        {
            result.madeWithTracker = "Generic MOD-compatible Tracker";
            result.isGenericMultiChannel = true;
            result.numChannels = (ushort)((magic[0] - '0') * 10 + magic[1] - '0');
        }
        else if (magic[0] == (byte)'T' && magic[1] == (byte)'D' && magic[2] == (byte)'Z'
                 && magic[3] >= (byte)'1' && magic[3] <= (byte)'9')
        {
            result.madeWithTracker = "TakeTracker";
            result.numChannels = (ushort)(magic[3] - '0');
        }
        else if (Is(".M.K"))
        {
            result.numChannels = 4;
            result.swapBytes = true;
        }
        else if (Is("WARD"))
        {
            result.madeWithTracker = "Generic MOD-compatible Tracker";
            result.isGenericMultiChannel = true;
            result.numChannels = 8;
        }
        else
        {
            return false;
        }

        return true;
    }

    public bool ReadMOD(FileReader file)
    {
        if (!file.Seek(1080))
            return false;
        byte[] magic = file.ReadBytes(4);
        if (magic.Length != 4 || !CheckMODMagic(magic, out MODMagicResult modMagicResult)
            || modMagicResult.numChannels < 1 || modMagicResult.numChannels > SndDefs.MAX_BASECHANNELS)
        {
            return false;
        }

        InitializeGlobals(ModType.MOD, modMagicResult.numChannels);

        bool isNoiseTracker = modMagicResult.isNoiseTracker;
        bool isStartrekker = modMagicResult.isStartrekker;
        bool isGenericMultiChannel = modMagicResult.isGenericMultiChannel;
        bool isInconexia = (magic[0] == (byte)'M' || magic[0] == (byte)'8') && magic[1] == 0 && magic[2] == 0 && magic[3] == 0;
        bool hasRepLen0 = false;
        bool hasEmptySampleWithVolume = false;
        if (modMagicResult.setMODVBlankTiming)
            m_playBehaviourSet(PlayBehaviour.kMODVBlankTiming);

        bool isFLT8 = isStartrekker && GetNumChannels() == 8;
        bool isMdKd = MODTools.IsMagic(magic, "M.K.");
        bool isHMNT = MODTools.IsMagic(magic, "M&K!") || MODTools.IsMagic(magic, "FEST");
        bool maybeWOW = isMdKd;

        file.Seek(0);
        m_songName = file.ReadString(20, 20, StringReadMode.SpacePadded);

        EnsureSampleSlots(31);
        uint totalSampleLen = 0;
        uint wowSampleLen = 0;
        uint invalidBytes = 0;
        bool hasLongSamples = false;
        for (ushort smp = 1; smp <= 31; smp++)
        {
            var sampleHeader = MODSampleHeader.Read(file);
            invalidBytes += MODTools.ReadMODSample(sampleHeader, Samples[smp], out string sampleName, GetNumChannels() == 4);
            SampleNames[smp] = sampleName;
            totalSampleLen += Samples[smp].nLength;

            if (isHMNT)
                Samples[smp].nFineTune = unchecked((sbyte)-((sbyte)sampleHeader.finetune << 3));
            else if (Samples[smp].nLength > 65535)
                hasLongSamples = true;

            if (sampleHeader.length != 0 && sampleHeader.loopLength == 0)
                hasRepLen0 = true;
            else if (sampleHeader.length == 0 && sampleHeader.volume == 64)
                hasEmptySampleWithVolume = true;

            if (maybeWOW)
            {
                wowSampleLen += (uint)sampleHeader.length * 2;
                if (sampleHeader.finetune != 0)
                    maybeWOW = false;
                else if (sampleHeader.length > 0 && sampleHeader.volume != 64)
                    maybeWOW = false;
            }
        }

        if (invalidBytes > modMagicResult.invalidByteThreshold)
            return false;

        var fileHeader = MODFileHeader.Read(file);
        file.Seek(modMagicResult.patternDataOffset);

        if (fileHeader.restartPos > 0)
            maybeWOW = false;
        if (!maybeWOW)
            wowSampleLen = 0;

        ReadOrderFromArray(fileHeader.orderList);

        int realOrders = fileHeader.numOrders;
        if (realOrders > 128)
            realOrders = 128;
        else if (realOrders == 0)
        {
            realOrders = 128;
            while (realOrders > 1 && Order.Current[realOrders - 1] == 0)
                realOrders--;
        }

        ushort numPatterns = MODTools.GetNumPatterns(
            file, this, (ushort)realOrders, totalSampleLen, wowSampleLen, false);

        if (maybeWOW && GetNumChannels() == 8)
        {
            modMagicResult.madeWithTracker = "Mod's Grave";
            isGenericMultiChannel = true;
        }

        if (isFLT8)
        {
            for (int i = 0; i < Order.Current.Count; i++)
                Order.Current[i] = (ushort)(Order.Current[i] / 2);
        }

        realOrders--;
        Order.Current.RestartPos = fileHeader.restartPos;
        if (fileHeader.restartPos > realOrders || (fileHeader.restartPos == 0x78 && GetNumChannels() == 4))
            Order.Current.RestartPos = 0;

        Order.Current.SetDefaultSpeed(6);
        Order.Current.SetDefaultTempoInt(125);
        m_nMinPeriod = 14 * 4;
        m_nMaxPeriod = 3424 * 4;
        m_nSamplePreAmp = (uint)Util.Clip(256 / GetNumChannels(), 32, 128);
        m_SongFlags = SongFlags.SONG_FORMAT_NO_VOLCOL;

        SetupMODPanning();

        bool onlyAmigaNotes = true;
        bool fix7BitPanning = false;
        byte maxPanning = 0;
        const byte ENABLE_MOD_PANNING_THRESHOLD = 0x30;

        if (!isNoiseTracker)
        {
            int patternLength = GetNumChannels() * 64;
            bool leftPanning = false;
            bool extendedPanning = false;
            isNoiseTracker = isMdKd && !hasEmptySampleWithVolume && !hasLongSamples;
            for (ushort pat = 0; pat < numPatterns; pat++)
            {
                ushort patternBreaks = 0;
                for (int i = 0; i < patternLength; i++)
                {
                    byte[] data = file.ReadBytes(4);
                    if (data.Length != 4)
                        break;
                    var m = new ModCommand();
                    var (command, param) = ReadMODPatternEntry(data, ref m);
                    if (!m.IsAmigaNote())
                    {
                        isNoiseTracker = false;
                        onlyAmigaNotes = false;
                    }
                    if ((command > 0x06 && command < 0x0A)
                        || (command == 0x0E && param > 0x01)
                        || (command == 0x0F && param > 0x1F)
                        || (command == 0x0D && ++patternBreaks > 1))
                    {
                        isNoiseTracker = false;
                    }
                    if (command == 0x08)
                    {
                        maxPanning = Math.Max(maxPanning, param);
                        if (param < 0x80)
                            leftPanning = true;
                        else if (param > 0x8F && param != 0xA4)
                            extendedPanning = true;
                    }
                    else if (command == 0x0E && (param & 0xF0) == 0x80)
                    {
                        maxPanning = Math.Max(maxPanning, (byte)((param & 0x0F) << 4));
                    }
                }
            }
            fix7BitPanning = leftPanning && !extendedPanning && maxPanning >= ENABLE_MOD_PANNING_THRESHOLD;
        }
        file.Seek(modMagicResult.patternDataOffset);

        ushort readChannels = isFLT8 ? (ushort)4 : GetNumChannels();
        if (isFLT8)
            numPatterns++;

        bool hasTempoCommands = false;
        bool definitelyCIA = hasLongSamples;
        bool filterState = false;
        int filterTransitions = 0;

        for (ushort pat = 0; pat < numPatterns; pat++)
        {
            Pattern pattern;
            ushort rowStartChannel = 0;
            if (isFLT8)
            {
                ushort actualPattern = (ushort)(pat / 2);
                if ((pat % 2) == 0)
                    pattern = InsertPattern(actualPattern, 64);
                else
                    pattern = Patterns[actualPattern];
                rowStartChannel = (ushort)((pat % 2) == 0 ? 0 : 4);
            }
            else
            {
                pattern = InsertPattern(pat, 64);
            }

            var lastInstrument = new byte[GetNumChannels()];
            var instrWithoutNoteCount = new byte[GetNumChannels()];

            for (uint row = 0; row < 64; row++)
            {
                bool hasSpeedOnRow = false;
                bool hasTempoOnRow = false;

                for (ushort chn = 0; chn < readChannels; chn++)
                {
                    byte[] data = file.ReadBytes(4);
                    if (data.Length != 4)
                        break;
                    var m = new ModCommand();
                    var (command, param) = ReadMODPatternEntry(data, ref m);

                    if (command != 0 || param != 0)
                    {
                        if (isStartrekker && command == 0x0E)
                        {
                            command = 0;
                            param = 0;
                        }
                        else if (isStartrekker && command == 0x0F && param > 0x1F)
                        {
                            param = 0x1F;
                        }
                        ConvertModCommand(ref m, command, param);
                    }

                    if (m.command == EffectCommand.CMD_TEMPO)
                    {
                        hasTempoOnRow = true;
                        if (m.param < 100)
                            hasTempoCommands = true;
                    }
                    else if (m.command == EffectCommand.CMD_SPEED)
                    {
                        hasSpeedOnRow = true;
                    }
                    else if (m.command == EffectCommand.CMD_PATTERNBREAK && isNoiseTracker)
                    {
                        m.param = 0;
                    }
                    else if (m.command == EffectCommand.CMD_TREMOLO && isHMNT)
                    {
                        m.command = EffectCommand.CMD_HMN_MEGA_ARP;
                    }
                    else if (m.command == EffectCommand.CMD_PANNING8 && fix7BitPanning)
                    {
                        if (m.param == 0xA4)
                        {
                            m.command = EffectCommand.CMD_S3MCMDEX;
                            m.param = 0x91;
                        }
                        else
                        {
                            m.param = (byte)(m.param * 2);
                        }
                    }
                    else if (m.command == EffectCommand.CMD_MODCMDEX && m.param < 0x10)
                    {
                        bool newState = (m.param & 0x01) == 0;
                        if (newState != filterState)
                        {
                            filterState = newState;
                            filterTransitions++;
                        }
                    }

                    if (m.note == ModCommand.NOTE_NONE && m.instr > 0 && !isFLT8)
                    {
                        if (lastInstrument[chn] > 0 && lastInstrument[chn] != m.instr)
                        {
                            if (++instrWithoutNoteCount[chn] >= 4)
                                m_playBehaviourSet(PlayBehaviour.kMODSampleSwap);
                        }
                    }
                    else if (m.note != ModCommand.NOTE_NONE)
                    {
                        instrWithoutNoteCount[chn] = 0;
                    }

                    if (m.instr != 0)
                        lastInstrument[chn] = m.instr;

                    pattern.GetCommand(row, (ushort)(chn + rowStartChannel)) = m;
                }

                if (hasSpeedOnRow && hasTempoOnRow)
                    definitelyCIA = true;
            }
        }

        if (onlyAmigaNotes && !hasRepLen0
            && (MODTools.IsMagic(magic, "M.K.") || MODTools.IsMagic(magic, "M!K!") || MODTools.IsMagic(magic, "PATT")))
        {
            m_SongFlags |= SongFlags.SONG_AMIGALIMITS | SongFlags.SONG_PT_MODE;
            m_playBehaviourSet(PlayBehaviour.kMODSampleSwap);
            m_playBehaviourSet(PlayBehaviour.kMODOutOfRangeNoteDelay);
            m_playBehaviourSet(PlayBehaviour.kMODTempoOnSecondTick);
            if (maxPanning < ENABLE_MOD_PANNING_THRESHOLD)
            {
                m_playBehaviourSet(PlayBehaviour.kMODIgnorePanning);
                if (fileHeader.restartPos != 0x7F)
                    m_playBehaviourSet(PlayBehaviour.kMODOneShotLoops);
            }
        }

        if (onlyAmigaNotes && !isGenericMultiChannel && filterTransitions < 7)
            m_SongFlags |= SongFlags.SONG_ISAMIGA;
        if (isGenericMultiChannel || isMdKd || MODTools.IsMagic(magic, "M!K!"))
            m_playBehaviourSet(PlayBehaviour.kFT2MODTremoloRampWaveform);
        if (isInconexia)
            m_playBehaviourSet(PlayBehaviour.kMODIgnorePanning);

        file.Seek(modMagicResult.patternDataOffset + readChannels * 64 * 4 * numPatterns);
        for (ushort smp = 1; smp <= 31; smp++)
        {
            ModSample sample = Samples[smp];
            if (sample.nLength == 0)
                continue;

            if (isMdKd && onlyAmigaNotes && !hasEmptySampleWithVolume)
                sample.nLength = Math.Max(sample.nLength, sample.nLoopEnd);

            sample.AllocateSample();
            byte[] raw = file.ReadBytes((int)sample.nLength);
            if (sample.Data8 != null)
            {
                for (int i = 0; i < raw.Length && i < sample.Data8.Length; i++)
                    sample.Data8[i] = unchecked((sbyte)raw[i]);
            }
        }

        // Dummy sample for the ultimate beeper.mod.
        {
            ModSample sample = Samples[0];
            sample.Initialize(ModType.MOD);
            sample.nLength = 2;
            sample.nLoopStart = 0;
            sample.nLoopEnd = 2;
            sample.nVolume = 0;
            sample.uFlags |= SampleFlags.CHN_LOOP;
            sample.AllocateSample();
        }

        m_nMaxSample = 31;
        m_nMaxPattern = numPatterns;
        _ = hasTempoCommands; // Used by the VBlank timing heuristic once GetLength exists.
        _ = definitelyCIA;
        return true;
    }
}
