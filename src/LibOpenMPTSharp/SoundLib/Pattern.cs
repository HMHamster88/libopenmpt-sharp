// Port of soundlib/pattern.h (CPattern) and pattern.cpp helpers
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal sealed class Pattern
{
    public const uint INVALID_COLOR = 0xFFFFFFFF;

    public ModCommand[] Commands = Array.Empty<ModCommand>();
    public uint Rows;
    public ushort Channels;
    public uint RowsPerBeat;
    public uint RowsPerMeasure;
    public uint Color = INVALID_COLOR;
    public TempoSwing TempoSwing = new TempoSwing();
    public string Name = string.Empty;

    public Pattern(ushort channels)
    {
        Channels = channels;
    }

    public uint GetNumRows() => Rows;
    public ushort GetNumChannels() => Channels;
    public bool GetOverrideSignature() => RowsPerBeat + RowsPerMeasure > 0;
    public bool IsValidRow(uint row) => row < Rows;
    public bool IsValid() => Commands.Length > 0;

    public ref ModCommand GetCommand(uint row, ushort channel) =>
        ref Commands[row * Channels + channel];

    public Span<ModCommand> GetRow(uint row) =>
        Commands.AsSpan(checked((int)row * Channels), Channels);

    public bool AllocatePattern(uint rows)
    {
        if (rows == 0)
            return false;
        long newSize = (long)rows * Channels;
        if (newSize > int.MaxValue)
            return false;
        Commands = new ModCommand[newSize];
        Rows = rows;
        return true;
    }

    public void Deallocate()
    {
        Commands = Array.Empty<ModCommand>();
        Rows = 0;
    }

    public void ClearCommands()
    {
        Array.Clear(Commands, 0, Commands.Length);
    }

    public bool IsEmptyRow(uint row)
    {
        if (Commands.Length == 0 || !IsValidRow(row))
            return true;
        foreach (var command in GetRow(row))
        {
            if (!command.IsEmpty())
                return false;
        }
        return true;
    }

    public bool RowHasJump(uint row)
    {
        if (Commands.Length == 0 || !IsValidRow(row))
            return false;
        foreach (var command in GetRow(row))
        {
            if (command.command == EffectCommand.CMD_PATTERNBREAK || command.command == EffectCommand.CMD_POSITIONJUMP)
                return true;
        }
        return false;
    }

    public bool SetSignature(uint rowsPerBeat, uint rowsPerMeasure)
    {
        if (!IsValidSignature(rowsPerBeat, rowsPerMeasure))
            return false;
        RowsPerBeat = rowsPerBeat;
        RowsPerMeasure = rowsPerMeasure;
        return true;
    }

    public void RemoveSignature()
    {
        RowsPerBeat = RowsPerMeasure = 0;
    }

    public static bool IsValidSignature(uint rowsPerBeat, uint rowsPerMeasure) =>
        rowsPerBeat > 0 && rowsPerBeat <= SndDefs.MAX_ROWS_PER_BEAT
        && rowsPerBeat <= rowsPerMeasure && rowsPerMeasure <= SndDefs.MAX_ROWS_PER_MEASURE;

    public bool HasTempoSwing() => TempoSwing.Count != 0;

    public void SetTempoSwing(TempoSwing swing)
    {
        TempoSwing = swing;
        TempoSwing.Normalize();
    }

    public void RemoveTempoSwing() => TempoSwing.Clear();
}

/// <summary>Port of TempoSwing (Snd_defs.h / Sndfile.cpp).</summary>
internal sealed class TempoSwing : System.Collections.Generic.List<uint>
{
    public const uint Unity = 1u << 24;

    public void Normalize()
    {
        if (Count == 0)
            return;

        ulong sum = 0;
        for (int i = 0; i < Count; i++)
        {
            uint value = this[i];
            value = Util.Clamp(value, Unity / 4u, Unity * 4u);
            this[i] = value;
            sum += value;
        }

        sum /= (ulong)Count;
        if (sum == 0)
            sum = 1;

        long remain = (long)Unity * Count;
        for (int i = 0; i < Count; i++)
        {
            uint value = Util.MulDivRUnsigned(this[i], Unity, (uint)sum);
            this[i] = value;
            remain -= value;
        }
        this[0] = unchecked((uint)((long)this[0] + remain));
    }
}
