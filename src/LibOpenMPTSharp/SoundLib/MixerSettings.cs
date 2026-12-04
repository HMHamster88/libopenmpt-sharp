// Port of soundlib/MixerSettings.h / .cpp and SoundFilePlayConfig.h
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed class MixerSettings
{
    public const int StereoSeparationScale = 128;

    public int m_nStereoSeparation = 128;
    public uint m_nMaxMixChannels = SndDefs.MAX_CHANNELS;
    public uint DSPMask;
    public uint MixerFlags;
    public uint gdwMixingFreq = 48000;
    public uint gnChannels = 2;
    public uint m_nPreAmp = 128;
    public uint NumInputChannels;
    public int VolumeRampUpMicroseconds = 363;
    public int VolumeRampDownMicroseconds = 952;

    public int GetVolumeRampUpSamples() => Util.MulDivR(VolumeRampUpMicroseconds, (int)gdwMixingFreq, 1000000);
    public int GetVolumeRampDownSamples() => Util.MulDivR(VolumeRampDownMicroseconds, (int)gdwMixingFreq, 1000000);

    public void SetVolumeRampUpMicroseconds(int value) => VolumeRampUpMicroseconds = value;
    public void SetVolumeRampDownMicroseconds(int value) => VolumeRampDownMicroseconds = value;

    public bool IsValid() =>
        gdwMixingFreq > 0
        && (gnChannels == 1 || gnChannels == 2 || gnChannels == 4)
        && (NumInputChannels == 0 || NumInputChannels == 1 || NumInputChannels == 2 || NumInputChannels == 4);
}

internal enum PanningMode
{
    Undetermined,
    SoftPanning,
    NoSoftPanning,
    FT2Panning,
}

internal sealed class SoundFilePlayConfig
{
    public bool UseGlobalPreAmp;
    public bool GlobalVolumeAppliesToMaster;
    public PanningMode PanningMode;
    public float NormalSamplePreAmp;
    public int ExtraSampleAttenuation;

    public SoundFilePlayConfig()
    {
        // MixLevels::Compatible
        UseGlobalPreAmp = false;
        GlobalVolumeAppliesToMaster = true;
        PanningMode = PanningMode.NoSoftPanning;
        NormalSamplePreAmp = 256.0f;
        ExtraSampleAttenuation = 1;
    }
}
