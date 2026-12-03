using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace LibOpenMPT.Tools.WaveCompare;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("wave-compare: " + ex.Message);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        var inputs = new List<string>();
        string? jsonPath = null;
        bool requireExact = false;
        double envelopeMs = 25;
        long aroundFrame = -1;
        int aroundCount = 8;
        long zeroScanStart = -1;
        long zeroScanEnd = -1;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    jsonPath = RequiredValue(args, ref i, args[i]);
                    break;
                case "--around":
                    aroundFrame = long.Parse(RequiredValue(args, ref i, args[i]));
                    break;
                case "--around-count":
                    aroundCount = int.Parse(RequiredValue(args, ref i, args[i]));
                    break;
                case "--zero-scan":
                    zeroScanStart = long.Parse(RequiredValue(args, ref i, args[i]));
                    zeroScanEnd = long.Parse(RequiredValue(args, ref i, args[i]));
                    break;
                case "--require-exact":
                    requireExact = true;
                    break;
                case "--envelope-ms":
                    envelopeMs = double.Parse(RequiredValue(args, ref i, args[i]), System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--help":
                case "-h":
                    PrintUsage();
                    return 0;
                default:
                    if (args[i].StartsWith("-", StringComparison.Ordinal))
                        throw new ArgumentException("unknown option: " + args[i]);
                    inputs.Add(args[i]);
                    break;
            }
        }

        if (inputs.Count != 2)
        {
            PrintUsage();
            return 2;
        }

        WavData reference = WavIO.Read(inputs[0]);
        WavData candidate = WavIO.Read(inputs[1]);

        if (reference.SampleRate != candidate.SampleRate)
            throw new InvalidDataException("sample rates differ: " + reference.SampleRate + " vs " + candidate.SampleRate);
        if (reference.Channels != candidate.Channels)
            throw new InvalidDataException("channel counts differ: " + reference.Channels + " vs " + candidate.Channels);

        int channels = reference.Channels;
        long referenceFrames = reference.FrameCount;
        long candidateFrames = candidate.FrameCount;
        long comparedFrames = Math.Min(referenceFrames, candidateFrames);
        int comparedSamples = checked((int)(comparedFrames * channels));

        ReadOnlySpan<float> a = reference.Samples.AsSpan(0, comparedSamples);
        ReadOnlySpan<float> b = candidate.Samples.AsSpan(0, comparedSamples);

        byte[] hashA = SHA256.HashData(MemoryMarshal.AsBytes(reference.Samples));
        byte[] hashB = SHA256.HashData(MemoryMarshal.AsBytes(candidate.Samples));
        bool sameLength = referenceFrames == candidateFrames;
        bool bitEqual = sameLength && MemoryMarshal.AsBytes(a).SequenceEqual(MemoryMarshal.AsBytes(b));

        double maxAbsDiff = 0;
        int maxAbsDiffSample = -1;
        int firstDiffSample = -1;
        double sumSquaresDiff = 0;
        double sumSquaresReference = 0;
        double sumSquaresCandidate = 0;
        double sumProducts = 0;

        for (int i = 0; i < comparedSamples; i++)
        {
            float referenceValue = a[i];
            float candidateValue = b[i];
            if (firstDiffSample < 0
                && BitConverter.SingleToInt32Bits(referenceValue) != BitConverter.SingleToInt32Bits(candidateValue))
            {
                firstDiffSample = i;
            }

            double difference = (double)candidateValue - referenceValue;
            double absDifference = Math.Abs(difference);
            if (absDifference > maxAbsDiff)
            {
                maxAbsDiff = absDifference;
                maxAbsDiffSample = i;
            }

            sumSquaresDiff += difference * difference;
            sumSquaresReference += (double)referenceValue * referenceValue;
            sumSquaresCandidate += (double)candidateValue * candidateValue;
            sumProducts += (double)referenceValue * candidateValue;
        }

        double rmsDifference = comparedSamples > 0 ? Math.Sqrt(sumSquaresDiff / comparedSamples) : 0;
        double rmsReference = comparedSamples > 0 ? Math.Sqrt(sumSquaresReference / comparedSamples) : 0;
        double rmsCandidate = comparedSamples > 0 ? Math.Sqrt(sumSquaresCandidate / comparedSamples) : 0;
        double nullResidualDb = rmsDifference <= 0 ? double.NegativeInfinity : 20 * Math.Log10(rmsDifference / Math.Max(rmsReference, double.Epsilon));
        double correlation = Correlation(sumSquaresReference, sumSquaresCandidate, sumProducts);
        double envelopeCorrelation = EnvelopeCorrelation(reference, candidate, comparedFrames, channels, envelopeMs);

        Console.WriteLine("reference: " + Path.GetFullPath(inputs[0]));
        Console.WriteLine("candidate: " + Path.GetFullPath(inputs[1]));
        Console.WriteLine($"format: {reference.SampleRate} Hz, {channels} ch, {(reference.IsFloat ? "float" : "pcm")}{reference.BitsPerSample}");
        Console.WriteLine($"frames: reference {referenceFrames}, candidate {candidateFrames}, compared {comparedFrames}");
        Console.WriteLine($"sha256:  reference {Convert.ToHexString(hashA).ToLowerInvariant()}");
        Console.WriteLine($"sha256:  candidate {Convert.ToHexString(hashB).ToLowerInvariant()}");
        Console.WriteLine("exact:   " + (bitEqual ? "YES" : "no"));
        if (!bitEqual)
        {
            if (firstDiffSample >= 0)
            {
                int frame = firstDiffSample / channels;
                int channel = firstDiffSample % channels;
                Console.WriteLine($"first diff: sample {firstDiffSample} (frame {frame}, channel {channel}), reference {a[firstDiffSample]:R}, candidate {b[firstDiffSample]:R}");
            }
            if (maxAbsDiffSample >= 0)
            {
                int frame = maxAbsDiffSample / channels;
                int channel = maxAbsDiffSample % channels;
                Console.WriteLine($"max diff:   {maxAbsDiff:R} at sample {maxAbsDiffSample} (frame {frame}, channel {channel}), reference {a[maxAbsDiffSample]:R}, candidate {b[maxAbsDiffSample]:R}");
            }
        }
        Console.WriteLine($"rms:     reference {rmsReference:R}, candidate {rmsCandidate:R}");
        Console.WriteLine($"rms diff:{rmsDifference:R}");
        Console.WriteLine("null:    " + (double.IsNegativeInfinity(nullResidualDb) ? "-inf" : nullResidualDb.ToString("0.00") + " dB"));
        Console.WriteLine("corr:    " + correlation.ToString("0.000000000"));
        Console.WriteLine("env corr:" + envelopeCorrelation.ToString("0.000000000") + $" ({envelopeMs} ms)");

        if (zeroScanStart >= 0)
        {
            long bestFrame = -1;
            double best = double.MaxValue;
            for (long frame = Math.Max(0, zeroScanStart); frame < Math.Min(comparedFrames, zeroScanEnd); frame++)
            {
                double value = Math.Abs(reference.Samples[frame * channels]);
                if (value < best)
                {
                    best = value;
                    bestFrame = frame;
                }
            }
            Console.WriteLine($"zero scan: min |ref| {best:R} at frame {bestFrame}");
        }

        if (aroundFrame >= 0)
        {
            long start = Math.Max(0, aroundFrame - aroundCount);
            long end = Math.Min(comparedFrames, aroundFrame + aroundCount);
            for (long frame = start; frame < end; frame++)
            {
                long index = frame * channels;
                Console.WriteLine(
                    $"  {frame,10}: ref {reference.Samples[index]:R}, cand {candidate.Samples[index]:R}, diff {(double)candidate.Samples[index] - reference.Samples[index]:R}");
            }
        }

        if (jsonPath != null)
        {
            var summary = new Dictionary<string, object?>
            {
                ["reference"] = Path.GetFullPath(inputs[0]),
                ["candidate"] = Path.GetFullPath(inputs[1]),
                ["sample_rate"] = reference.SampleRate,
                ["channels"] = channels,
                ["reference_frames"] = referenceFrames,
                ["candidate_frames"] = candidateFrames,
                ["compared_frames"] = comparedFrames,
                ["reference_sha256"] = Convert.ToHexString(hashA).ToLowerInvariant(),
                ["candidate_sha256"] = Convert.ToHexString(hashB).ToLowerInvariant(),
                ["exact"] = bitEqual,
                ["first_diff_sample"] = firstDiffSample,
                ["max_abs_diff"] = maxAbsDiff,
                ["max_abs_diff_sample"] = maxAbsDiffSample,
                ["rms_reference"] = rmsReference,
                ["rms_candidate"] = rmsCandidate,
                ["rms_difference"] = rmsDifference,
                ["null_residual_db"] = double.IsNegativeInfinity(nullResidualDb) ? null : nullResidualDb,
                ["correlation"] = correlation,
                ["envelope_correlation"] = envelopeCorrelation,
                ["envelope_ms"] = envelopeMs,
            };
            File.WriteAllText(jsonPath, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        }

        return requireExact && !bitEqual ? 2 : 0;
    }

    private static double Correlation(double sumAA, double sumBB, double sumAB)
    {
        double denominator = Math.Sqrt(sumAA * sumBB);
        if (denominator <= 0)
            return sumAA == 0 && sumBB == 0 ? 1 : 0;
        return sumAB / denominator;
    }

    private static double EnvelopeCorrelation(WavData reference, WavData candidate, long frames, int channels, double windowMs)
    {
        if (frames <= 0)
            return 1;

        int windowFrames = Math.Max(1, (int)Math.Round(reference.SampleRate * windowMs / 1000.0));
        int windowCount = checked((int)((frames + windowFrames - 1) / windowFrames));
        if (windowCount < 2)
            return 1;

        var envelopeA = new double[windowCount];
        var envelopeB = new double[windowCount];

        for (int w = 0; w < windowCount; w++)
        {
            long startFrame = (long)w * windowFrames;
            long endFrame = Math.Min(frames, startFrame + windowFrames);
            long count = (endFrame - startFrame) * channels;
            double sumA = 0;
            double sumB = 0;
            long start = startFrame * channels;
            for (long i = 0; i < count; i++)
            {
                double av = reference.Samples[start + i];
                double bv = candidate.Samples[start + i];
                sumA += av * av;
                sumB += bv * bv;
            }
            envelopeA[w] = count > 0 ? Math.Sqrt(sumA / count) : 0;
            envelopeB[w] = count > 0 ? Math.Sqrt(sumB / count) : 0;
        }

        double meanA = 0;
        double meanB = 0;
        for (int i = 0; i < windowCount; i++)
        {
            meanA += envelopeA[i];
            meanB += envelopeB[i];
        }
        meanA /= windowCount;
        meanB /= windowCount;

        double covariance = 0;
        double varianceA = 0;
        double varianceB = 0;
        for (int i = 0; i < windowCount; i++)
        {
            double da = envelopeA[i] - meanA;
            double db = envelopeB[i] - meanB;
            covariance += da * db;
            varianceA += da * da;
            varianceB += db * db;
        }

        double denominator = Math.Sqrt(varianceA * varianceB);
        return denominator <= 0 ? 1 : covariance / denominator;
    }

    private static string RequiredValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException("missing value for " + option);
        return args[++index];
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            "wave-compare - compare two WAV files sample by sample\n" +
            "\n" +
            "usage: wave-compare [options] <reference.wav> <candidate.wav>\n" +
            "\n" +
            "  --json <path>       write a machine-readable report\n" +
            "  --require-exact     exit with code 2 when the PCM is not identical\n" +
            "  --envelope-ms <ms>  envelope window (default: 25)\n");
    }
}
