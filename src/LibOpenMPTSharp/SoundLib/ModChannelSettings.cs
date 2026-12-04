// Port of ModChannelSettings from soundlib/ModChannel.h
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

namespace LibOpenMPT.SoundLib;

internal sealed class ModChannelSettings
{
    public ChannelFlags dwFlags;
    public ushort nPan = 128;
    public byte nVolume = 64;
    public byte nMixPlugin;
    public string szName = string.Empty;
}
