// Port of soundlib/ModInstrument.h and ModInstrument.cpp (OpenMPT 0.9.0-pre.13,
// commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;
using System.Collections.Generic;

namespace LibOpenMPT.SoundLib;

internal sealed class ModInstrument
{
    public ushort nFadeOut = 256;
    public ushort nGlobalVol = 64;
    public ushort nPan = 32 * 4;
    public ushort nVolRampUp = 0;
    public ResamplingMode resampling = ResamplingMode.SRCMODE_DEFAULT;

    public InstrumentFlags dwFlags;
    public NewNoteAction nNNA = NewNoteAction.NoteCut;
    public DuplicateCheckType nDCT = DuplicateCheckType.None;
    public DuplicateNoteAction nDNA = DuplicateNoteAction.NoteCut;

    public byte nPanSwing = 0;
    public byte nVolSwing = 0;
    public byte nIFC = 0;
    public byte nIFR = 0;
    public byte nCutSwing = 0;
    public byte nResSwing = 0;
    public FilterMode filterMode = FilterMode.Unchanged;

    public sbyte nPPS = 0;
    public byte nPPC = ModCommand.NOTE_MIDDLEC - ModCommand.NOTE_MIN;

    public ushort wMidiBank = 0;
    public byte nMidiProgram = 0;
    public byte nMidiChannel = 0;
    public byte nMidiDrumKey = 0;
    public sbyte midiPWD = 2;
    public byte nMixPlug = 0;
    public PlugVelocityHandling pluginVelocityHandling = PlugVelocityHandling.PLUGIN_VELOCITYHANDLING_CHANNEL;
    public PlugVolumeHandling pluginVolumeHandling = PlugVolumeHandling.PLUGIN_VOLUMEHANDLING_IGNORE;

    public Tempo pitchToTempoLock = new Tempo(0, 0);

    public InstrumentEnvelope VolEnv = new InstrumentEnvelope();
    public InstrumentEnvelope PanEnv = new InstrumentEnvelope();
    public InstrumentEnvelope PitchEnv = new InstrumentEnvelope();

    public byte[] NoteMap = new byte[128];
    public ushort[] Keyboard = new ushort[128];

    public string name = string.Empty;
    public string filename = string.Empty;

    public ModInstrument(ushort sample = 0)
    {
        ResetNoteMap();
        AssignSample(sample);
    }

    public void AssignSample(ushort sample)
    {
        for (int i = 0; i < Keyboard.Length; i++)
            Keyboard[i] = sample;
    }

    public void ResetNoteMap()
    {
        for (int i = 0; i < NoteMap.Length; i++)
            NoteMap[i] = (byte)(ModCommand.NOTE_MIN + i);
    }

    public bool IsCutoffEnabled() => (nIFC & 0x80) != 0;
    public bool IsResonanceEnabled() => (nIFR & 0x80) != 0;
    public byte GetCutoff() => (byte)(nIFC & 0x7F);
    public byte GetResonance() => (byte)(nIFR & 0x7F);

    public void SetCutoff(byte cutoff, bool enable)
    {
        nIFC = (byte)(Math.Min(cutoff, (byte)0x7F) | (enable ? 0x80 : 0x00));
    }

    public void SetResonance(byte resonance, bool enable)
    {
        nIFR = (byte)(Math.Min(resonance, (byte)0x7F) | (enable ? 0x80 : 0x00));
    }

    public bool HasValidMIDIChannel() => nMidiChannel >= 1 && nMidiChannel <= 17;

    public InstrumentEnvelope GetEnvelope(EnvelopeType envType)
    {
        switch (envType)
        {
            case EnvelopeType.ENV_PANNING:
                return PanEnv;
            case EnvelopeType.ENV_PITCH:
                return PitchEnv;
            case EnvelopeType.ENV_VOLUME:
            default:
                return VolEnv;
        }
    }

    public void Sanitize(ModType modType)
    {
        Util.LimitMax(ref nFadeOut, (ushort)32768);
        Util.LimitMax(ref nGlobalVol, (ushort)64);
        Util.LimitMax(ref nPan, (ushort)256);
        Util.LimitMax(ref wMidiBank, (ushort)16384);
        Util.LimitMax(ref nMidiProgram, (byte)128);
        Util.LimitMax(ref nMidiChannel, (byte)17);

        if (nNNA > NewNoteAction.NoteFade) nNNA = NewNoteAction.NoteCut;
        if (nDCT > DuplicateCheckType.Plugin) nDCT = DuplicateCheckType.None;
        if (nDNA > DuplicateNoteAction.NoteFade) nDNA = DuplicateNoteAction.NoteCut;

        Util.LimitMax(ref nPanSwing, (byte)64);
        Util.LimitMax(ref nVolSwing, (byte)100);
        nPPS = (sbyte)Util.Clip(nPPS, -32, 32);
        Util.LimitMax(ref nCutSwing, (byte)64);
        Util.LimitMax(ref nResSwing, (byte)64);

        byte range = modType == ModType.AMS ? byte.MaxValue : EnvelopeConstants.ENVELOPE_MAX;
        VolEnv.Sanitize();
        PanEnv.Sanitize();
        PitchEnv.Sanitize(range);

        for (int i = 0; i < NoteMap.Length; i++)
        {
            if (NoteMap[i] < ModCommand.NOTE_MIN || NoteMap[i] > ModCommand.NOTE_MAX)
                NoteMap[i] = (byte)(i + ModCommand.NOTE_MIN);
        }

        if (!Resampling.IsKnownMode((int)resampling))
            resampling = ResamplingMode.SRCMODE_DEFAULT;

        if (nMixPlug > SndDefs.MAX_MIXPLUGINS)
            nMixPlug = 0;
    }

    public HashSet<ushort> GetSamples()
    {
        var result = new HashSet<ushort>();
        foreach (ushort sample in Keyboard)
        {
            if (sample != 0)
                result.Add(sample);
        }
        return result;
    }
}
