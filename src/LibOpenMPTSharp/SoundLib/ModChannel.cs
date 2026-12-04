// Port of the ModChannel state used by the playback engine
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed class ModChannel
{
    [Flags]
    public enum ResetFlags
    {
        resetChannelSettings = 1,
        resetSetPosBasic = 2,
        resetSetPosAdvanced = 4,
        resetSetPosFull = resetSetPosBasic | resetSetPosAdvanced | resetChannelSettings,
        resetTotal = resetSetPosFull,
    }

    /// <summary>Port of ModChannel::EnvInfo (envelope playback state).</summary>
    public sealed class EnvelopeInfo
    {
        public uint nEnvPosition;
        public int nEnvValueAtReleaseJump = -1; // NOT_YET_RELEASED
        public EnvelopeFlags flags;

        public void Reset()
        {
            nEnvPosition = 0;
            nEnvValueAtReleaseJump = -1;
        }
    }

    // Mixer information
    public SamplePosition position;
    public SamplePosition increment;
    public ModSample? pCurrentSample;
    public int leftVol;
    public int rightVol;
    public int leftRamp;
    public int rightRamp;
    public int rampLeftVol;
    public int rampRightVol;
    public int[] nFilter_Y0 = new int[2];
    public int[] nFilter_Y1 = new int[2];
    public int nFilter_A0, nFilter_B0, nFilter_B1, nFilter_HP;

    public uint nLength;
    public uint nLoopStart;
    public uint nLoopEnd;
    public ChannelFlags dwFlags;
    public int nROfs, nLOfs;
    public uint nRampLength;

    public ModSample? pModSample;
    public ModInstrument? pModInstrument;
    public EnvelopeInfo VolEnv = new EnvelopeInfo();
    public EnvelopeInfo PanEnv = new EnvelopeInfo();
    public EnvelopeInfo PitchEnv = new EnvelopeInfo();
    public uint prevNoteOffset;
    public uint oldOffset;
    public ChannelFlags dwOldFlags;
    public int newLeftVol, newRightVol;
    public int nRealVolume, nRealPan;
    public int nVolume, nPan, nFadeOutVol;
    public int nPeriod;
    public int nC5Speed, nPortamentoDest;
    public int cachedPeriod, glissandoPeriod;
    public int nCalcVolume;
    public int nAutoVibDepth;
    public uint nEFxOffset;
    public uint nPatternLoop;
    public ushort portamentoSlide;
    public short nFineTune;
    public short microTuning;
    public short nVolSwing, nPanSwing;
    public short nCutSwing, nResSwing;
    public ushort volSlideDownRemain, volSlideDownTotal;
    public ushort nRestorePanOnNewNote;
    public ushort nnaGeneration;
    public uint nnaChannelAge;
    public ushort nMasterChn;
    public ushort swapSampleIndex;
    public ModCommand rowCommand;
    public byte nGlobalVol;
    public byte nInsVol;
    public sbyte nTranspose;
    public ResamplingMode resamplingMode;
    public byte nRestoreResonanceOnNewNote;
    public byte nRestoreCutoffOnNewNote;
    public byte nNote;
    public NewNoteAction nNNA;
    public byte nLastNote;
    public byte nArpeggioLastNote, lastMidiNoteWithoutArp;
    public byte nNewNote, nNewIns, nOldIns, nCommand, nArpeggio;
    public byte nRetrigParam, nRetrigCount;
    public byte nOldVolumeSlide, nOldFineVolUpDown;
    public byte nOldPortaUp, nOldPortaDown, nOldFinePortaUpDown, nOldExtraFinePortaUpDown;
    public byte nOldPanSlide, nOldChnVolSlide;
    public byte nOldGlobalVolSlide;
    public byte nAutoVibPos, nVibratoPos, nTremoloPos, nPanbrelloPos;
    public byte nVibratoType, nVibratoSpeed, nVibratoDepth;
    public byte nTremoloType, nTremoloSpeed, nTremoloDepth;
    public byte nPanbrelloType, nPanbrelloSpeed, nPanbrelloDepth;
    public sbyte nPanbrelloOffset, nPanbrelloRandomMemory;
    public byte nOldCmdEx, nOldVolParam, nOldTempo;
    public byte nOldHiOffset;
    public byte nCutOff, nResonance;
    public byte nTremorCount, nTremorParam;
    public byte nPatternLoopCount;
    public byte nLeftVU, nRightVU;
    public byte nActiveMacro;
    public byte volSlideDownStart;
    public FilterMode nFilterMode;
    public byte nEFxSpeed, nEFxDelay;
    public byte noteSlideParam, noteSlideCounter;
    public byte lastZxxParam;
    public bool isFirstTick;
    public bool triggerNote;
    public bool isPreviewNote;
    public bool isPaused;
    public bool portaTargetReached;
    public bool fcPortaTick;

    public void Reset(ResetFlags resetMask, CSoundFile sndFile, ushort sourceChannel, ChannelFlags muteFlag)
    {
        ModSample? defaultSample = (sndFile.GetType() == ModType.MOD && sndFile.Samples[0].HasSampleData())
            ? sndFile.Samples[0]
            : null;

        if ((resetMask & ResetFlags.resetSetPosBasic) != 0)
        {
            nNote = nNewNote = ModCommand.NOTE_NONE;
            nArpeggioLastNote = lastMidiNoteWithoutArp = ModCommand.NOTE_NONE;
            nNewIns = nOldIns = 0;
            swapSampleIndex = 0;
            pModSample = defaultSample;
            pModInstrument = null;
            nPortamentoDest = 0;
            nCommand = (byte)EffectCommand.CMD_NONE;
            nPatternLoopCount = 0;
            nPatternLoop = 0;
            nFadeOutVol = 0;
            VolEnv.Reset();
            PanEnv.Reset();
            PitchEnv.Reset();
            VolEnv.flags = 0;
            PanEnv.flags = 0;
            PitchEnv.flags = 0;
            dwFlags |= ChannelFlags.CHN_KEYOFF | ChannelFlags.CHN_NOTEFADE;
            dwOldFlags = 0;
            nInsVol = 64;
            nnaGeneration = 0;
            nRetrigParam = 1;
            nRetrigCount = 0;
            microTuning = 0;
            nTremorCount = 0;
            nEFxSpeed = 0;
            prevNoteOffset = 0;
            lastZxxParam = 0xFF;
            isFirstTick = false;
            triggerNote = false;
            isPreviewNote = false;
            isPaused = false;
            portaTargetReached = false;
            rowCommand.Clear();
        }

        if ((resetMask & ResetFlags.resetSetPosAdvanced) != 0)
        {
            increment = new SamplePosition(0);
            nPeriod = 0;
            position.Set(0);
            nLength = 0;
            nLoopStart = 0;
            nLoopEnd = 0;
            nROfs = nLOfs = 0;
            pModSample = defaultSample;
            pModInstrument = null;
            nCutOff = 0x7F;
            nResonance = 0;
            nFilterMode = FilterMode.LowPass;
            rightVol = leftVol = 0;
            newRightVol = newLeftVol = 0;
            rightRamp = leftRamp = 0;
            nVolume = 0;
            nVibratoPos = nTremoloPos = nPanbrelloPos = 0;
            nOldHiOffset = 0;
            nLeftVU = nRightVU = 0;
            nOldExtraFinePortaUpDown = nOldFinePortaUpDown = nOldPortaDown = nOldPortaUp = 0;
            portamentoSlide = 0;
            nMasterChn = 0;
        }

        if ((resetMask & ResetFlags.resetChannelSettings) != 0)
        {
            if (sourceChannel < sndFile.ChnSettings.Count)
            {
                var settings = sndFile.ChnSettings[sourceChannel];
                dwFlags = settings.dwFlags;
                nPan = settings.nPan;
                nGlobalVol = settings.nVolume;
                if ((dwFlags & ChannelFlags.CHN_MUTE) != 0)
                {
                    dwFlags &= ~ChannelFlags.CHN_MUTE;
                    dwFlags |= muteFlag;
                }
            }
            else
            {
                dwFlags = 0;
                nPan = 128;
                nGlobalVol = 64;
            }
            nRestorePanOnNewNote = 0;
            nRestoreCutoffOnNewNote = 0;
            nRestoreResonanceOnNewNote = 0;
        }
    }

    public void Stop()
    {
        nPeriod = 0;
        increment.Set(0);
        position.Set(0);
        nLeftVU = nRightVU = 0;
    }

    public bool IsSamplePlaying() => !increment.IsZero();

    /// <summary>Copies all playback state from another channel (NNA channel spawn).</summary>
    public void CopyFrom(ModChannel other)
    {
        position = other.position;
        increment = other.increment;
        pCurrentSample = other.pCurrentSample;
        leftVol = other.leftVol;
        rightVol = other.rightVol;
        leftRamp = other.leftRamp;
        rightRamp = other.rightRamp;
        rampLeftVol = other.rampLeftVol;
        rampRightVol = other.rampRightVol;
        Array.Copy(other.nFilter_Y0, nFilter_Y0, 2);
        Array.Copy(other.nFilter_Y1, nFilter_Y1, 2);
        nFilter_A0 = other.nFilter_A0;
        nFilter_B0 = other.nFilter_B0;
        nFilter_B1 = other.nFilter_B1;
        nFilter_HP = other.nFilter_HP;
        nLength = other.nLength;
        nLoopStart = other.nLoopStart;
        nLoopEnd = other.nLoopEnd;
        dwFlags = other.dwFlags;
        nROfs = other.nROfs;
        nLOfs = other.nLOfs;
        nRampLength = other.nRampLength;
        pModSample = other.pModSample;
        pModInstrument = other.pModInstrument;
        VolEnv.nEnvPosition = other.VolEnv.nEnvPosition;
        VolEnv.nEnvValueAtReleaseJump = other.VolEnv.nEnvValueAtReleaseJump;
        VolEnv.flags = other.VolEnv.flags;
        PanEnv.nEnvPosition = other.PanEnv.nEnvPosition;
        PanEnv.nEnvValueAtReleaseJump = other.PanEnv.nEnvValueAtReleaseJump;
        PanEnv.flags = other.PanEnv.flags;
        PitchEnv.nEnvPosition = other.PitchEnv.nEnvPosition;
        PitchEnv.nEnvValueAtReleaseJump = other.PitchEnv.nEnvValueAtReleaseJump;
        PitchEnv.flags = other.PitchEnv.flags;
        prevNoteOffset = other.prevNoteOffset;
        oldOffset = other.oldOffset;
        dwOldFlags = other.dwOldFlags;
        newLeftVol = other.newLeftVol;
        newRightVol = other.newRightVol;
        nRealVolume = other.nRealVolume;
        nRealPan = other.nRealPan;
        nVolume = other.nVolume;
        nPan = other.nPan;
        nFadeOutVol = other.nFadeOutVol;
        nPeriod = other.nPeriod;
        nC5Speed = other.nC5Speed;
        nPortamentoDest = other.nPortamentoDest;
        cachedPeriod = other.cachedPeriod;
        glissandoPeriod = other.glissandoPeriod;
        nCalcVolume = other.nCalcVolume;
        nAutoVibDepth = other.nAutoVibDepth;
        nEFxOffset = other.nEFxOffset;
        nPatternLoop = other.nPatternLoop;
        portamentoSlide = other.portamentoSlide;
        nFineTune = other.nFineTune;
        microTuning = other.microTuning;
        nVolSwing = other.nVolSwing;
        nPanSwing = other.nPanSwing;
        nCutSwing = other.nCutSwing;
        nResSwing = other.nResSwing;
        volSlideDownRemain = other.volSlideDownRemain;
        volSlideDownTotal = other.volSlideDownTotal;
        nRestorePanOnNewNote = other.nRestorePanOnNewNote;
        nnaGeneration = other.nnaGeneration;
        nnaChannelAge = other.nnaChannelAge;
        nMasterChn = other.nMasterChn;
        swapSampleIndex = other.swapSampleIndex;
        rowCommand = other.rowCommand;
        nGlobalVol = other.nGlobalVol;
        nInsVol = other.nInsVol;
        nTranspose = other.nTranspose;
        resamplingMode = other.resamplingMode;
        nRestoreResonanceOnNewNote = other.nRestoreResonanceOnNewNote;
        nRestoreCutoffOnNewNote = other.nRestoreCutoffOnNewNote;
        nNote = other.nNote;
        nNNA = other.nNNA;
        nLastNote = other.nLastNote;
        nArpeggioLastNote = other.nArpeggioLastNote;
        lastMidiNoteWithoutArp = other.lastMidiNoteWithoutArp;
        nNewNote = other.nNewNote;
        nNewIns = other.nNewIns;
        nOldIns = other.nOldIns;
        nCommand = other.nCommand;
        nArpeggio = other.nArpeggio;
        nRetrigParam = other.nRetrigParam;
        nRetrigCount = other.nRetrigCount;
        nOldVolumeSlide = other.nOldVolumeSlide;
        nOldFineVolUpDown = other.nOldFineVolUpDown;
        nOldPortaUp = other.nOldPortaUp;
        nOldPortaDown = other.nOldPortaDown;
        nOldFinePortaUpDown = other.nOldFinePortaUpDown;
        nOldExtraFinePortaUpDown = other.nOldExtraFinePortaUpDown;
        nOldPanSlide = other.nOldPanSlide;
        nOldChnVolSlide = other.nOldChnVolSlide;
        nOldGlobalVolSlide = other.nOldGlobalVolSlide;
        nAutoVibPos = other.nAutoVibPos;
        nVibratoPos = other.nVibratoPos;
        nTremoloPos = other.nTremoloPos;
        nPanbrelloPos = other.nPanbrelloPos;
        nVibratoType = other.nVibratoType;
        nVibratoSpeed = other.nVibratoSpeed;
        nVibratoDepth = other.nVibratoDepth;
        nTremoloType = other.nTremoloType;
        nTremoloSpeed = other.nTremoloSpeed;
        nTremoloDepth = other.nTremoloDepth;
        nPanbrelloType = other.nPanbrelloType;
        nPanbrelloSpeed = other.nPanbrelloSpeed;
        nPanbrelloDepth = other.nPanbrelloDepth;
        nPanbrelloOffset = other.nPanbrelloOffset;
        nPanbrelloRandomMemory = other.nPanbrelloRandomMemory;
        nOldCmdEx = other.nOldCmdEx;
        nOldVolParam = other.nOldVolParam;
        nOldTempo = other.nOldTempo;
        nOldHiOffset = other.nOldHiOffset;
        nCutOff = other.nCutOff;
        nResonance = other.nResonance;
        nTremorCount = other.nTremorCount;
        nTremorParam = other.nTremorParam;
        nPatternLoopCount = other.nPatternLoopCount;
        nLeftVU = other.nLeftVU;
        nRightVU = other.nRightVU;
        nActiveMacro = other.nActiveMacro;
        volSlideDownStart = other.volSlideDownStart;
        nFilterMode = other.nFilterMode;
        nEFxSpeed = other.nEFxSpeed;
        nEFxDelay = other.nEFxDelay;
        noteSlideParam = other.noteSlideParam;
        noteSlideCounter = other.noteSlideCounter;
        lastZxxParam = other.lastZxxParam;
        isFirstTick = other.isFirstTick;
        triggerNote = other.triggerNote;
        isPreviewNote = other.isPreviewNote;
        isPaused = other.isPaused;
        portaTargetReached = other.portaTargetReached;
        fcPortaTick = other.fcPortaTick;
    }
}
