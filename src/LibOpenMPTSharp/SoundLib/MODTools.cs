// Port of soundlib/MODTools.h / MODTools.cpp (OpenMPT 0.9.0-pre.13,
// commit 8647d88). BSD-3-Clause; see LICENSE-OPENMPT.

using System;

namespace LibOpenMPT.SoundLib;

internal struct MODSampleHeader
{
    public const uint INVALID_BYTE_THRESHOLD = 40;
    public const uint INVALID_BYTE_FRAGILE_THRESHOLD = 1;

    public string name;
    public ushort length;
    public byte finetune;
    public byte volume;
    public ushort loopStart;
    public ushort loopLength;

    public static MODSampleHeader Read(FileReader file)
    {
        var header = new MODSampleHeader();
        header.name = file.ReadString(22, 22, StringReadMode.SpacePadded);
        header.length = file.ReadUInt16BE();
        header.finetune = file.ReadUInt8();
        header.volume = file.ReadUInt8();
        header.loopStart = file.ReadUInt16BE();
        header.loopLength = file.ReadUInt16BE();
        return header;
    }

    public void ConvertToMPT(ModSample mptSmp, bool is4Chn)
    {
        mptSmp.Initialize(ModType.MOD);
        mptSmp.nLength = (uint)length * 2;
        mptSmp.nFineTune = Tables.MOD2XMFineTune(finetune & 0x0F);
        mptSmp.nVolume = (ushort)(4u * Math.Min(volume, (byte)64));

        uint lStart = (uint)loopStart * 2;
        uint lLength = (uint)loopLength * 2;
        if (lLength > 2 && lStart + lLength > mptSmp.nLength && lStart / 2 + lLength <= mptSmp.nLength)
            lStart /= 2;

        if (mptSmp.nLength == 2)
            mptSmp.nLength = 0;

        if (mptSmp.nLength != 0)
        {
            mptSmp.nLoopStart = lStart;
            mptSmp.nLoopEnd = lStart + lLength;

            if (mptSmp.nLoopStart >= mptSmp.nLength)
                mptSmp.nLoopStart = mptSmp.nLength - 1;
            if (mptSmp.nLoopStart > mptSmp.nLoopEnd || mptSmp.nLoopEnd < 4 || mptSmp.nLoopEnd - mptSmp.nLoopStart < 4)
            {
                mptSmp.nLoopStart = 0;
                mptSmp.nLoopEnd = 0;
            }

            if (mptSmp.nLoopEnd <= 8 && mptSmp.nLoopStart == 0 && mptSmp.nLength > mptSmp.nLoopEnd && is4Chn)
                mptSmp.nLoopEnd = 0;
            if (mptSmp.nLoopEnd > mptSmp.nLoopStart)
                mptSmp.uFlags |= SampleFlags.CHN_LOOP;
        }
    }

    public uint GetInvalidByteScore() =>
        (volume > 64 ? 1u : 0u)
        + (finetune > 15 ? 1u : 0u)
        + (loopStart > length * 2u ? 1u : 0u);

    public bool HasDiskName() =>
        (name.StartsWith("st-", StringComparison.Ordinal) || name.StartsWith("ST-", StringComparison.Ordinal))
        && name.Length > 5 && name[5] == ':';
}

internal struct MODFileHeader
{
    public byte numOrders;
    public byte restartPos;
    public byte[] orderList;

    public static MODFileHeader Read(FileReader file)
    {
        var header = new MODFileHeader
        {
            numOrders = file.ReadUInt8(),
            restartPos = file.ReadUInt8(),
            orderList = new byte[128],
        };
        for (int i = 0; i < 128; i++)
            header.orderList[i] = file.ReadUInt8();
        return header;
    }
}

internal static class MODTools
{
    public static bool IsMagic(byte[] magic, string expected)
    {
        if (magic.Length < 4 || expected.Length < 4)
            return false;
        for (int i = 0; i < 4; i++)
        {
            if (magic[i] != (byte)expected[i])
                return false;
        }
        return true;
    }

    public static bool IsMagic(FileReader file, string expected) => file.ReadMagic(expected);

    public static uint ReadMODSample(in MODSampleHeader header, ModSample sample, out string sampleName, bool is4Chn)
    {
        header.ConvertToMPT(sample, is4Chn);
        sampleName = header.name;
        uint score = header.GetInvalidByteScore();
        return score;
    }

    public static ushort GetNumPatterns(FileReader file, CSoundFile sndFile, ushort numOrders, uint totalSampleLen, uint wowSampleLen, bool validateHiddenPatterns)
    {
        var order = sndFile.Order.Current;
        uint numPatterns = 0;
        uint officialPatterns = 0;
        uint numPatternsIllegal = 0;

        for (int ord = 0; ord < 128; ord++)
        {
            ushort pat = ord < order.Count ? order[ord] : (ushort)0;
            if (pat < 128 && numPatterns <= pat)
            {
                numPatterns = (uint)pat + 1;
                if (ord < numOrders)
                    officialPatterns = numPatterns;
            }
            if (pat >= numPatternsIllegal)
                numPatternsIllegal = (uint)pat + 1;
        }

        order.Resize(numOrders);

        int patternStartOffset = file.Position;
        long sizeWithoutPatterns = (long)totalSampleLen + patternStartOffset;
        long sizeWithOfficialPatterns = sizeWithoutPatterns + (long)officialPatterns * sndFile.GetNumChannels() * 256;
        long fileSize = file.Length & ~1;

        if (wowSampleLen != 0 && (wowSampleLen + patternStartOffset) + (long)numPatterns * 8 * 256 == fileSize)
        {
            file.Seek(patternStartOffset + (int)numPatterns * 4 * 256);
            if (ValidateMODPatternData(file, 16, true))
                sndFile.ResizeChannels(8);
            file.Seek(patternStartOffset);
        }
        else if (numPatterns != officialPatterns && (validateHiddenPatterns || sizeWithOfficialPatterns == fileSize))
        {
            file.Seek(patternStartOffset + (int)officialPatterns * sndFile.GetNumChannels() * 256);
            if (!ValidateMODPatternData(file, 64, true))
                numPatterns = officialPatterns;
            file.Seek(patternStartOffset);
        }

        if (numPatternsIllegal > numPatterns && sizeWithoutPatterns + (long)numPatternsIllegal * sndFile.GetNumChannels() * 256 == fileSize)
        {
            numPatterns = numPatternsIllegal;
        }
        else if (numPatternsIllegal >= 0xFF)
        {
            order.Replace(0xFE, SndDefs.PATTERNINDEX_SKIP);
            order.Replace(0xFF, SndDefs.PATTERNINDEX_INVALID);
        }

        return (ushort)numPatterns;
    }

    public static uint CountMalformedMODPatternData(byte[] data, bool extendedFormat)
    {
        const int PatternRows = 64;
        const int Channels = 4;
        byte mask = extendedFormat ? (byte)0xE0 : (byte)0xF0;
        uint malformed = 0;
        for (int row = 0; row < PatternRows; row++)
        {
            for (int chn = 0; chn < Channels; chn++)
            {
                int offset = (row * Channels + chn) * 4;
                if (offset + 4 > data.Length)
                    return malformed;
                if ((data[offset] & mask) != 0)
                    malformed++;
                if (!extendedFormat)
                {
                    ushort period = (ushort)(((data[offset] & 0x0F) << 8) | data[offset + 1]);
                    if (period != 0 && period != 0xFFF)
                    {
                        bool found = false;
                        for (int i = 24; i < 24 + 36; i++)
                        {
                            if (period <= Tables.ProTrackerPeriodTable[i] + 1 && period + 1 >= Tables.ProTrackerPeriodTable[i])
                            {
                                found = true;
                                break;
                            }
                        }
                        if (!found)
                            malformed += 2;
                    }
                }
            }
        }
        return malformed;
    }

    public static bool ValidateMODPatternData(FileReader file, uint threshold, bool extendedFormat)
    {
        var data = file.ReadBytes(4 * 64 * 4);
        return CountMalformedMODPatternData(data, extendedFormat) <= threshold;
    }
}
