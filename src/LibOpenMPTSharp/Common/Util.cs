// Port of common/mptBaseUtils.h Util helpers (OpenMPT 0.9.0-pre.13, commit 8647d88).
// BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT;

internal static class Util
{
    public static long Mul32To64(int a, int b) => (long)a * b;
    public static ulong Mul32To64Unsigned(uint a, uint b) => (ulong)a * b;

    public static int MulDiv(int a, int b, int c) =>
        SaturateCast(Mul32To64(a, b) / c);

    public static int MulDivR(int a, int b, int c) =>
        SaturateCast((Mul32To64(a, b) + (c / 2)) / c);

    public static uint MulDivUnsigned(uint a, uint b, uint c) =>
        SaturateCast(Mul32To64Unsigned(a, b) / c);

    public static uint MulDivRUnsigned(uint a, uint b, uint c) =>
        SaturateCast((Mul32To64Unsigned(a, b) + (c / 2u)) / c);

    public static int MulDivRFloor(long a, uint b, uint c)
    {
        a *= b;
        a += c / 2u;
        return a >= 0 ? SaturateCast(a / c) : SaturateCast((a - (c - 1)) / c);
    }

    public static int SaturateCast(long value)
    {
        if (value > int.MaxValue)
            return int.MaxValue;
        if (value < int.MinValue)
            return int.MinValue;
        return (int)value;
    }

    public static int SaturateRound(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded > int.MaxValue)
            return int.MaxValue;
        if (rounded < int.MinValue)
            return int.MinValue;
        return (int)rounded;
    }

    public static uint SaturateRoundUInt(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded > uint.MaxValue)
            return uint.MaxValue;
        if (rounded < 0)
            return 0;
        return (uint)rounded;
    }

    public static void LimitMax(ref uint value, uint max)
    {
        if (value > max)
            value = max;
    }

    public static void LimitMax(ref ushort value, ushort max)
    {
        if (value > max)
            value = max;
    }

    public static void LimitMax(ref byte value, byte max)
    {
        if (value > max)
            value = max;
    }

    public static void LimitMax(ref int value, int max)
    {
        if (value > max)
            value = max;
    }

    public static uint SaturateCast(ulong value)
    {
        if (value > uint.MaxValue)
            return uint.MaxValue;
        return (uint)value;
    }

    public static short SaturateCastShort(int value)
    {
        if (value > short.MaxValue)
            return short.MaxValue;
        if (value < short.MinValue)
            return short.MinValue;
        return (short)value;
    }

    public static byte SaturateCastByte(int value)
    {
        if (value > byte.MaxValue)
            return byte.MaxValue;
        if (value < byte.MinValue)
            return byte.MinValue;
        return (byte)value;
    }

    public static int Clip(int value, int min, int max) =>
        value < min ? min : value > max ? max : value;

    public static long Clip(long value, long min, long max) =>
        value < min ? min : value > max ? max : value;

    public static bool IsInRange(int value, int min, int max) => value >= min && value <= max;

    public static bool IsInRange(uint value, uint min, uint max) => value >= min && value <= max;

    public static int Sign(int value) => value < 0 ? -1 : value > 0 ? 1 : 0;

    public static double Clamp(double value, double min, double max) =>
        value < min ? min : value > max ? max : value;

    public static uint Clamp(uint value, uint min, uint max) =>
        value < min ? min : value > max ? max : value;

    public static void Limit(ref uint value, uint min, uint max)
    {
        if (value < min) value = min;
        if (value > max) value = max;
    }
}
