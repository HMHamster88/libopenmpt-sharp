// Port of soundlib/Snd_flt.cpp and the resonant filter stage from IntMixer.h
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed partial class CSoundFile
{
    private const int MixingFilterPrecision = 24;
    private const int MixingFilterPreamp = 256;
    private const int MixingFilterClip = 32768 * 2 * MixingFilterPreamp;

    /// <summary>IT cutoff parameter (0..127) to frequency in Hz.</summary>
    public float CutOffToFrequency(uint cutOff, int envModifier)
    {
        float computedCutoff = cutOff * (envModifier + 256);
        float frequency = 110.0f * MathF.Pow(2.0f,
            0.25f + computedCutoff / ((m_SongFlags & SongFlags.SONG_EXFILTERRANGE) != 0 ? 20.0f * 512.0f : 24.0f * 512.0f));
        frequency = Math.Clamp(frequency, 120.0f, 20000.0f);
        frequency = Math.Min(frequency, m_MixerSettings.gdwMixingFreq * 0.5f);
        return frequency;
    }

    public byte FrequencyToCutOff(double frequency)
    {
        double cutoff = (Math.Log(frequency) - 4.8737671609324025)
                        * ((m_SongFlags & SongFlags.SONG_EXFILTERRANGE) != 0 ? 20.0 / Math.Log(2.0) : 24.0 / Math.Log(2.0));
        cutoff = Math.Clamp(cutoff, 0.0, 127.0);
        return (byte)Util.SaturateRound(cutoff);
    }

    /// <summary>
    /// Recomputes the two-pole resonant filter coefficients for a channel.
    /// Returns the computed cutoff in [0, 254], or -1 if the filter is off.
    /// </summary>
    public int SetupChannelFilter(ModChannel chn, bool reset, int envModifier = 256)
    {
        int cutoff = chn.nCutOff + chn.nCutSwing;
        int resonance = (chn.nResonance & 0x7F) + chn.nResSwing;
        cutoff = Util.Clip(cutoff, 0, 127);
        resonance = Util.Clip(resonance, 0, 127);

        if (!m_playBehaviour[(int)PlayBehaviour.kMPTOldSwingBehaviour])
        {
            chn.nCutOff = (byte)cutoff;
            chn.nCutSwing = 0;
            chn.nResonance = (byte)resonance;
            chn.nResSwing = 0;
        }

        int computedCutoff = cutoff * (envModifier + 256) / 256;

        bool itFilter = m_playBehaviour[(int)PlayBehaviour.kITFilterBehaviour];
        if (itFilter && resonance == 0 && computedCutoff >= 254)
        {
            // Z7F next to a note disables the filter.
            if (chn.triggerNote)
                chn.dwFlags &= ~ChannelFlags.CHN_FILTER;
            return -1;
        }

        chn.dwFlags |= ChannelFlags.CHN_FILTER;

        float dmpfac = MathF.Pow(10.0f, -resonance * ((24.0f / 128.0f) / 20.0f));
        float fc = CutOffToFrequency((uint)cutoff, envModifier) * (2.0f * MathF.PI);
        float d, e;
        if (itFilter && (m_SongFlags & SongFlags.SONG_EXFILTERRANGE) == 0)
        {
            float r = m_MixerSettings.gdwMixingFreq / fc;
            d = dmpfac * r + dmpfac - 1.0f;
            e = r * r;
        }
        else
        {
            float r = fc / m_MixerSettings.gdwMixingFreq;
            d = (1.0f - 2.0f * dmpfac) * r;
            d = Math.Min(d, 2.0f);
            d = (2.0f * dmpfac - d) / r;
            e = 1.0f / (r * r);
        }

        float fg = 1.0f / (1.0f + d + e);
        float fb0 = (d + e + e) / (1.0f + d + e);
        float fb1 = -e / (1.0f + d + e);

        int ConvertFilter(float x) => Util.SaturateRound((double)x * (1 << MixingFilterPrecision));

        if (chn.nFilterMode == FilterMode.HighPass)
        {
            chn.nFilter_A0 = ConvertFilter(1.0f - fg);
            chn.nFilter_B0 = ConvertFilter(fb0);
            chn.nFilter_B1 = ConvertFilter(fb1);
            chn.nFilter_HP = -1;
        }
        else
        {
            chn.nFilter_A0 = ConvertFilter(fg);
            chn.nFilter_B0 = ConvertFilter(fb0);
            chn.nFilter_B1 = ConvertFilter(fb1);
            if (chn.nFilter_A0 == 0)
                chn.nFilter_A0 = 1;
            chn.nFilter_HP = 0;
        }

        if (reset)
        {
            chn.nFilter_Y0[0] = chn.nFilter_Y0[1] = 0;
            chn.nFilter_Y1[0] = chn.nFilter_Y1[1] = 0;
        }

        return computedCutoff;
    }

    private static int ClipFilter(int value)
    {
        if (value < -MixingFilterClip)
            return -MixingFilterClip;
        if (value >= MixingFilterClip)
            return MixingFilterClip - 1;
        return value;
    }

    private static int ApplyResonantFilter(ModChannel chn, int sample, int side)
    {
        long inputAmp = (long)sample * MixingFilterPreamp;
        long y0 = chn.nFilter_Y0[side];
        long y1 = chn.nFilter_Y1[side];
        long result = (inputAmp * chn.nFilter_A0
                       + (long)ClipFilter((int)y0) * chn.nFilter_B0
                       + (long)ClipFilter((int)y1) * chn.nFilter_B1
                       + (1L << (MixingFilterPrecision - 1))) >> MixingFilterPrecision;

        chn.nFilter_Y1[side] = (int)y0;
        chn.nFilter_Y0[side] = (int)(result - (inputAmp & chn.nFilter_HP));
        return (int)(result / MixingFilterPreamp);
    }
}
