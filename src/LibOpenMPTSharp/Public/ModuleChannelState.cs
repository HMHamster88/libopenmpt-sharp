using System;

namespace LibOpenMPT;

/// <summary>
/// A snapshot of one pattern channel's playback state, for transport/UI use.
/// </summary>
public readonly struct ModuleChannelState
{
    /// <summary>Initializes a channel-state snapshot.</summary>
    public ModuleChannelState(
        int note,
        int instrument,
        int period,
        int volume,
        int pan,
        bool active,
        long position,
        int effectivePeriod,
        int sampleNumber,
        bool muted)
    {
        Note = note;
        Instrument = instrument;
        Period = period;
        Volume = volume;
        Pan = pan;
        Active = active;
        Position = position;
        EffectivePeriod = effectivePeriod;
        SampleNumber = sampleNumber;
        Muted = muted;
    }

    /// <summary>Current note number, or 0 when the channel has no note.</summary>
    public int Note { get; }

    /// <summary>Current instrument/sample slot, 0 when none.</summary>
    public int Instrument { get; }

    /// <summary>Current period in the engine's internal units.</summary>
    public int Period { get; }

    /// <summary>Channel volume, 0-64.</summary>
    public int Volume { get; }

    /// <summary>Channel panning, 0 (left) to 255 (right).</summary>
    public int Pan { get; }

    /// <summary>True while the channel has an active sample.</summary>
    public bool Active { get; }

    /// <summary>Current sample position in sample frames.</summary>
    public long Position { get; }

    /// <summary>Effective period including the current pitch slide/vibrato state.</summary>
    public int EffectivePeriod { get; }

    /// <summary>One-based sample slot currently playing, or 0 when none.</summary>
    public int SampleNumber { get; }

    /// <summary>True when the channel is muted by the module or by the host.</summary>
    public bool Muted { get; }
}
