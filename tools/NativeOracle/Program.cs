using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace LibOpenMPT.Tools.NativeOracle;

internal static class Program
{
    private const string DefaultDllName = "libopenmpt-small.dll";

    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("native-oracle: " + ex.Message);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        string? libraryPath = null;
        string? outputDirectory = null;
        int sampleRate = 48000;
        int chunkFrames = 4096;
        double maxSeconds = 0;
        bool writeWav = true;
        bool writeRaw = false;
        bool writeTrace = false;
        bool dumpOnly = false;
        bool int16 = false;
        string? patternsDirectory = null;
        var inputs = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--lib":
                    libraryPath = RequiredValue(args, ref i, arg);
                    break;
                case "--out":
                    outputDirectory = RequiredValue(args, ref i, arg);
                    break;
                case "--rate":
                    sampleRate = int.Parse(RequiredValue(args, ref i, arg));
                    break;
                case "--chunk":
                    chunkFrames = int.Parse(RequiredValue(args, ref i, arg));
                    break;
                case "--max":
                    maxSeconds = double.Parse(RequiredValue(args, ref i, arg), System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--no-wav":
                    writeWav = false;
                    break;
                case "--raw":
                    writeRaw = true;
                    break;
                case "--trace":
                    writeTrace = true;
                    break;
                case "--dump-only":
                    dumpOnly = true;
                    break;
                case "--int16":
                    int16 = true;
                    break;
                case "--patterns-out":
                    patternsDirectory = RequiredValue(args, ref i, arg);
                    break;
                case "--help":
                case "-h":
                    PrintUsage();
                    return 0;
                default:
                    if (arg.StartsWith("-", StringComparison.Ordinal))
                        throw new ArgumentException("unknown option: " + arg);
                    inputs.Add(arg);
                    break;
            }
        }

        if (inputs.Count == 0)
        {
            PrintUsage();
            return 2;
        }

        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (chunkFrames <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkFrames));
        if (outputDirectory == null)
            outputDirectory = Path.Combine(FindRepoRoot() ?? Directory.GetCurrentDirectory(), "renders", "native-" + sampleRate);
        Directory.CreateDirectory(outputDirectory);

        libraryPath ??= FindLibrary(FindRepoRoot());
        if (libraryPath == null)
            throw new FileNotFoundException("Could not find " + DefaultDllName + ". Build it with tools/build-oracle.ps1 or pass --lib.");

        Console.WriteLine("[native-oracle] lib: " + libraryPath);
        Console.WriteLine("[native-oracle] out: " + outputDirectory);
        Console.WriteLine("[native-oracle] rate: " + sampleRate + " Hz, chunk: " + chunkFrames + " frames, max: " + (maxSeconds <= 0 ? "full" : maxSeconds + " s"));

        if (patternsDirectory != null)
            Directory.CreateDirectory(patternsDirectory);

        using var api = NativeLibOpenMPT.Load(libraryPath);
        foreach (string input in inputs)
            RenderOne(api, input, outputDirectory, sampleRate, chunkFrames, maxSeconds, writeWav, writeRaw, writeTrace, dumpOnly, patternsDirectory, int16);

        return 0;
    }

    private static void RenderOne(
        NativeLibOpenMPT api,
        string input,
        string outputDirectory,
        int sampleRate,
        int chunkFrames,
        double maxSeconds,
        bool writeWav,
        bool writeRaw,
        bool writeTrace,
        bool dumpOnly,
        string? patternsDirectory,
        bool int16)
    {
        string name = Path.GetFileName(input);
        Console.WriteLine("[native-oracle] " + name);

        byte[] moduleData = File.ReadAllBytes(input);
        using var module = api.Create(moduleData);

        if (patternsDirectory != null)
            DumpPatterns(module, Path.Combine(patternsDirectory, name + ".patterns.bin"));

        if (dumpOnly)
        {
            Console.WriteLine("  {0}: patterns dumped", name);
            return;
        }

        module.SetRenderParam(NativeLibOpenMPT.RenderMasterGainMillibel, 0);
        module.SetRenderParam(NativeLibOpenMPT.RenderStereoSeparationPercent, 100);
        module.SetRenderParam(NativeLibOpenMPT.RenderInterpolationFilterLength, 8);
        module.SetRenderParam(NativeLibOpenMPT.RenderVolumeRampingStrength, -1);
        if (int16)
            module.SetDither(0);

        double duration = module.DurationSeconds;
        string title = module.Metadata("title") ?? string.Empty;
        string type = module.Metadata("type") ?? string.Empty;
        string tracker = module.Metadata("tracker") ?? string.Empty;
        string artist = module.Metadata("artist") ?? string.Empty;

        string wavPath = Path.Combine(outputDirectory, name + ".wav");
        string rawPath = Path.Combine(outputDirectory, name + ".f32");
        string jsonPath = Path.Combine(outputDirectory, name + ".json");
        string tracePath = Path.Combine(outputDirectory, name + ".trace.csv");

        using WavWriter? wav = writeWav && !int16 ? new WavWriter(wavPath, sampleRate, 2) : null;
        using WavWriterInt16? wav16 = writeWav && int16 ? new WavWriterInt16(wavPath, sampleRate, 2) : null;
        using FileStream? raw = writeRaw ? new FileStream(rawPath, FileMode.Create, FileAccess.Write, FileShare.Read) : null;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using StreamWriter? trace = writeTrace ? new StreamWriter(tracePath) : null;
        trace?.WriteLine("frame,order,pattern,row,speed,tempo,position_seconds");

        float[] buffer = int16 ? Array.Empty<float>() : new float[chunkFrames * 2];
        short[] buffer16 = int16 ? new short[chunkFrames * 2] : Array.Empty<short>();
        long totalFrames = 0;
        double peak = 0;
        double sumSquares = 0;
        long maxFrames = maxSeconds > 0 ? (long)Math.Ceiling(maxSeconds * sampleRate) : long.MaxValue;
        int lastOrder = int.MinValue;
        int lastPattern = int.MinValue;
        int lastRow = int.MinValue;
        int lastSpeed = int.MinValue;
        double lastTempo = double.MinValue;

        while (totalFrames < maxFrames)
        {
            int wanted = (int)Math.Min(chunkFrames, maxFrames - totalFrames);
            int frames;
            if (int16)
            {
                frames = module.ReadInt16Stereo(sampleRate, wanted, buffer16);
                if (frames <= 0)
                    break;

                Span<short> samples16 = buffer16.AsSpan(0, frames * 2);
                foreach (short sample in samples16)
                {
                    double value = sample / 32768.0;
                    double abs = Math.Abs(value);
                    if (abs > peak)
                        peak = abs;
                    sumSquares += value * value;
                }

                hash.AppendData(MemoryMarshal.AsBytes(samples16));
                wav16?.Write(samples16);
            }
            else
            {
                frames = module.ReadFloatStereo(sampleRate, wanted, buffer);
                if (frames <= 0)
                    break;

                Span<float> samples = buffer.AsSpan(0, frames * 2);
                foreach (float sample in samples)
                {
                    double value = sample;
                    double abs = Math.Abs(value);
                    if (abs > peak)
                        peak = abs;
                    sumSquares += value * value;
                }

                hash.AppendData(MemoryMarshal.AsBytes(samples));
                wav?.Write(samples);
                if (raw != null)
                    raw.Write(MemoryMarshal.AsBytes(samples));
            }

            totalFrames += frames;

            if (trace != null)
            {
                int order = module.CurrentOrder;
                int pattern = module.CurrentPattern;
                int row = module.CurrentRow;
                int speed = module.CurrentSpeed;
                double tempo = module.CurrentTempo2;
                if (order != lastOrder || pattern != lastPattern || row != lastRow || speed != lastSpeed || tempo != lastTempo)
                {
                    trace.Write(totalFrames);
                    trace.Write(',');
                    trace.Write(order);
                    trace.Write(',');
                    trace.Write(pattern);
                    trace.Write(',');
                    trace.Write(row);
                    trace.Write(',');
                    trace.Write(speed);
                    trace.Write(',');
                    trace.Write(tempo.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    trace.Write(',');
                    trace.WriteLine(module.PositionSeconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    lastOrder = order;
                    lastPattern = pattern;
                    lastRow = row;
                    lastSpeed = speed;
                    lastTempo = tempo;
                }
            }
        }

        double seconds = totalFrames / (double)sampleRate;
        double rms = totalFrames > 0 ? Math.Sqrt(sumSquares / (totalFrames * 2.0)) : 0;
        string sha256 = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();

        var summary = new Dictionary<string, object?>
        {
            ["file"] = name,
            ["title"] = title,
            ["type"] = type,
            ["tracker"] = tracker,
            ["artist"] = artist,
            ["subsongs"] = module.NumSubsongs,
            ["channels"] = module.NumChannels,
            ["orders"] = module.NumOrders,
            ["patterns"] = module.NumPatterns,
            ["samples"] = module.NumSamples,
            ["instruments"] = module.NumInstruments,
            ["samplerate"] = sampleRate,
            ["frames"] = totalFrames,
            ["seconds"] = seconds,
            ["duration_seconds"] = duration,
            ["sha256"] = sha256,
            ["peak"] = peak,
            ["rms"] = rms,
            ["interpolation"] = 8,
            ["stereo_separation"] = 100,
            ["volume_ramping"] = -1,
        };

        File.WriteAllText(jsonPath, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));

        Console.WriteLine(
            "  {0}: {1:0.000} s rendered / {2:0.000} s song, {3} frames, peak {4:0.000000}, rms {5:0.000000}, sha256 {6}",
            name, seconds, duration, totalFrames, peak, rms, sha256.Substring(0, 16));
    }

    private static void DumpPatterns(NativeLibOpenMPT.ModuleHandle module, string path)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var writer = new BinaryWriter(stream);
        writer.Write(new[] { (byte)'L', (byte)'M', (byte)'P', (byte)'P' });
        writer.Write(1);
        writer.Write(module.NumPatterns);
        writer.Write(module.NumChannels);
        for (int pattern = 0; pattern < module.NumPatterns; pattern++)
        {
            int rows = module.GetPatternNumRows(pattern);
            writer.Write(rows);
            for (int row = 0; row < rows; row++)
            {
                for (int channel = 0; channel < module.NumChannels; channel++)
                {
                    writer.Write(module.GetPatternCell(pattern, row, channel, 0)); // note
                    writer.Write(module.GetPatternCell(pattern, row, channel, 1)); // instrument
                    writer.Write(module.GetPatternCell(pattern, row, channel, 2)); // volume effect
                    writer.Write(module.GetPatternCell(pattern, row, channel, 4)); // volume
                    writer.Write(module.GetPatternCell(pattern, row, channel, 3)); // effect
                    writer.Write(module.GetPatternCell(pattern, row, channel, 5)); // parameter
                }
            }
        }
    }

    private static string RequiredValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException("missing value for " + option);
        return args[++index];
    }

    private static string? FindLibrary(string? repoRoot)
    {
        string? env = Environment.GetEnvironmentVariable("LIBOPENMPT_DLL");
        if (!string.IsNullOrEmpty(env) && File.Exists(env))
            return env;

        var candidates = new List<string>();
        string baseDirectory = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDirectory, "native", DefaultDllName));
        candidates.Add(Path.Combine(baseDirectory, "native", "win-x64", DefaultDllName));

        if (repoRoot != null)
        {
            candidates.Add(Path.Combine(repoRoot, "tools", "NativeOracle", "native", "win-x64", DefaultDllName));
            candidates.Add(Path.Combine(repoRoot, ".oracle", "binshared", DefaultDllName));
        }

        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate))
                return Path.GetFullPath(candidate);
        }

        return null;
    }

    private static string? FindRepoRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "LibOpenMPTSharp.sln"))
                    || File.Exists(Path.Combine(directory.FullName, ".git"))
                    || Directory.Exists(Path.Combine(directory.FullName, ".git")))
                {
                    return directory.FullName;
                }
                directory = directory.Parent;
            }
        }
        return null;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            "native-oracle - render modules with the native libopenmpt reference build\n" +
            "\n" +
            "usage: native-oracle [options] <module> [<module> ...]\n" +
            "\n" +
            "  --lib <path>     path to libopenmpt-small.dll\n" +
            "  --out <dir>      output directory (default: renders/native-<rate>)\n" +
            "  --rate <hz>      sample rate (default: 48000)\n" +
            "  --chunk <frames> render chunk size (default: 4096)\n" +
            "  --max <seconds>  stop after this many seconds (default: full song)\n" +
            "  --no-wav         do not write WAV files\n" +
            "  --raw            also write interleaved float32 raw PCM\n" +
            "  --trace          write a per-chunk playback-state CSV\n");
    }
}
