// Port of soundlib/ModInstrument.h (EnvelopeNode / InstrumentEnvelope) and the
// envelope helpers in ModInstrument.cpp (OpenMPT 0.9.0-pre.13, commit 8647d88).
// BSD-3-Clause; see LICENSE-OPENMPT.

using System;
using System.Collections.Generic;

namespace LibOpenMPT.SoundLib;

internal struct EnvelopeNode
{
    public ushort tick;
    public byte value;

    public EnvelopeNode(ushort tick, byte value)
    {
        this.tick = tick;
        this.value = value;
    }

    public bool Equals(EnvelopeNode other) => tick == other.tick && value == other.value;
}

internal sealed class InstrumentEnvelope : List<EnvelopeNode>
{
    public EnvelopeFlags dwFlags;
    public byte nLoopStart;
    public byte nLoopEnd;
    public byte nSustainStart;
    public byte nSustainEnd;
    public byte nReleaseNode = EnvelopeConstants.ENV_RELEASE_NODE_UNSET;

    public byte LastPoint() => (byte)(Math.Max(Count, 1) - 1);

    public void PushBack(ushort tick, byte value) => Add(new EnvelopeNode(tick, value));

    /// <summary>
    /// Returns the envelope value at a tick, scaled to [0, rangeOut]. The input
    /// data is assumed to be in [0, rangeIn].
    /// </summary>
    public int GetValueFromPosition(int position, int rangeOut, int rangeIn = EnvelopeConstants.ENVELOPE_MAX)
    {
        if (Count == 0)
            return 0;

        uint pt = LastPoint();
        const int EnvPrecision = 1 << 16;

        for (uint i = 0; i < LastPoint(); i++)
        {
            if (position <= this[(int)i].tick)
            {
                pt = i;
                break;
            }
        }

        int x2 = this[(int)pt].tick;
        int value = 0;

        if (position >= x2)
        {
            value = this[(int)pt].value * EnvPrecision / rangeIn;
        }
        else
        {
            int x1 = 0;
            if (pt != 0)
            {
                value = this[(int)pt - 1].value * EnvPrecision / rangeIn;
                x1 = this[(int)pt - 1].tick;
            }

            if (x2 > x1 && position > x1)
            {
                value += Util.MulDiv(
                    position - x1,
                    this[(int)pt].value * EnvPrecision / rangeIn - value,
                    x2 - x1);
            }
        }

        value = Util.Clip(value, 0, EnvPrecision);
        return (value * rangeOut + EnvPrecision / 2) / EnvPrecision;
    }

    public void Sanitize(byte maxValue = EnvelopeConstants.ENVELOPE_MAX)
    {
        if (Count > 0)
        {
            var first = this[0];
            first.tick = 0;
            Util.LimitMax(ref first.value, maxValue);
            this[0] = first;

            for (int i = 1; i < Count; i++)
            {
                var node = this[i];
                node.tick = Math.Max(node.tick, this[i - 1].tick);
                Util.LimitMax(ref node.value, maxValue);
                this[i] = node;
            }

            Util.LimitMax(ref nLoopEnd, LastPoint());
            Util.LimitMax(ref nLoopStart, nLoopEnd);
            Util.LimitMax(ref nSustainEnd, LastPoint());
            Util.LimitMax(ref nSustainStart, nSustainEnd);
            if (nReleaseNode != EnvelopeConstants.ENV_RELEASE_NODE_UNSET)
                Util.LimitMax(ref nReleaseNode, LastPoint());
        }
        else
        {
            nLoopStart = 0;
            nLoopEnd = 0;
            nSustainStart = 0;
            nSustainEnd = 0;
            nReleaseNode = EnvelopeConstants.ENV_RELEASE_NODE_UNSET;
        }
    }
}
