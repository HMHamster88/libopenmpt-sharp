// Port of soundlib/Sndmix.cpp envelope processing (volume/panning envelopes,
// instrument fade-out and envelope-position advancement).
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    private static InstrumentEnvelope? GetInstrumentEnvelope(ModInstrument ins, EnvelopeType type) =>
        type switch
        {
            EnvelopeType.ENV_PANNING => ins.PanEnv,
            EnvelopeType.ENV_PITCH => ins.PitchEnv,
            _ => ins.VolEnv,
        };

    private bool IsEnvelopeProcessed(ModChannel chn, EnvelopeType env)
    {
        if (chn.pModInstrument == null)
            return false;

        InstrumentEnvelope insEnv = GetInstrumentEnvelope(chn.pModInstrument, env)!;
        ModChannel.EnvelopeInfo chnEnv = env switch
        {
            EnvelopeType.ENV_PANNING => chn.PanEnv,
            EnvelopeType.ENV_PITCH => chn.PitchEnv,
            _ => chn.VolEnv,
        };
        bool playIfPaused = m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling]
                            || m_playBehaviour[(int)PlayBehaviour.kFT2PanSustainRelease];
        return ((chnEnv.flags & EnvelopeFlags.ENV_ENABLED) != 0
                || ((insEnv.dwFlags & EnvelopeFlags.ENV_ENABLED) != 0 && playIfPaused))
               && insEnv.Count > 0;
    }

    private void ProcessVolumeEnvelope(ModChannel chn, ref int volume)
    {
        if (!IsEnvelopeProcessed(chn, EnvelopeType.ENV_VOLUME))
            return;

        ModInstrument ins = chn.pModInstrument!;
        int envpos = (int)chn.VolEnv.nEnvPosition;
        if (m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling])
        {
            if (envpos == 0)
                return;
            envpos--;
        }
        int envval = ins.VolEnv.GetValueFromPosition(envpos, 256);
        volume = (volume * Util.Clip(envval, 0, 512)) / 256;
    }

    private void ProcessPanningEnvelope(ModChannel chn)
    {
        if (!IsEnvelopeProcessed(chn, EnvelopeType.ENV_PANNING))
            return;

        ModInstrument ins = chn.pModInstrument!;
        int envpos = (int)chn.PanEnv.nEnvPosition;
        if (m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling])
        {
            if (envpos == 0)
                return;
            envpos--;
        }
        int envval = ins.PanEnv.GetValueFromPosition(envpos, 64) - 32;

        int pan = chn.nRealPan;
        if (pan >= 128)
            pan += (envval * (256 - pan)) / 32;
        else
            pan += (envval * pan) / 32;
        chn.nRealPan = Util.Clip(pan, 0, 256);
    }

    private void ProcessInstrumentFade(ModChannel chn, ref int volume)
    {
        if ((chn.dwFlags & ChannelFlags.CHN_NOTEFADE) == 0 || chn.pModInstrument == null)
            return;

        uint fadeout = chn.pModInstrument.nFadeOut;
        if (fadeout != 0)
        {
            chn.nFadeOutVol -= (int)fadeout * 2;
            if (chn.nFadeOutVol < 0)
                chn.nFadeOutVol = 0;
            volume = (volume * chn.nFadeOutVol) / 65536;
        }
        else if (chn.nFadeOutVol == 0)
        {
            volume = 0;
        }
    }

    private void IncrementEnvelopePosition(ModChannel chn, EnvelopeType envType)
    {
        if (chn.pModInstrument == null)
            return;

        ModChannel.EnvelopeInfo chnEnv = envType switch
        {
            EnvelopeType.ENV_PANNING => chn.PanEnv,
            EnvelopeType.ENV_PITCH => chn.PitchEnv,
            _ => chn.VolEnv,
        };
        if ((chnEnv.flags & EnvelopeFlags.ENV_ENABLED) == 0)
            return;

        InstrumentEnvelope insEnv = GetInstrumentEnvelope(chn.pModInstrument, envType)!;
        if (insEnv.Count == 0)
            return;

        uint position = chnEnv.nEnvPosition + (m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling] ? 0u : 1u);
        bool endReached = false;
        bool keyOff = (chn.dwFlags & ChannelFlags.CHN_KEYOFF) != 0;

        if (m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling])
        {
            // IT envelope processing.
            uint start, end;
            bool oldKeyOff = (chn.dwOldFlags & ChannelFlags.CHN_KEYOFF) != 0;
            if ((insEnv.dwFlags & EnvelopeFlags.ENV_SUSTAIN) != 0 && !oldKeyOff)
            {
                start = insEnv[insEnv.nSustainStart].tick;
                end = insEnv[insEnv.nSustainEnd].tick + 1u;
            }
            else if ((insEnv.dwFlags & EnvelopeFlags.ENV_LOOP) != 0)
            {
                start = insEnv[insEnv.nLoopStart].tick;
                end = insEnv[insEnv.nLoopEnd].tick + 1u;
            }
            else
            {
                start = end = insEnv[insEnv.Count - 1].tick;
                if (position > end)
                    endReached = true;
            }
            if (position >= end)
                position = start;
        }
        else
        {
            // FT2-style envelope processing.
            if ((insEnv.dwFlags & EnvelopeFlags.ENV_LOOP) != 0)
            {
                uint end = insEnv[insEnv.nLoopEnd].tick;
                bool escapeLoop = insEnv.nLoopEnd == insEnv.nSustainEnd
                                  && (insEnv.dwFlags & EnvelopeFlags.ENV_SUSTAIN) != 0
                                  && keyOff
                                  && m_playBehaviour[(int)PlayBehaviour.kFT2EnvelopeEscape];
                if (position == end && !escapeLoop)
                    position = insEnv[insEnv.nLoopStart].tick;
            }

            if ((insEnv.dwFlags & EnvelopeFlags.ENV_SUSTAIN) != 0 && !keyOff)
            {
                if (position == insEnv[insEnv.nSustainEnd].tick + 1u)
                {
                    position = insEnv[insEnv.nSustainStart].tick;
                    if (m_playBehaviour[(int)PlayBehaviour.kFT2PanSustainRelease]
                        && envType == EnvelopeType.ENV_PANNING)
                    {
                        chnEnv.flags &= ~EnvelopeFlags.ENV_ENABLED;
                    }
                }
            }
            else if (position > insEnv[insEnv.Count - 1].tick)
            {
                position = insEnv[insEnv.Count - 1].tick;
                endReached = true;
            }
        }

        if (envType == EnvelopeType.ENV_VOLUME && endReached)
        {
            if (keyOff && GetType() != ModType.MDL)
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;

            if (insEnv[insEnv.Count - 1].value == 0
                && ((GetType() & (ModType.IT | ModType.MPT)) != 0 || chn.nMasterChn > 0))
            {
                chn.dwFlags |= ChannelFlags.CHN_NOTEFADE;
                chn.nFadeOutVol = 0;
                chn.nRealVolume = 0;
                chn.nCalcVolume = 0;
            }
        }

        chnEnv.nEnvPosition = position + (m_playBehaviour[(int)PlayBehaviour.kITEnvelopePositionHandling] ? 1u : 0u);
    }

    private void IncrementEnvelopePositions(ModChannel chn)
    {
        IncrementEnvelopePosition(chn, EnvelopeType.ENV_VOLUME);
        IncrementEnvelopePosition(chn, EnvelopeType.ENV_PANNING);
        IncrementEnvelopePosition(chn, EnvelopeType.ENV_PITCH);
    }

    private void ResetEnvelopes(ModChannel chn)
    {
        if (chn.pModInstrument == null)
            return;
        chn.VolEnv.flags = chn.pModInstrument.VolEnv.dwFlags;
        chn.PanEnv.flags = chn.pModInstrument.PanEnv.dwFlags;
        chn.PitchEnv.flags = chn.pModInstrument.PitchEnv.dwFlags;
        chn.VolEnv.Reset();
        chn.PanEnv.Reset();
        chn.PitchEnv.Reset();
    }
}
