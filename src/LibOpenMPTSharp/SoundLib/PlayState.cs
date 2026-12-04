// Port of soundlib/PlayState.h (OpenMPT 0.9.0-pre.13, commit 8647d88).
// BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed class PlayState
{
    public const uint TicksRowFinished = uint.MaxValue - 1;

    public uint m_lTotalSampleCount;
    public uint m_nBufferCount;
    public double m_dBufferDiff;
    public uint m_nTickCount = TicksRowFinished;
    public uint m_nPatternDelay;
    public uint m_nFrameDelay;
    public uint m_nSamplesPerTick;
    public uint m_nCurrentRowsPerBeat;
    public uint m_nCurrentRowsPerMeasure;
    public uint m_nMusicSpeed;
    public Tempo m_nMusicTempo;

    public uint m_nRow;
    public uint m_nNextRow;
    public uint m_nextPatStartRow;
    public uint m_breakRow = SndDefs.ROWINDEX_INVALID;
    public uint m_patLoopRow = SndDefs.ROWINDEX_INVALID;
    public ushort m_posJump = SndDefs.ORDERINDEX_INVALID;

    public uint m_nPattern;
    public ushort m_nCurrentOrder;
    public ushort m_nNextOrder;

    public int m_nGlobalVolume = (int)SndDefs.MAX_GLOBAL_VOLUME;
    public int m_nGlobalVolumeDestination;
    public int m_nSamplesToGlobalVolRampDest;
    public int m_lHighResRampingGlobalVolume;
    public int m_nGlobalVolumeRampAmount;
    public PlayFlags m_flags = PlayFlags.SONG_POSITIONCHANGED;

    public ushort[] ChnMix = new ushort[SndDefs.MAX_CHANNELS];
    public ModChannel[] Chn = CreateChannels();

    private static ModChannel[] CreateChannels()
    {
        var channels = new ModChannel[SndDefs.MAX_CHANNELS];
        for (int i = 0; i < channels.Length; i++)
            channels[i] = new ModChannel();
        return channels;
    }

    public uint TicksOnRow() =>
        (m_nMusicSpeed + m_nFrameDelay) * Math.Max(m_nPatternDelay, 1u);

    public bool AtStartOfTick() => m_nBufferCount == m_nSamplesPerTick;

    public void ResetGlobalVolumeRamping()
    {
        const int volumeRampPrecision = 12;
        m_lHighResRampingGlobalVolume = m_nGlobalVolume << volumeRampPrecision;
        m_nGlobalVolumeDestination = m_nGlobalVolume;
        m_nSamplesToGlobalVolRampDest = 0;
        m_nGlobalVolumeRampAmount = 0;
    }
}
