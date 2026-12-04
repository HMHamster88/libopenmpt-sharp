// Port of soundlib/ModSample.h and ModSample.cpp (OpenMPT 0.9.0-pre.13,
// commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

/// <summary>Module sample header and (optionally) its waveform.</summary>
internal sealed class ModSample
{
    public uint nLength;
    public uint nLoopStart;
    public uint nLoopEnd;
    public uint nSustainStart;
    public uint nSustainEnd;

    /// <summary>8-bit sample data, interleaved for stereo. Null when 16-bit or empty.</summary>
    public sbyte[]? Data8;

    /// <summary>16-bit sample data, interleaved for stereo. Null when 8-bit or empty.</summary>
    public short[]? Data16;

    public uint nC5Speed;
    public ushort nPan;
    public ushort nVolume;
    public ushort nGlobalVol;
    public SampleFlags uFlags;
    public sbyte RelativeTone;
    public sbyte nFineTune;
    public VibratoType nVibType;
    public byte nVibSweep;
    public byte nVibDepth;
    public byte nVibRate;
    public byte rootNote;
    public string filename = string.Empty;

    public uint[] cues = new uint[9];
    public byte[] adlib = new byte[12];

    public ModSample(ModType type = ModType.None)
    {
        Initialize(type);
    }

    public bool HasSampleData() => (Data8 != null || Data16 != null) && nLength != 0;

    public int GetElementarySampleSize() => (uFlags & SampleFlags.CHN_16BIT) != 0 ? 2 : 1;

    public int GetNumChannels() => (uFlags & SampleFlags.CHN_STEREO) != 0 ? 2 : 1;

    public int GetBytesPerSample() => GetElementarySampleSize() * GetNumChannels();

    public uint GetSampleSizeInBytes() => nLength * (uint)GetBytesPerSample();

    public void Initialize(ModType type = ModType.None)
    {
        FreeSample();
        nLength = 0;
        nLoopStart = nLoopEnd = 0;
        nSustainStart = nSustainEnd = 0;
        nC5Speed = 8363;
        nPan = 128;
        nVolume = 256;
        nGlobalVol = 64;
        uFlags &= ~(SampleFlags.CHN_PANNING | SampleFlags.CHN_SUSTAINLOOP | SampleFlags.CHN_LOOP
                    | SampleFlags.CHN_PINGPONGLOOP | SampleFlags.CHN_PINGPONGSUSTAIN | SampleFlags.CHN_REVERSE
                    | SampleFlags.CHN_ADLIB | SampleFlags.SMP_MODIFIED | SampleFlags.SMP_KEEPONDISK);
        if (type == ModType.XM)
            uFlags |= SampleFlags.CHN_PANNING;
        RelativeTone = 0;
        nFineTune = 0;
        nVibType = VibratoType.VIB_SINE;
        nVibSweep = 0;
        nVibDepth = 0;
        nVibRate = 0;
        rootNote = 0;
        filename = string.Empty;

        if ((type & (ModType.DBM | ModType.IMF | ModType.MED)) != 0)
        {
            for (uint i = 1; i < 10; i++)
                cues[i - 1] = Util.MulDivUnsigned(i, 255 * 256, 9);
        }
        else
        {
            RemoveAllCuePoints();
        }
    }

    public void FreeSample()
    {
        Data8 = null;
        Data16 = null;
    }

    /// <summary>Allocates a silenced waveform matching the current flags and length.</summary>
    public bool AllocateSample()
    {
        if (nLength == 0 || nLength > SndDefs.MAX_SAMPLE_LENGTH)
        {
            FreeSample();
            return false;
        }

        long count = (long)nLength * GetNumChannels();
        if (count > int.MaxValue)
        {
            FreeSample();
            return false;
        }

        if ((uFlags & SampleFlags.CHN_16BIT) != 0)
        {
            Data16 = new short[count];
            Data8 = null;
        }
        else
        {
            Data8 = new sbyte[count];
            Data16 = null;
        }
        return true;
    }

    public uint GetSampleRate(ModType type)
    {
        uint rate;
        if (ModFormat.UseFinetuneAndTranspose(type))
            rate = TransposeToFrequency(RelativeTone, nFineTune);
        else
            rate = nC5Speed;
        if (type == ModType.MOD)
            rate = Util.MulDivRUnsigned(rate, 8287, 8363);
        return rate > 0 ? rate : 8363;
    }

    public void SanitizeLoops()
    {
        Util.LimitMax(ref nSustainEnd, nLength);
        Util.LimitMax(ref nLoopEnd, nLength);
        if (nSustainStart >= nSustainEnd)
        {
            nSustainStart = nSustainEnd = 0;
            uFlags &= ~(SampleFlags.CHN_SUSTAINLOOP | SampleFlags.CHN_PINGPONGSUSTAIN);
        }
        if (nLoopStart >= nLoopEnd)
        {
            nLoopStart = nLoopEnd = 0;
            uFlags &= ~(SampleFlags.CHN_LOOP | SampleFlags.CHN_PINGPONGLOOP);
        }
    }

    public bool HasLoop() => (uFlags & SampleFlags.CHN_LOOP) != 0 && nLoopEnd > nLoopStart;
    public bool HasSustainLoop() => (uFlags & SampleFlags.CHN_SUSTAINLOOP) != 0 && nSustainEnd > nSustainStart;
    public bool HasPingPongLoop() =>
        (uFlags & (SampleFlags.CHN_LOOP | SampleFlags.CHN_PINGPONGLOOP)) == (SampleFlags.CHN_LOOP | SampleFlags.CHN_PINGPONGLOOP)
        && nLoopEnd > nLoopStart;
    public bool HasPingPongSustainLoop() =>
        (uFlags & (SampleFlags.CHN_SUSTAINLOOP | SampleFlags.CHN_PINGPONGSUSTAIN)) == (SampleFlags.CHN_SUSTAINLOOP | SampleFlags.CHN_PINGPONGSUSTAIN)
        && nSustainEnd > nSustainStart;

    public static uint TransposeToFrequency(int transpose, int finetune = 0)
    {
        double value = Math.Pow(2.0, (transpose * 128.0 + finetune) * (1.0 / (12.0 * 128.0))) * 8363.0;
        return Util.SaturateRoundUInt(value);
    }

    public void TransposeToFrequency()
    {
        nC5Speed = TransposeToFrequency(RelativeTone, nFineTune);
    }

    public static (sbyte transpose, sbyte finetune) FrequencyToTranspose(uint freq)
    {
        if (freq == 0)
            return (0, 0);
        int f2t = Util.SaturateRound(Math.Log(freq * (1.0 / 8363.0)) * (12.0 * 128.0 * (1.0 / Math.Log(2.0))));
        f2t = Util.Clip(f2t, -16384, 16383);
        int quotient = f2t / 128;
        int remainder = f2t % 128;
        return ((sbyte)quotient, (sbyte)remainder);
    }

    public void FrequencyToTranspose()
    {
        var (transpose, finetune) = FrequencyToTranspose(nC5Speed);
        RelativeTone = transpose;
        nFineTune = finetune;
    }

    public void Transpose(double amount)
    {
        nC5Speed = Util.SaturateRoundUInt(nC5Speed * Math.Pow(2.0, amount));
    }

    public bool HasAnyCuePoints()
    {
        if ((uFlags & SampleFlags.CHN_ADLIB) != 0)
            return false;
        foreach (uint cue in cues)
        {
            if (cue < nLength)
                return true;
        }
        return false;
    }

    public void SetDefaultCuePoints()
    {
        for (int i = 0; i < 9; i++)
            cues[i] = (uint)(i + 1) << 11;
    }

    public void Set16BitCuePoints()
    {
        for (int i = 0; i < 9; i++)
            cues[i] = (uint)(i + 1) << 16;
    }

    public void RemoveAllCuePoints()
    {
        if ((uFlags & SampleFlags.CHN_ADLIB) == 0)
        {
            for (int i = 0; i < cues.Length; i++)
                cues[i] = SndDefs.MAX_SAMPLE_LENGTH;
        }
    }

    public void SetAdlib(bool enable, OplPatch patch = default)
    {
        if (!enable && (uFlags & SampleFlags.CHN_ADLIB) != 0)
            SetDefaultCuePoints();
        if (enable)
            uFlags |= SampleFlags.CHN_ADLIB;
        else
            uFlags &= ~SampleFlags.CHN_ADLIB;
        if (enable)
        {
            uFlags &= ~(SampleFlags.CHN_16BIT | SampleFlags.CHN_STEREO);
            nLength = 4;
            AllocateSample();
            if (patch.Data != null)
                Array.Copy(patch.Data, adlib, Math.Min(12, patch.Data.Length));
        }
    }

    public void SetLoop(uint start, uint end, bool enable, bool pingpong, CSoundFile sndFile)
    {
        nLoopStart = start;
        nLoopEnd = end;
        if (enable)
            uFlags |= SampleFlags.CHN_LOOP;
        else
            uFlags &= ~SampleFlags.CHN_LOOP;
        if (pingpong)
            uFlags |= SampleFlags.CHN_PINGPONGLOOP;
        else
            uFlags &= ~SampleFlags.CHN_PINGPONGLOOP;
        PrecomputeLoops(sndFile);
    }

    public void SetSustainLoop(uint start, uint end, bool enable, bool pingpong, CSoundFile sndFile)
    {
        nSustainStart = start;
        nSustainEnd = end;
        if (enable)
            uFlags |= SampleFlags.CHN_SUSTAINLOOP;
        else
            uFlags &= ~SampleFlags.CHN_SUSTAINLOOP;
        if (pingpong)
            uFlags |= SampleFlags.CHN_PINGPONGSUSTAIN;
        else
            uFlags &= ~SampleFlags.CHN_PINGPONGSUSTAIN;
        PrecomputeLoops(sndFile);
    }

    public void PrecomputeLoops(CSoundFile sndFile, bool updateChannels = true)
    {
        // Loop wrap-around buffers are added in the mixer milestone. For now
        // the loop points are the source of truth.
    }
}
