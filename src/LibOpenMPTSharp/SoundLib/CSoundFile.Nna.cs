// Port of the sample-channel subset of CheckNNA / GetNNAChannel / StopOldNNA
// from soundlib/Snd_fx.cpp (OpenMPT 0.9.0-pre.13, commit 8647d88).
// Plugins and OPL are not part of the shipped scope. BSD-3-Clause; see
// LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

public sealed partial class CSoundFile
{
    private const int NnaChannelInvalid = -1;

    private int GetNnaChannel(int sourceChannel)
    {
        // Check for an empty virtual channel.
        for (int i = GetNumChannels(); i < m_PlayState.Chn.Length; i++)
        {
            ModChannel c = m_PlayState.Chn[i];
            if (c.nLength != 0)
                continue;
            return i;
        }

        int vol = 0x800100;
        if (sourceChannel >= 0 && sourceChannel < m_PlayState.Chn.Length)
        {
            ModChannel src = m_PlayState.Chn[sourceChannel];
            if (src.nFadeOutVol == 0 && src.nLength != 0)
                return NnaChannelInvalid;
            vol = (src.nRealVolume << 9) | src.nVolume;
        }

        int result = NnaChannelInvalid;
        uint envpos = 0;
        for (int i = GetNumChannels(); i < m_PlayState.Chn.Length; i++)
        {
            ModChannel c = m_PlayState.Chn[i];
            if (c.nLength != 0 && c.nFadeOutVol == 0)
                return i;

            int v = (c.nRealVolume << 9) | c.nVolume;
            if ((c.dwFlags & ChannelFlags.CHN_LOOP) != 0)
                v /= 2;
            if (c.nLength == 0 && c.nMasterChn != 0)
                v -= (int)Math.Min((uint)c.nnaChannelAge * c.nnaChannelAge, (uint)int.MaxValue / 16) * 16;
            if (v < vol || (v == vol && (c.VolEnv.nEnvPosition > envpos
                                         || (c.VolEnv.flags & EnvelopeFlags.ENV_ENABLED) == 0)))
            {
                envpos = c.VolEnv.nEnvPosition;
                vol = v;
                result = i;
            }
        }
        return result;
    }

    /// <summary>
    /// Applies Duplicate Check Type/Note Action and New Note Action before a new
    /// note is played on a pattern channel. Returns the spawned NNA channel.
    /// </summary>
    private int CheckNna(int channel, byte instr, byte note, bool forceCut = false)
    {
        if (!ModCommand.IsNote(note))
            return NnaChannelInvalid;

        ModChannel srcChn = m_PlayState.Chn[channel];

        // Native "always NNA cut" path: MOD / S3M / XM (and IT songs without
        // instruments) move the old note to a virtual channel and fast-fade it
        // out instead of cutting it abruptly. That crossfade is audible on
        // same-note retriggers and must be reproduced for bit-exact output.
        // Retriggers force this path even in instrument mode (forceCut).
        if ((GetType() & (ModType.IT | ModType.MPT | ModType.MT2)) == 0 || m_nInstruments == 0 || forceCut)
        {
            if ((srcChn.dwFlags & ChannelFlags.CHN_MUTE) != 0)
                return NnaChannelInvalid;
            if (srcChn.nLength == 0 || (srcChn.leftVol | srcChn.rightVol) == 0)
                return NnaChannelInvalid;

            int cutChannel = GetNnaChannel(channel);
            if (cutChannel == NnaChannelInvalid)
                return NnaChannelInvalid;

            ModChannel cutNote = m_PlayState.Chn[cutChannel];
            cutNote.CopyFrom(srcChn);
            // Native ReadNote sets the pending sample swap for the new note
            // before CheckNNA copies the channel, so the cut copy inherits it.
            if (instr != 0)
            {
                ushort swap = 0;
                if (m_nInstruments > 0)
                {
                    int idx = note - ModCommand.NOTE_MIN;
                    if (instr < Instruments.Count && Instruments[instr] != null
                        && idx >= 0 && idx < 120)
                        swap = Instruments[instr].Keyboard[idx];
                }
                else
                {
                    swap = instr;
                }
                if (swap <= GetNumSamples())
                    cutNote.swapSampleIndex = swap;
            }
            cutNote.dwFlags &= ~(ChannelFlags.CHN_VIBRATO | ChannelFlags.CHN_TREMOLO
                                 | ChannelFlags.CHN_MUTE | ChannelFlags.CHN_PORTAMENTO);
            cutNote.nPanbrelloOffset = 0;
            cutNote.nMasterChn = (ushort)(channel + 1);
            cutNote.nCommand = (byte)EffectCommand.CMD_NONE;
            cutNote.rowCommand.Clear();
            // Cut the note: nFadeOutVol = 0 makes the target volume 0, and
            // CHN_FASTVOLRAMP turns the remaining volume into a short ramp.
            cutNote.nFadeOutVol = 0;
            cutNote.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
            cutNote.nnaChannelAge = 0;
            cutNote.nnaGeneration = ++srcChn.nnaGeneration;

            // Stop the source channel; the new note will reuse it.
            srcChn.nLength = 0;
            srcChn.position.Set(0);
            srcChn.nROfs = srcChn.nLOfs = 0;
            srcChn.rightVol = srcChn.leftVol = 0;
            return cutChannel;
        }

        if (instr > m_nInstruments)
            instr = 0;

        ModInstrument? pIns = instr > 0 ? Instruments[instr] : srcChn.pModInstrument;
        ModSample? pSample = srcChn.pModSample;
        byte dnaNote = note;
        if (pIns != null)
        {
            int noteIndex = note - ModCommand.NOTE_MIN;
            if (noteIndex < 0 || noteIndex >= 120)
                return NnaChannelInvalid;

            if (!m_playBehaviour[(int)PlayBehaviour.kITDCTBehaviour]
                || !m_playBehaviour[(int)PlayBehaviour.kITRealNoteMapping])
                dnaNote = pIns.NoteMap[noteIndex];

            ushort smp = pIns.Keyboard[noteIndex];
            if (smp > 0)
                pSample = Samples[smp <= GetNumSamples() ? smp : 0];
            else if (m_playBehaviour[(int)PlayBehaviour.kITEmptyNoteMapSlot])
                return NnaChannelInvalid;
            else
                pSample = Samples.Count > 0 ? Samples[0] : null;
        }

        if ((srcChn.dwFlags & ChannelFlags.CHN_MUTE) != 0)
            return NnaChannelInvalid;

        // Duplicate Note Action on the same pattern channel and its NNA channels.
        for (int i = channel; i < m_PlayState.Chn.Length; i++)
        {
            if (i < GetNumChannels() && i != channel)
                continue;

            ModChannel chn = m_PlayState.Chn[i];
            if (!(chn.nMasterChn == channel + 1 || i == channel) || chn.pModInstrument == null)
                continue;

            bool applyDna = false;
            switch (chn.pModInstrument.nDCT)
            {
                case DuplicateCheckType.Note:
                    if (dnaNote != ModCommand.NOTE_NONE && chn.nNote == dnaNote && pIns == chn.pModInstrument)
                        applyDna = true;
                    break;
                case DuplicateCheckType.Sample:
                    if (pSample != null && pSample == chn.pModSample
                        && (pIns == chn.pModInstrument
                            || !m_playBehaviour[(int)PlayBehaviour.kITDCTBehaviour]))
                        applyDna = true;
                    break;
                case DuplicateCheckType.Instrument:
                    if (pIns == chn.pModInstrument)
                        applyDna = true;
                    break;
            }

            if (!applyDna)
                continue;

            switch (chn.pModInstrument.nDNA)
            {
                case DuplicateNoteAction.NoteCut:
                    KeyOff(chn);
                    chn.nVolume = 0;
                    break;
                case DuplicateNoteAction.NoteOff:
                    KeyOff(chn);
                    break;
                case DuplicateNoteAction.NoteFade:
                    chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
                    break;
            }
            if (chn.nVolume == 0)
            {
                chn.nFadeOutVol = 0;
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
            }
        }

        // New Note Action.
        if (!srcChn.IsSamplePlaying())
            return NnaChannelInvalid;

        int nnaChannel = GetNnaChannel(channel);
        if (nnaChannel == NnaChannelInvalid)
            return NnaChannelInvalid;

        ModChannel nna = m_PlayState.Chn[nnaChannel];
        nna.CopyFrom(srcChn);
        nna.dwFlags &= ~(ChannelFlags.CHN_VIBRATO | ChannelFlags.CHN_TREMOLO
                         | ChannelFlags.CHN_MUTE | ChannelFlags.CHN_PORTAMENTO);
        nna.nPanbrelloOffset = 0;
        nna.nMasterChn = (ushort)(channel < GetNumChannels() ? channel + 1 : 0);
        nna.nCommand = (byte)EffectCommand.CMD_NONE;
        nna.nnaChannelAge = 0;
        nna.nnaGeneration = ++srcChn.nnaGeneration;

        switch (srcChn.nNNA)
        {
            case NewNoteAction.NoteOff:
                KeyOff(nna);
                break;
            case NewNoteAction.NoteCut:
                nna.nFadeOutVol = 0;
                nna.dwFlags |= ChannelFlags.CHN_NOTEFADE;
                break;
            case NewNoteAction.NoteFade:
                nna.dwFlags |= ChannelFlags.CHN_NOTEFADE;
                break;
        }
        if (nna.nVolume == 0)
        {
            nna.nFadeOutVol = 0;
            nna.dwFlags |= ChannelFlags.CHN_NOTEFADE | ChannelFlags.CHN_FASTVOLRAMP;
        }

        // Stop the source channel; the new note will reuse it.
        srcChn.nLength = 0;
        srcChn.position.Set(0);
        srcChn.nROfs = srcChn.nLOfs = 0;

        return nnaChannel;
    }
}
