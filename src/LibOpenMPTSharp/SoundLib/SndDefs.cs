// Port of soundlib/Snd_defs.h (OpenMPT 0.9.0-pre.13, commit 8647d88).
// BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal static class SndDefs
{
    public static readonly ChannelFlags CHN_SAMPLEFLAGS =
        ChannelFlags.CHN_16BIT | ChannelFlags.CHN_LOOP | ChannelFlags.CHN_PINGPONGLOOP
        | ChannelFlags.CHN_SUSTAINLOOP | ChannelFlags.CHN_PINGPONGSUSTAIN | ChannelFlags.CHN_PANNING
        | ChannelFlags.CHN_STEREO | ChannelFlags.CHN_PINGPONGFLAG | ChannelFlags.CHN_REVERSE
        | ChannelFlags.CHN_SURROUND | ChannelFlags.CHN_ADLIB;

    public static readonly ChannelFlags CHN_CHANNELFLAGS = ~CHN_SAMPLEFLAGS | ChannelFlags.CHN_SURROUND;

    public const uint ROWINDEX_INVALID = uint.MaxValue;
    public const ushort CHANNELINDEX_INVALID = ushort.MaxValue;
    public const ushort ORDERINDEX_INVALID = ushort.MaxValue;
    public const ushort ORDERINDEX_MAX = ushort.MaxValue - 1;
    public const ushort PATTERNINDEX_INVALID = ushort.MaxValue;
    public const ushort PATTERNINDEX_SKIP = ushort.MaxValue - 1;
    public const byte PLUGINDEX_INVALID = byte.MaxValue;
    public const ushort SAMPLEINDEX_INVALID = ushort.MaxValue;
    public const ushort INSTRUMENTINDEX_INVALID = ushort.MaxValue;
    public const byte SEQUENCEINDEX_INVALID = byte.MaxValue;

    public const uint MAX_SAMPLE_LENGTH = 0x10000000;

    public const uint MAX_ROWS_PER_MEASURE = 65536;
    public const uint MAX_ROWS_PER_BEAT = 65536;
    public const uint DEFAULT_ROWS_PER_BEAT = 4;
    public const uint DEFAULT_ROWS_PER_MEASURE = 16;

    public const uint MAX_PATTERN_ROWS = 4096;
    public const ushort MAX_ORDERS = ORDERINDEX_MAX + 1;
    public const ushort MAX_PATTERNS = 4000;
    public const ushort MAX_SAMPLES = 4000;
    public const ushort MAX_INSTRUMENTS = 256;
    public const byte MAX_MIXPLUGINS = 250;
    public const byte MAX_SEQUENCES = 50;
    public const ushort MAX_BASECHANNELS = 192;
    public const ushort MAX_CHANNELS = 256;

    public const int FREQ_FRACBITS = 4;

    public const int MAX_SAMPLENAME = 32;
    public const int MAX_SAMPLEFILENAME = 22;
    public const int MAX_INSTRUMENTNAME = 32;
    public const int MAX_INSTRUMENTFILENAME = 32;
    public const int MAX_PATTERNNAME = 32;
    public const int MAX_CHANNELNAME = 20;

    public const uint MAX_GLOBAL_VOLUME = 256;
    public const uint MAX_PREAMP = 2000;
}

[Flags]
internal enum ModType : uint
{
    None = 0x00,
    MOD = 0x01,
    S3M = 0x02,
    XM = 0x04,
    MED = 0x08,
    MTM = 0x10,
    IT = 0x20,
    _669 = 0x40,
    ULT = 0x80,
    STM = 0x100,
    FAR = 0x200,
    DTM = 0x400,
    AMF = 0x800,
    AMS = 0x1000,
    DSM = 0x2000,
    MDL = 0x4000,
    OKT = 0x8000,
    MID = 0x10000,
    DMF = 0x20000,
    PTM = 0x40000,
    DBM = 0x80000,
    MT2 = 0x100000,
    AMF0 = 0x200000,
    PSM = 0x400000,
    J2B = 0x800000,
    MPT = 0x1000000,
    IMF = 0x2000000,
    DIGI = 0x4000000,
    STP = 0x8000000,
    PLM = 0x10000000,
    SFX = 0x20000000,
    MOD_PC = MOD | XM,
}

internal enum ModContainerType
{
    None,
    UMX,
    XPK,
    PP20,
    MMCMP,
    WAV,
    UAX,
    Generic,
}

internal enum AutoSlideCommand
{
    TonePortamento,
    TonePortamentoWithDuration,
    PortamentoUp,
    PortamentoDown,
    FinePortamentoUp,
    FinePortamentoDown,
    PortamentoFC,
    FineVolumeSlideUp,
    FineVolumeSlideDown,
    VolumeDownETX,
    VolumeSlideSTK,
    VolumeDownWithDuration,
    GlobalVolumeSlide,
    Vibrato,
    Tremolo,
    NumCommands,
}

[Flags]
internal enum ChannelFlags : uint
{
    CHN_16BIT = 0x01,
    CHN_LOOP = 0x02,
    CHN_PINGPONGLOOP = 0x04,
    CHN_SUSTAINLOOP = 0x08,
    CHN_PINGPONGSUSTAIN = 0x10,
    CHN_PANNING = 0x20,
    CHN_STEREO = 0x40,
    CHN_REVERSE = 0x80,
    CHN_SURROUND = 0x100,
    CHN_ADLIB = 0x200,

    CHN_PINGPONGFLAG = 0x80,
    CHN_MUTE = 0x400,
    CHN_KEYOFF = 0x800,
    CHN_NOTEFADE = 0x1000,
    CHN_WRAPPED_LOOP = 0x2000,
    CHN_AMIGAFILTER = 0x4000,
    CHN_FILTER = 0x8000,
    CHN_VOLUMERAMP = 0x10000,
    CHN_VIBRATO = 0x20000,
    CHN_TREMOLO = 0x40000,
    CHN_PORTAMENTO = 0x80000,
    CHN_GLISSANDO = 0x100000,
    CHN_FASTVOLRAMP = 0x200000,
    CHN_EXTRALOUD = 0x400000,
    CHN_REVERB = 0x800000,
    CHN_NOREVERB = 0x1000000,
    CHN_NOFX = 0x2000000,
    CHN_SYNCMUTE = 0x4000000,

    SMP_MODIFIED = 0x2000,
    SMP_KEEPONDISK = 0x4000,
    SMP_NODEFAULTVOLUME = 0x8000,
}

[Flags]
internal enum SampleFlags : ushort
{
    CHN_16BIT = 0x01,
    CHN_LOOP = 0x02,
    CHN_PINGPONGLOOP = 0x04,
    CHN_SUSTAINLOOP = 0x08,
    CHN_PINGPONGSUSTAIN = 0x10,
    CHN_PANNING = 0x20,
    CHN_STEREO = 0x40,
    CHN_PINGPONGFLAG = 0x80,
    CHN_REVERSE = 0x80,
    CHN_SURROUND = 0x100,
    CHN_ADLIB = 0x200,
    SMP_MODIFIED = 0x2000,
    SMP_KEEPONDISK = 0x4000,
    SMP_NODEFAULTVOLUME = 0x8000,
}

[Flags]
internal enum EnvelopeFlags : byte
{
    ENV_ENABLED = 0x01,
    ENV_LOOP = 0x02,
    ENV_SUSTAIN = 0x04,
    ENV_CARRY = 0x08,
    ENV_FILTER = 0x10,
}

internal static class EnvelopeConstants
{
    public const byte ENVELOPE_MIN = 0;
    public const byte ENVELOPE_MID = 32;
    public const byte ENVELOPE_MAX = 64;
    public const byte MAX_ENVPOINTS = 240;
    public const byte ENV_RELEASE_NODE_UNSET = 0xFF;
    public const int NOT_YET_RELEASED = -1;
}

[Flags]
internal enum InstrumentFlags : byte
{
    INS_SETPANNING = 0x01,
    INS_MUTE = 0x02,
}

internal enum EnvelopeType : byte
{
    ENV_VOLUME = 0,
    ENV_PANNING,
    ENV_PITCH,
    ENV_MAXTYPES,
}

internal enum FilterMode : byte
{
    Unchanged = 0xFF,
    LowPass = 0,
    HighPass = 1,
}

internal enum NewNoteAction : byte
{
    NoteCut = 0,
    Continue = 1,
    NoteOff = 2,
    NoteFade = 3,
}

internal enum DuplicateCheckType : byte
{
    None = 0,
    Note = 1,
    Sample = 2,
    Instrument = 3,
    Plugin = 4,
}

internal enum DuplicateNoteAction : byte
{
    NoteCut = 0,
    NoteOff = 1,
    NoteFade = 2,
}

[Flags]
internal enum PlayFlags : ushort
{
    SONG_PATTERNLOOP = 0x01,
    SONG_STEP = 0x02,
    SONG_PAUSED = 0x04,
    SONG_FADINGSONG = 0x08,
    SONG_ENDREACHED = 0x10,
    SONG_FIRSTTICK = 0x20,
    SONG_MPTFILTERMODE = 0x40,
    SONG_SURROUNDPAN = 0x80,
    SONG_POSJUMP = 0x100,
    SONG_BREAKTOROW = 0x200,
    SONG_POSITIONCHANGED = 0x400,
}

[Flags]
internal enum SongFlags : uint
{
    SONG_FASTPORTAS = 0x01,
    SONG_FASTVOLSLIDES = 0x02,
    SONG_ITOLDEFFECTS = 0x04,
    SONG_ITCOMPATGXX = 0x08,
    SONG_LINEARSLIDES = 0x10,
    SONG_EXFILTERRANGE = 0x20,
    SONG_AMIGALIMITS = 0x40,
    SONG_S3MOLDVIBRATO = 0x80,
    SONG_PT_MODE = 0x100,
    SONG_ISAMIGA = 0x200,
    SONG_IMPORTED = 0x400,
    SONG_PLAYALLSONGS = 0x800,
    SONG_AUTO_TONEPORTA = 0x1000,
    SONG_AUTO_TONEPORTA_CONT = 0x2000,
    SONG_AUTO_GLOBALVOL = 0x4000,
    SONG_AUTO_VIBRATO = 0x8000,
    SONG_AUTO_TREMOLO = 0x18000,
    SONG_AUTO_VOLSLIDE_STK = 0x20000,
    SONG_FORMAT_NO_VOLCOL = 0x40000,
}

internal enum OrderTransitionMode : byte
{
    AtPatternEnd,
    AtMeasureEnd,
    AtBeatEnd,
    AtRowEnd,
}

internal enum ResamplingMode : byte
{
    SRCMODE_NEAREST = 0,
    SRCMODE_LINEAR = 1,
    SRCMODE_CUBIC = 2,
    SRCMODE_SINC8 = 4,
    SRCMODE_SINC8LP = 3,
    SRCMODE_DEFAULT = 5,
    SRCMODE_AMIGA = 0xFF,
}

internal static class Resampling
{
    public static readonly ResamplingMode[] AllModes =
    {
        ResamplingMode.SRCMODE_NEAREST,
        ResamplingMode.SRCMODE_LINEAR,
        ResamplingMode.SRCMODE_CUBIC,
        ResamplingMode.SRCMODE_SINC8,
        ResamplingMode.SRCMODE_SINC8LP,
    };

    public static readonly ResamplingMode[] AllModesWithDefault =
    {
        ResamplingMode.SRCMODE_NEAREST,
        ResamplingMode.SRCMODE_LINEAR,
        ResamplingMode.SRCMODE_CUBIC,
        ResamplingMode.SRCMODE_SINC8,
        ResamplingMode.SRCMODE_SINC8LP,
        ResamplingMode.SRCMODE_DEFAULT,
    };

    public static ResamplingMode Default => ResamplingMode.SRCMODE_SINC8LP;

    public static bool IsKnownMode(int mode) => mode >= 0 && mode < (int)ResamplingMode.SRCMODE_DEFAULT;

    public static ResamplingMode ToKnownMode(int mode) =>
        IsKnownMode(mode)
            ? (ResamplingMode)mode
            : mode == (int)ResamplingMode.SRCMODE_AMIGA ? ResamplingMode.SRCMODE_LINEAR : Default;

    public static int Length(ResamplingMode mode) => mode switch
    {
        ResamplingMode.SRCMODE_NEAREST => 1,
        ResamplingMode.SRCMODE_LINEAR => 2,
        ResamplingMode.SRCMODE_CUBIC => 4,
        ResamplingMode.SRCMODE_SINC8 => 8,
        ResamplingMode.SRCMODE_SINC8LP => 8,
        _ => 0,
    };

    public static bool HasAA(ResamplingMode mode) => mode == ResamplingMode.SRCMODE_SINC8LP;

    public static ResamplingMode AddAA(ResamplingMode mode) =>
        mode == ResamplingMode.SRCMODE_SINC8 ? ResamplingMode.SRCMODE_SINC8LP : mode;

    public static ResamplingMode RemoveAA(ResamplingMode mode) =>
        mode == ResamplingMode.SRCMODE_SINC8LP ? ResamplingMode.SRCMODE_SINC8 : mode;
}

internal enum VibratoType : byte
{
    VIB_SINE = 0,
    VIB_SQUARE,
    VIB_RAMP_UP,
    VIB_RAMP_DOWN,
    VIB_RANDOM,
}

// Port of enum PlayBehaviour. Order is part of the file format contract.
internal enum PlayBehaviour
{
    MSF_COMPATIBLE_PLAY,
    kMPTOldSwingBehaviour,
    kMIDICCBugEmulation,
    kOldMIDIPitchBends,
    kFT2VolumeRamping,
    kMODVBlankTiming,
    kSlidesAtSpeed1,
    kPeriodsAreHertz,
    kTempoClamp,
    kPerChannelGlobalVolSlide,
    kPanOverride,

    kITInstrWithoutNote,
    kITVolColFinePortamento,
    kITArpeggio,
    kITOutOfRangeDelay,
    kITPortaMemoryShare,
    kITPatternLoopTargetReset,
    kITFT2PatternLoop,
    kITPingPongNoReset,
    kITEnvelopeReset,
    kITClearOldNoteAfterCut,
    kITVibratoTremoloPanbrello,
    kITTremor,
    kITRetrigger,
    kITMultiSampleBehaviour,
    kITPortaTargetReached,
    kITPatternLoopBreak,
    kITOffset,
    kITSwingBehaviour,
    kITNNAReset,
    kITSCxStopsSample,
    kITEnvelopePositionHandling,
    kITPortamentoInstrument,
    kITPingPongMode,
    kITRealNoteMapping,
    kITHighOffsetNoRetrig,
    kITFilterBehaviour,
    kITNoSurroundPan,
    kITShortSampleRetrig,
    kITPortaNoNote,
    kITFT2DontResetNoteOffOnPorta,
    kITVolColMemory,
    kITPortamentoSwapResetsPos,
    kITEmptyNoteMapSlot,
    kITFirstTickHandling,
    kITSampleAndHoldPanbrello,
    kITClearPortaTarget,
    kITPanbrelloHold,
    kITPanningReset,
    kITPatternLoopWithJumpsOld,
    kITInstrWithNoteOff,

    kFT2Arpeggio,
    kFT2Retrigger,
    kFT2VolColVibrato,
    kFT2PortaNoNote,
    kFT2KeyOff,
    kFT2PanSlide,
    kFT2ST3OffsetOutOfRange,
    kFT2RestrictXCommand,
    kFT2RetrigWithNoteDelay,
    kFT2SetPanEnvPos,
    kFT2PortaIgnoreInstr,
    kFT2VolColMemory,
    kFT2LoopE60Restart,
    kFT2ProcessSilentChannels,
    kFT2ReloadSampleSettings,
    kFT2PortaDelay,
    kFT2Transpose,
    kFT2PatternLoopWithJumps,
    kFT2PortaTargetNoReset,
    kFT2EnvelopeEscape,
    kFT2Tremor,
    kFT2OutOfRangeDelay,
    kFT2Periods,
    kFT2PanWithDelayedNoteOff,
    kFT2VolColDelay,
    kFT2FinetunePrecision,

    kST3NoMutedChannels,
    kST3EffectMemory,
    kST3PortaSampleChange,
    kST3VibratoMemory,
    kST3LimitPeriod,
    KST3PortaAfterArpeggio,

    kMODOneShotLoops,
    kMODIgnorePanning,
    kMODSampleSwap,

    kFT2NoteOffFlags,
    kITMultiSampleInstrumentNumber,
    kRowDelayWithNoteDelay,
    kFT2MODTremoloRampWaveform,
    kFT2PortaUpDownMemory,

    kMODOutOfRangeNoteDelay,
    kMODTempoOnSecondTick,

    kFT2PanSustainRelease,
    kLegacyReleaseNode,
    kOPLBeatingOscillators,
    kST3OffsetWithoutInstrument,
    kReleaseNodePastSustainBug,
    kFT2NoteDelayWithoutInstr,
    kOPLFlexibleNoteOff,
    kITInstrWithNoteOffOldEffects,
    kMIDIVolumeOnNoteOffBug,
    kITDoNotOverrideChannelPan,
    kITPatternLoopWithJumps,
    kITDCTBehaviour,
    kOPLwithNNA,
    kST3RetrigAfterNoteCut,
    kST3SampleSwap,
    kOPLRealRetrig,
    kOPLNoResetAtEnvelopeEnd,
    kOPLNoteStopWith0Hz,
    kOPLNoteOffOnNoteChange,
    kFT2PortaResetDirection,
    kApplyUpperPeriodLimit,
    kApplyOffsetWithoutNote,
    kITPitchPanSeparation,
    kImprecisePingPongLoops,
    kPluginIgnoreTonePortamento,
    kST3TonePortaWithAdlibNote,
    kITResetFilterOnPortaSmpChange,
    kITInitialNoteMemory,
    kPluginDefaultProgramAndBank1,
    kITNoSustainOnPortamento,
    kITEmptyNoteMapSlotIgnoreCell,
    kITOffsetWithInstrNumber,
    kContinueSampleWithoutInstr,
    kMIDINotesFromChannelPlugin,
    kITDoublePortamentoSlides,
    kS3MIgnoreCombinedFineSlides,
    kFT2AutoVibratoAbortSweep,
    kLegacyPPQpos,
    kLegacyPluginNNABehaviour,
    kITCarryAfterNoteOff,
    kFT2OffsetMemoryRequiresNote,
    kITNoteCutWithPorta,
    kITVolColNoSlidePropagation,
    kITStoppedFilterEnvAtStart,
    kITCompatGxxCarryPortaWithIns,

    kMaxPlayBehaviours,
}

/// <summary>Port of SamplePosition (Snd_defs.h).</summary>
internal struct SamplePosition
{
    public const uint FractMax = 0xFFFFFFFFu;

    private long _v;

    public SamplePosition(long position)
    {
        _v = position;
    }

    public SamplePosition(int intPart, uint fractPart)
    {
        _v = ((long)intPart << 32) | fractPart;
    }

    public static SamplePosition Ratio(uint dividend, uint divisor) =>
        new SamplePosition(((long)dividend << 32) / divisor);

    public static SamplePosition FromDouble(double pos) =>
        new SamplePosition((long)(pos * 4294967296.0));

    public double ToDouble() => _v / 4294967296.0;

    public long GetRaw() => _v;

    public uint GetUInt() => (uint)((ulong)_v >> 32);

    public int GetInt() => (int)((ulong)_v >> 32);

    public uint GetFract() => (uint)_v;

    public SamplePosition GetInvertedFract() => new SamplePosition(0x100000000L - GetFract());

    public SamplePosition Set(int intPart, uint fractPart = 0)
    {
        _v = ((long)intPart << 32) | fractPart;
        return this;
    }

    public SamplePosition SetInt(int intPart)
    {
        _v = ((long)intPart << 32) | GetFract();
        return this;
    }

    public SamplePosition Negate()
    {
        _v = unchecked(-_v);
        return this;
    }

    public SamplePosition MulDiv(uint mul, uint div)
    {
        _v = unchecked((_v * (long)mul) / (long)div);
        return this;
    }

    public SamplePosition RemoveInt()
    {
        _v &= FractMax;
        return this;
    }

    public bool IsUnity() => _v == 0x100000000L;
    public bool IsZero() => _v == 0;
    public bool IsPositive() => _v > 0;
    public bool IsNegative() => _v < 0;

    public static SamplePosition operator +(SamplePosition a, SamplePosition b) => new SamplePosition(unchecked(a._v + b._v));
    public static SamplePosition operator -(SamplePosition a, SamplePosition b) => new SamplePosition(unchecked(a._v - b._v));
    public static SamplePosition operator -(SamplePosition a) => new SamplePosition(unchecked(-a._v));
    public static bool operator ==(SamplePosition a, SamplePosition b) => a._v == b._v;
    public static bool operator !=(SamplePosition a, SamplePosition b) => a._v != b._v;
    public static bool operator <(SamplePosition a, SamplePosition b) => a._v < b._v;
    public static bool operator >(SamplePosition a, SamplePosition b) => a._v > b._v;
    public static bool operator <=(SamplePosition a, SamplePosition b) => a._v <= b._v;
    public static bool operator >=(SamplePosition a, SamplePosition b) => a._v >= b._v;

    public override bool Equals(object? obj) => obj is SamplePosition other && this == other;
    public override int GetHashCode() => _v.GetHashCode();
    public override string ToString() => ToDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}
