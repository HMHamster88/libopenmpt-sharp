// Port of the FPInt / TEMPO type from soundlib/Snd_defs.h
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

/// <summary>
/// Fixed-point integer with a decimal (not binary) fraction, matching
/// <c>FPInt&lt;10000, uint32&gt;</c>. Used for fractional tempo values.
/// </summary>
internal struct Tempo : IEquatable<Tempo>
{
    public const uint FractFact = 10000;

    private uint _v;

    public Tempo(uint raw)
    {
        _v = raw;
    }

    public Tempo(uint intPart, uint fractPart)
    {
        _v = unchecked(intPart * FractFact + fractPart % FractFact);
    }

    public Tempo(double value)
    {
        _v = Util.SaturateRoundUInt(value * FractFact);
    }

    public static Tempo FromRaw(uint raw) => new Tempo(raw);

    public uint GetRaw() => _v;
    public uint GetInt() => _v / FractFact;
    public uint GetFract() => _v % FractFact;
    public double ToDouble() => _v / (double)FractFact;

    public static Tempo operator +(Tempo a, Tempo b) => new Tempo(unchecked(a._v + b._v));
    public static Tempo operator -(Tempo a, Tempo b) => new Tempo(unchecked(a._v - b._v));

    public static bool operator ==(Tempo a, Tempo b) => a._v == b._v;
    public static bool operator !=(Tempo a, Tempo b) => a._v != b._v;
    public static bool operator <=(Tempo a, Tempo b) => a._v <= b._v;
    public static bool operator >=(Tempo a, Tempo b) => a._v >= b._v;
    public static bool operator <(Tempo a, Tempo b) => a._v < b._v;
    public static bool operator >(Tempo a, Tempo b) => a._v > b._v;

    public bool Equals(Tempo other) => _v == other._v;
    public override bool Equals(object? obj) => obj is Tempo other && Equals(other);
    public override int GetHashCode() => _v.GetHashCode();
    public override string ToString() => ToDouble().ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>12-byte AdLib/OPL patch. OPL playback itself is deferred.</summary>
internal struct OplPatch
{
    public byte[] Data;

    public OplPatch(byte[] data)
    {
        Data = data ?? new byte[12];
        if (Data.Length != 12)
            throw new ArgumentException("OPL patch must be 12 bytes", nameof(data));
    }

    public static OplPatch Empty => new OplPatch(new byte[12]);
}

internal enum PlugVelocityHandling : byte
{
    PLUGIN_VELOCITYHANDLING_CHANNEL = 0,
    PLUGIN_VELOCITYHANDLING_VOLUME,
}

internal enum PlugVolumeHandling : byte
{
    PLUGIN_VOLUMEHANDLING_MIDI = 0,
    PLUGIN_VOLUMEHANDLING_DRYWET,
    PLUGIN_VOLUMEHANDLING_IGNORE,
    PLUGIN_VOLUMEHANDLING_CUSTOM,
    PLUGIN_VOLUMEHANDLING_MAX,
}

internal enum MidiChannel : byte
{
    MidiNoChannel = 0,
    MidiFirstChannel = 1,
    MidiLastChannel = 16,
    MidiMappedChannel = 17,
}
