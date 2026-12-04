// Port of the CSoundFile data model from soundlib/Sndfile.h
// (OpenMPT 0.9.0-pre.13, commit 8647d88). Playback methods are added milestone
// by milestone. BSD-3-Clause; see LICENSE-OPENMPT.

using System;
using System.Collections.Generic;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    public ModType m_nType = ModType.None;
    public ushort m_nChannels;
    public string m_songName = string.Empty;
    public string m_songArtist = string.Empty;

    /// <summary>1-based sample slots; index 0 is unused.</summary>
    public List<ModSample> Samples = new List<ModSample>();

    /// <summary>1-based sample display names; index 0 is unused.</summary>
    public List<string> SampleNames = new List<string>();

    /// <summary>1-based instrument slots; index 0 is unused.</summary>
    public List<ModInstrument> Instruments = new List<ModInstrument>();

    public List<ModChannelSettings> ChnSettings = new List<ModChannelSettings>();

    public ModSequenceSet Order = new ModSequenceSet();
    public List<Pattern> Patterns = new List<Pattern>();

    public SongFlags m_SongFlags;

    public bool[] m_playBehaviour = new bool[(int)PlayBehaviour.kMaxPlayBehaviours];

    public uint m_nSamplePreAmp = 48;
    public uint m_nDefaultSpeed = 6;
    public Tempo m_nDefaultTempo = new Tempo(125, 0);
    public uint m_nDefaultGlobalVolume = 128;
    public uint m_nMinPeriod = 16;
    public uint m_nMaxPeriod = 32767;

    // Tempo mode and time signature (IT/MPTM/xmEx extended song properties).
    public TempoMode m_nTempoMode = TempoMode.Classic;
    public uint m_nDefaultRowsPerBeat;
    public uint m_nDefaultRowsPerMeasure;
    public TempoSwing m_tempoSwing = new TempoSwing();

    public ushort m_nMaxSample;
    public ushort m_nMaxPattern;
    public ushort m_nInstruments;

    public bool m_bIsRendering;

    public CSoundFile()
    {
        Samples.Add(new ModSample());
        SampleNames.Add(string.Empty);
        Instruments.Add(new ModInstrument());
    }

    public new ModType GetType() => m_nType;
    public ushort GetNumChannels() => m_nChannels;

    public void ResizeChannels(ushort count)
    {
        m_nChannels = count;
        while (ChnSettings.Count < count)
            ChnSettings.Add(new ModChannelSettings());
        if (ChnSettings.Count > count)
            ChnSettings.RemoveRange(count, ChnSettings.Count - count);
    }

    public void EnsureSampleSlots(int count)
    {
        while (Samples.Count <= count)
            Samples.Add(new ModSample());
        while (SampleNames.Count <= count)
            SampleNames.Add(string.Empty);
    }

    public void EnsureInstrumentSlots(int count)
    {
        while (Instruments.Count <= count)
            Instruments.Add(new ModInstrument());
    }

    public Pattern InsertPattern(ushort index, uint rows)
    {
        while (Patterns.Count <= index)
            Patterns.Add(new Pattern(GetNumChannels()));
        var pattern = Patterns[index];
        pattern.Channels = GetNumChannels();
        pattern.AllocatePattern(rows);
        if (m_nMaxPattern < index + 1)
            m_nMaxPattern = (ushort)(index + 1);
        return pattern;
    }
    public ushort GetNumSamples() => m_nMaxSample;
    public ushort GetNumInstruments() => m_nInstruments;
    public int GetNumPatterns() => m_nMaxPattern;

    public static bool SupportsOPL(ModType type) => ModFormat.SupportsOPL(type);
    public bool SupportsOPL() => SupportsOPL(m_nType);

    public static bool UseFinetuneAndTranspose(ModType type) => ModFormat.UseFinetuneAndTranspose(type);
    public bool UseFinetuneAndTranspose() => UseFinetuneAndTranspose(m_nType);

    public bool IsFirstTick() => true; // PlayState arrives with the player milestone.

    public bool m_playBehaviourGet(PlayBehaviour behaviour) => m_playBehaviour[(int)behaviour];

    public void m_playBehaviourSet(PlayBehaviour behaviour, bool value = true)
    {
        m_playBehaviour[(int)behaviour] = value;
    }

    public void m_playBehaviourReset(PlayBehaviour behaviour)
    {
        m_playBehaviour[(int)behaviour] = false;
    }
}
