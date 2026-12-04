// Port of format helpers from soundlib/Sndfile.h (OpenMPT 0.9.0-pre.13,
// commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

namespace LibOpenMPT.SoundLib;

internal static class ModFormat
{
    public static bool SupportsOPL(ModType type) => (type & (ModType.S3M | ModType.MPT)) != 0;

    public static bool UseFinetuneAndTranspose(ModType type) =>
        (type & (ModType.AMF0 | ModType.DIGI | ModType.MED | ModType.MOD | ModType.MTM | ModType.OKT | ModType.SFX | ModType.STP | ModType.XM)) != 0;

    public static bool UseCombinedPortamentoCommands(ModType type) =>
        (type & (ModType.MOD | ModType.XM | ModType.MT2 | ModType.MED | ModType.AMF0 | ModType.DIGI | ModType.STP | ModType.DTM)) == 0;

    public static bool UseITEffectLimits(ModType type) => (type & (ModType.IT | ModType.MPT)) != 0;
}
