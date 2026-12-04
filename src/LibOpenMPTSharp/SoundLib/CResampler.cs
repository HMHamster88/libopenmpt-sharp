// Port of soundlib/Tables.cpp getsinc/Izero and the SINC8LP resampler table
// (OpenMPT 0.9.0-pre.13, commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal static class CResampler
{
    public const int SincWidth = 8;
    public const int SincPhasesBits = 12;
    public const int SincPhases = 1 << SincPhasesBits;
    public const int SincMask = SincPhases - 1;
    public const int SincQuantShift = 15;

    /// <summary>The default Kaiser-windowed 8-tap sinc table (cutoff 0.97).</summary>
    public static readonly short[] GKaiserSinc = GetSinc(9.6377, 0.97);
    public static readonly short[] GDownsample13x = GetSinc(8.5, 0.5);
    public static readonly short[] GDownsample2x = GetSinc(7.0, 0.425);

    private static double Izero(double y)
    {
        double s = 1;
        double ds = 1;
        double d = 0;
        do
        {
            d += 2;
            ds = ds * (y * y) / (d * d);
            s += ds;
        } while (ds > 1E-7 * s);
        return s;
    }

    private static short[] GetSinc(double beta, double cutoff)
    {
        if (cutoff >= 0.999)
            cutoff = 0.999;

        double izeroBeta = Izero(beta);
        double kPi = 4.0 * Math.Atan(1.0) * cutoff;
        var table = new short[8 * SincPhases];

        for (int isrc = 0; isrc < 8 * SincPhases; isrc++)
        {
            double fsinc;
            int ix = 7 - (isrc & 7);
            ix = ix * SincPhases + (isrc >> 3);
            if (ix == 4 * SincPhases)
            {
                fsinc = 1.0;
            }
            else
            {
                double x = (ix - 4 * SincPhases) * (1.0 / SincPhases);
                double xPi = x * kPi;
                fsinc = Math.Sin(xPi) * Izero(beta * Math.Sqrt(1 - x * x * (1.0 / 16.0))) / (izeroBeta * xPi);
            }

            double coeff = fsinc * cutoff;
            table[isrc] = (short)Util.SaturateRound(coeff * (1 << SincQuantShift));
        }

        return table;
    }
}
