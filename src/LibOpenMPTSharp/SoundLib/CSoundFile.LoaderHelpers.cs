// Port of the shared CSoundFile helpers used by the MOD loader
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    public void InitializeGlobals(ModType type, ushort numChannels)
    {
        m_nType = type;
        if (numChannels > SndDefs.MAX_BASECHANNELS)
            numChannels = SndDefs.MAX_BASECHANNELS;

        m_playBehaviour = new bool[(int)PlayBehaviour.kMaxPlayBehaviours];
        SetDefaultPlaybackBehaviour(type);

        m_nInstruments = 0;
        m_nMaxSample = 0;
        m_nMaxPattern = 0;
        m_nSamplePreAmp = 48;
        m_nDefaultGlobalVolume = SndDefs.MAX_GLOBAL_VOLUME;
        m_SongFlags = 0;
        m_nDefaultSpeed = 6;
        m_nDefaultTempo = new Tempo(125, 0);

        Patterns.Clear();
        Order.Initialize();

        Samples.Clear();
        Samples.Add(new ModSample());
        SampleNames.Clear();
        SampleNames.Add(string.Empty);
        Instruments.Clear();
        Instruments.Add(new ModInstrument());

        if ((type & (ModType.DIGI | ModType.MED | ModType.MOD | ModType.OKT | ModType.SFX | ModType.STP)) != 0)
            m_SongFlags |= SongFlags.SONG_ISAMIGA;
        if ((type & (ModType.AMF0 | ModType.DIGI | ModType.MTM)) != 0)
            m_SongFlags |= SongFlags.SONG_FORMAT_NO_VOLCOL;

        ResizeChannels(numChannels);
        foreach (var channel in ChnSettings)
        {
            channel.dwFlags = 0;
            channel.nPan = 128;
            channel.nVolume = 64;
            channel.nMixPlugin = 0;
            channel.szName = string.Empty;
        }
    }

    public void SetDefaultPlaybackBehaviour(ModType type)
    {
        Array.Clear(m_playBehaviour, 0, m_playBehaviour.Length);
        switch (type)
        {
            case ModType.MOD:
                m_playBehaviourSet(PlayBehaviour.kRowDelayWithNoteDelay);
                break;
            case ModType.S3M:
                // GetDefaultPlaybackBehaviour(MOD_TYPE_S3M)
                m_playBehaviourSet(PlayBehaviour.MSF_COMPATIBLE_PLAY);
                m_playBehaviourSet(PlayBehaviour.kTempoClamp);
                m_playBehaviourSet(PlayBehaviour.kPanOverride);
                m_playBehaviourSet(PlayBehaviour.kITPanbrelloHold);
                m_playBehaviourSet(PlayBehaviour.kFT2ST3OffsetOutOfRange);
                m_playBehaviourSet(PlayBehaviour.kST3NoMutedChannels);
                m_playBehaviourSet(PlayBehaviour.kST3PortaSampleChange);
                m_playBehaviourSet(PlayBehaviour.kST3EffectMemory);
                m_playBehaviourSet(PlayBehaviour.kST3VibratoMemory);
                m_playBehaviourSet(PlayBehaviour.KST3PortaAfterArpeggio);
                m_playBehaviourSet(PlayBehaviour.kRowDelayWithNoteDelay);
                m_playBehaviourSet(PlayBehaviour.kST3OffsetWithoutInstrument);
                m_playBehaviourSet(PlayBehaviour.kST3RetrigAfterNoteCut);
                m_playBehaviourSet(PlayBehaviour.kST3SampleSwap);
                m_playBehaviourSet(PlayBehaviour.kOPLNoteOffOnNoteChange);
                m_playBehaviourSet(PlayBehaviour.kApplyUpperPeriodLimit);
                m_playBehaviourSet(PlayBehaviour.kST3TonePortaWithAdlibNote);
                m_playBehaviourSet(PlayBehaviour.kS3MIgnoreCombinedFineSlides);
                // Default behaviour follows GUS.
                m_playBehaviourReset(PlayBehaviour.kST3SampleSwap);
                m_playBehaviourReset(PlayBehaviour.kS3MIgnoreCombinedFineSlides);
                break;
            case ModType.XM:
                m_playBehaviourSet(PlayBehaviour.kFT2Arpeggio);
                m_playBehaviourSet(PlayBehaviour.kFT2Retrigger);
                m_playBehaviourSet(PlayBehaviour.kFT2VolColVibrato);
                m_playBehaviourSet(PlayBehaviour.kFT2PortaNoNote);
                m_playBehaviourSet(PlayBehaviour.kFT2KeyOff);
                m_playBehaviourSet(PlayBehaviour.kFT2PanSlide);
                m_playBehaviourSet(PlayBehaviour.kFT2ST3OffsetOutOfRange);
                m_playBehaviourSet(PlayBehaviour.kFT2RestrictXCommand);
                m_playBehaviourSet(PlayBehaviour.kFT2RetrigWithNoteDelay);
                m_playBehaviourSet(PlayBehaviour.kFT2SetPanEnvPos);
                m_playBehaviourSet(PlayBehaviour.kFT2PortaIgnoreInstr);
                m_playBehaviourSet(PlayBehaviour.kFT2VolColMemory);
                m_playBehaviourSet(PlayBehaviour.kFT2LoopE60Restart);
                m_playBehaviourSet(PlayBehaviour.kFT2ProcessSilentChannels);
                m_playBehaviourSet(PlayBehaviour.kFT2ReloadSampleSettings);
                m_playBehaviourSet(PlayBehaviour.kFT2PortaDelay);
                m_playBehaviourSet(PlayBehaviour.kFT2Transpose);
                m_playBehaviourSet(PlayBehaviour.kFT2PatternLoopWithJumps);
                m_playBehaviourSet(PlayBehaviour.kFT2PortaTargetNoReset);
                m_playBehaviourSet(PlayBehaviour.kFT2EnvelopeEscape);
                m_playBehaviourSet(PlayBehaviour.kFT2Tremor);
                m_playBehaviourSet(PlayBehaviour.kFT2OutOfRangeDelay);
                m_playBehaviourSet(PlayBehaviour.kFT2Periods);
                m_playBehaviourSet(PlayBehaviour.kFT2PanWithDelayedNoteOff);
                m_playBehaviourSet(PlayBehaviour.kFT2VolColDelay);
                m_playBehaviourSet(PlayBehaviour.kFT2FinetunePrecision);
                m_playBehaviourSet(PlayBehaviour.kRowDelayWithNoteDelay);
                m_playBehaviourSet(PlayBehaviour.kFT2PanSustainRelease);
                m_playBehaviourSet(PlayBehaviour.kFT2AutoVibratoAbortSweep);
                m_playBehaviourSet(PlayBehaviour.kFT2PortaUpDownMemory);
                break;
            case ModType.IT:
                // GetSupportedPlaybackBehaviour(MOD_TYPE_IT)
                m_playBehaviourSet(PlayBehaviour.MSF_COMPATIBLE_PLAY);
                m_playBehaviourSet(PlayBehaviour.kPeriodsAreHertz);
                m_playBehaviourSet(PlayBehaviour.kTempoClamp);
                m_playBehaviourSet(PlayBehaviour.kPerChannelGlobalVolSlide);
                m_playBehaviourSet(PlayBehaviour.kPanOverride);
                m_playBehaviourSet(PlayBehaviour.kITInstrWithoutNote);
                m_playBehaviourSet(PlayBehaviour.kITVolColFinePortamento);
                m_playBehaviourSet(PlayBehaviour.kITArpeggio);
                m_playBehaviourSet(PlayBehaviour.kITOutOfRangeDelay);
                m_playBehaviourSet(PlayBehaviour.kITPortaMemoryShare);
                m_playBehaviourSet(PlayBehaviour.kITPatternLoopTargetReset);
                m_playBehaviourSet(PlayBehaviour.kITFT2PatternLoop);
                m_playBehaviourSet(PlayBehaviour.kITPingPongNoReset);
                m_playBehaviourSet(PlayBehaviour.kITEnvelopeReset);
                m_playBehaviourSet(PlayBehaviour.kITClearOldNoteAfterCut);
                m_playBehaviourSet(PlayBehaviour.kITVibratoTremoloPanbrello);
                m_playBehaviourSet(PlayBehaviour.kITTremor);
                m_playBehaviourSet(PlayBehaviour.kITRetrigger);
                m_playBehaviourSet(PlayBehaviour.kITMultiSampleBehaviour);
                m_playBehaviourSet(PlayBehaviour.kITPortaTargetReached);
                m_playBehaviourSet(PlayBehaviour.kITPatternLoopBreak);
                m_playBehaviourSet(PlayBehaviour.kITOffset);
                m_playBehaviourSet(PlayBehaviour.kITSwingBehaviour);
                m_playBehaviourSet(PlayBehaviour.kITNNAReset);
                m_playBehaviourSet(PlayBehaviour.kITSCxStopsSample);
                m_playBehaviourSet(PlayBehaviour.kITEnvelopePositionHandling);
                m_playBehaviourSet(PlayBehaviour.kITPortamentoInstrument);
                m_playBehaviourSet(PlayBehaviour.kITPingPongMode);
                m_playBehaviourSet(PlayBehaviour.kITRealNoteMapping);
                m_playBehaviourSet(PlayBehaviour.kITHighOffsetNoRetrig);
                m_playBehaviourSet(PlayBehaviour.kITFilterBehaviour);
                m_playBehaviourSet(PlayBehaviour.kITNoSurroundPan);
                m_playBehaviourSet(PlayBehaviour.kITShortSampleRetrig);
                m_playBehaviourSet(PlayBehaviour.kITPortaNoNote);
                m_playBehaviourSet(PlayBehaviour.kITFT2DontResetNoteOffOnPorta);
                m_playBehaviourSet(PlayBehaviour.kITVolColMemory);
                m_playBehaviourSet(PlayBehaviour.kITPortamentoSwapResetsPos);
                m_playBehaviourSet(PlayBehaviour.kITEmptyNoteMapSlot);
                m_playBehaviourSet(PlayBehaviour.kITFirstTickHandling);
                m_playBehaviourSet(PlayBehaviour.kITSampleAndHoldPanbrello);
                m_playBehaviourSet(PlayBehaviour.kITClearPortaTarget);
                m_playBehaviourSet(PlayBehaviour.kITPanbrelloHold);
                m_playBehaviourSet(PlayBehaviour.kITPanningReset);
                m_playBehaviourSet(PlayBehaviour.kITPatternLoopWithJumps);
                m_playBehaviourSet(PlayBehaviour.kITInstrWithNoteOff);
                m_playBehaviourSet(PlayBehaviour.kITMultiSampleInstrumentNumber);
                m_playBehaviourSet(PlayBehaviour.kRowDelayWithNoteDelay);
                m_playBehaviourSet(PlayBehaviour.kITInstrWithNoteOffOldEffects);
                m_playBehaviourSet(PlayBehaviour.kITDoNotOverrideChannelPan);
                m_playBehaviourSet(PlayBehaviour.kITDCTBehaviour);
                m_playBehaviourSet(PlayBehaviour.kITPitchPanSeparation);
                m_playBehaviourSet(PlayBehaviour.kITResetFilterOnPortaSmpChange);
                m_playBehaviourSet(PlayBehaviour.kITInitialNoteMemory);
                m_playBehaviourSet(PlayBehaviour.kITNoSustainOnPortamento);
                m_playBehaviourSet(PlayBehaviour.kITEmptyNoteMapSlotIgnoreCell);
                m_playBehaviourSet(PlayBehaviour.kITOffsetWithInstrNumber);
                m_playBehaviourSet(PlayBehaviour.kITDoublePortamentoSlides);
                m_playBehaviourSet(PlayBehaviour.kITCarryAfterNoteOff);
                m_playBehaviourSet(PlayBehaviour.kITNoteCutWithPorta);
                m_playBehaviourSet(PlayBehaviour.kITVolColNoSlidePropagation);
                m_playBehaviourSet(PlayBehaviour.kITStoppedFilterEnvAtStart);
                m_playBehaviourSet(PlayBehaviour.kITCompatGxxCarryPortaWithIns);
                break;
            default:
                m_playBehaviourSet(PlayBehaviour.MSF_COMPATIBLE_PLAY);
                m_playBehaviourSet(PlayBehaviour.kPeriodsAreHertz);
                m_playBehaviourSet(PlayBehaviour.kTempoClamp);
                m_playBehaviourSet(PlayBehaviour.kPanOverride);
                break;
        }
    }

    public void SetupMODPanning(bool forceSetup = false)
    {
        if ((GetType() & ModType.MOD) == 0 && !forceSetup)
            return;

        for (ushort chn = 0; chn < GetNumChannels(); chn++)
        {
            var settings = ChnSettings[chn];
            settings.dwFlags &= ~ChannelFlags.CHN_SURROUND;
            settings.nPan = (((chn & 3) == 1) || ((chn & 3) == 2)) ? (ushort)0xC0 : (ushort)0x40;
            ChnSettings[chn] = settings;
        }
    }

    public static (byte command, byte param) ReadMODPatternEntry(byte[] data, ref ModCommand m)
    {
        int period = ((data[0] & 0x0F) << 8) | data[1];
        int note = ModCommand.NOTE_NONE;
        if (period > 0 && period != 0xFFF)
        {
            note = Tables.ProTrackerPeriodTable.Length + 23 + ModCommand.NOTE_MIN;
            for (int i = 0; i < Tables.ProTrackerPeriodTable.Length; i++)
            {
                if (period >= Tables.ProTrackerPeriodTable[i])
                {
                    if (period != Tables.ProTrackerPeriodTable[i] && i != 0)
                    {
                        int p1 = Tables.ProTrackerPeriodTable[i - 1];
                        int p2 = Tables.ProTrackerPeriodTable[i];
                        if (p1 - period < period - p2)
                        {
                            note = i + 23 + ModCommand.NOTE_MIN;
                            break;
                        }
                    }
                    note = i + 24 + ModCommand.NOTE_MIN;
                    break;
                }
            }
        }

        m.note = (byte)note;
        m.instr = (byte)((data[2] >> 4) | (data[0] & 0x10));
        m.command = EffectCommand.CMD_NONE;
        byte command = (byte)(data[2] & 0x0F);
        byte param = data[3];
        return (command, param);
    }

    private static readonly EffectCommand[] ModEffectTranslation =
    {
        EffectCommand.CMD_ARPEGGIO, EffectCommand.CMD_PORTAMENTOUP, EffectCommand.CMD_PORTAMENTODOWN, EffectCommand.CMD_TONEPORTAMENTO,
        EffectCommand.CMD_VIBRATO, EffectCommand.CMD_TONEPORTAVOL, EffectCommand.CMD_VIBRATOVOL, EffectCommand.CMD_TREMOLO,
        EffectCommand.CMD_PANNING8, EffectCommand.CMD_OFFSET, EffectCommand.CMD_VOLUMESLIDE, EffectCommand.CMD_POSITIONJUMP,
        EffectCommand.CMD_VOLUME, EffectCommand.CMD_PATTERNBREAK, EffectCommand.CMD_MODCMDEX, EffectCommand.CMD_TEMPO,
        EffectCommand.CMD_GLOBALVOLUME, EffectCommand.CMD_GLOBALVOLSLIDE, EffectCommand.CMD_NONE, EffectCommand.CMD_NONE,
        EffectCommand.CMD_KEYOFF, EffectCommand.CMD_SETENVPOSITION, EffectCommand.CMD_NONE, EffectCommand.CMD_NONE,
        EffectCommand.CMD_NONE, EffectCommand.CMD_PANNINGSLIDE, EffectCommand.CMD_NONE, EffectCommand.CMD_RETRIG,
        EffectCommand.CMD_NONE, EffectCommand.CMD_TREMOR, EffectCommand.CMD_NONE, EffectCommand.CMD_NONE,
        EffectCommand.CMD_DUMMY, EffectCommand.CMD_XFINEPORTAUPDOWN, EffectCommand.CMD_PANBRELLO, EffectCommand.CMD_MIDI,
        EffectCommand.CMD_SMOOTHMIDI, EffectCommand.CMD_SMOOTHMIDI, EffectCommand.CMD_XPARAM,
    };

    public static void ConvertModCommand(ref ModCommand m, byte command, byte param)
    {
        m.command = EffectCommand.CMD_NONE;
        m.param = param;
        if (command == 0x00 && param == 0x00)
        {
            m.command = EffectCommand.CMD_NONE;
        }
        else if (command == 0x0F && param < 0x20)
        {
            m.command = EffectCommand.CMD_SPEED;
        }
        else if (command < ModEffectTranslation.Length)
        {
            m.command = ModEffectTranslation[command];
            if (m.command == EffectCommand.CMD_PATTERNBREAK)
                m.param = (byte)(((m.param >> 4) * 10) + (m.param & 0x0F));
        }
    }

    public void ReadOrderFromArray(byte[] orders, int howMany = 128, ushort stopIndex = ushort.MaxValue, ushort ignoreIndex = ushort.MaxValue)
    {
        howMany = Math.Min(howMany, orders.Length);
        howMany = Math.Min(howMany, (int)SndDefs.MAX_ORDERS);
        var sequence = Order.Current;
        sequence.Resize((ushort)howMany);
        for (int i = 0; i < howMany; i++)
        {
            ushort pat = orders[i];
            if (pat == stopIndex) pat = SndDefs.PATTERNINDEX_INVALID;
            else if (pat == ignoreIndex) pat = SndDefs.PATTERNINDEX_SKIP;
            sequence[i] = pat;
        }
    }
}
