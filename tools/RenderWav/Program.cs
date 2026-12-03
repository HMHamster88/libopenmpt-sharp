using System;
using System.IO;

namespace LibOpenMPT.Tools.RenderWav;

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
            Console.Error.WriteLine("render-wav: " + ex.Message);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        string? outputDirectory = null;
        int sampleRate = 48000;
        int chunkFrames = 4096;
        double maxSeconds = 0;
        int soloChannel = -1;
        bool int16 = false;
        var inputs = new System.Collections.Generic.List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out":
                    outputDirectory = RequiredValue(args, ref i, args[i]);
                    break;
                case "--rate":
                    sampleRate = int.Parse(RequiredValue(args, ref i, args[i]));
                    break;
                case "--chunk":
                    chunkFrames = int.Parse(RequiredValue(args, ref i, args[i]));
                    break;
                case "--max":
                    maxSeconds = double.Parse(RequiredValue(args, ref i, args[i]), System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--solo":
                    soloChannel = int.Parse(RequiredValue(args, ref i, args[i]));
                    break;
                case "--int16":
                    int16 = true;
                    break;
                case "--help":
                case "-h":
                    Console.WriteLine("usage: render-wav [--out dir] [--rate hz] [--chunk frames] [--max seconds] <module> ...");
                    return 0;
                default:
                    if (args[i].StartsWith("-", StringComparison.Ordinal))
                        throw new ArgumentException("unknown option: " + args[i]);
                    inputs.Add(args[i]);
                    break;
            }
        }

        if (inputs.Count == 0)
        {
            Console.WriteLine("usage: render-wav [--out dir] [--rate hz] [--chunk frames] [--max seconds] <module> ...");
            return 2;
        }

        if (outputDirectory == null)
            outputDirectory = Path.Combine(FindRepoRoot() ?? Directory.GetCurrentDirectory(), "renders", "managed-" + sampleRate);
        Directory.CreateDirectory(outputDirectory);

        foreach (string input in inputs)
        {
            string name = Path.GetFileName(input);
            Console.WriteLine("[render-wav] " + name);

            string path = Path.Combine(outputDirectory, name + ".wav");
            if (soloChannel >= 0)
            {
                var snd = LibOpenMPT.SoundLib.TrackerLoader.LoadFromFile(input);
                for (int ch = 0; ch < snd.ChnSettings.Count; ch++)
                {
                    if (ch != soloChannel)
                        snd.ChnSettings[ch].dwFlags |= LibOpenMPT.SoundLib.ChannelFlags.CHN_MUTE;
                }
                snd.InitPlayback(sampleRate, 2);
                using var soloWriter = new WavWriter(path, sampleRate, 2);
                float[] soloBuffer = new float[chunkFrames * 2];
                long soloTotal = 0;
                long soloMax = maxSeconds > 0 ? (long)Math.Ceiling(maxSeconds * sampleRate) : long.MaxValue;
                while (soloTotal < soloMax)
                {
                    int wanted = (int)Math.Min(chunkFrames, soloMax - soloTotal);
                    int frames = snd.Read(wanted, soloBuffer.AsSpan(0, wanted * 2));
                    if (frames <= 0)
                        break;
                    soloWriter.Write(soloBuffer.AsSpan(0, frames * 2));
                    soloTotal += frames;
                }
                Console.WriteLine("  {0}: {1:0.000} s, {2} frames, {3:0.00} MB", name, soloTotal / (double)sampleRate, soloTotal, soloWriter.DataBytes / 1048576.0);
                continue;
            }

            using Module module = Module.LoadFromFile(input, sampleRate);

            long totalFrames = 0;
            long maxFrames = maxSeconds > 0 ? (long)Math.Ceiling(maxSeconds * sampleRate) : long.MaxValue;

            if (int16)
            {
                using var writer16 = new WavWriterInt16(path, sampleRate, 2);
                short[] buffer16 = new short[chunkFrames * 2];
                while (totalFrames < maxFrames)
                {
                    int wanted = (int)Math.Min(chunkFrames, maxFrames - totalFrames);
                    int frames = module.ReadInt16(buffer16.AsSpan(0, wanted * 2));
                    if (frames <= 0)
                        break;
                    writer16.Write(buffer16.AsSpan(0, frames * 2));
                    totalFrames += frames;
                }
                Console.WriteLine("  {0}: {1:0.000} s, {2} frames, {3:0.00} MB", name, totalFrames / (double)sampleRate, totalFrames, writer16.DataBytes / 1048576.0);
            }
            else
            {
                using var writer = new WavWriter(path, sampleRate, 2);
                float[] buffer = new float[chunkFrames * 2];
                while (totalFrames < maxFrames)
                {
                    int wanted = (int)Math.Min(chunkFrames, maxFrames - totalFrames);
                    int frames = module.Read(buffer.AsSpan(0, wanted * 2));
                    if (frames <= 0)
                        break;
                    writer.Write(buffer.AsSpan(0, frames * 2));
                    totalFrames += frames;
                }
                Console.WriteLine("  {0}: {1:0.000} s, {2} frames, {3:0.00} MB", name, totalFrames / (double)sampleRate, totalFrames, writer.DataBytes / 1048576.0);
            }
        }

        return 0;
    }

    private static string RequiredValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException("missing value for " + option);
        return args[++index];
    }

    private static string? FindRepoRoot()
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "LibOpenMPTSharp.sln")))
                return directory.FullName;
            directory = directory.Parent;
        }
        return null;
    }
}
