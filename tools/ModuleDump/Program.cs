using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using LibOpenMPT;
using LibOpenMPT.SoundLib;

namespace LibOpenMPT.Tools.ModuleDump;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            string? jsonPath = null;
            string? patternsDirectory = null;
            string? tickTracePath = null;
            string? extractUmxPath = null;
            int traceTicks = 10000;
            int stateRows = -1;
            bool printDuration = false;
            int showPattern = -1;
            int showRow = -1;
            int sincCount = -1;
            int frameStart = -1, frameEnd = -1, frameCh = 0;
            int soloCh = -1;
            int frameRate = 48000;
            var inputs = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--json" && i + 1 < args.Length)
                    jsonPath = args[++i];
                else if (args[i] == "--patterns-out" && i + 1 < args.Length)
                    patternsDirectory = args[++i];
                else if (args[i] == "--extract-umx" && i + 1 < args.Length)
                    extractUmxPath = args[++i];
                else if (args[i] == "--tick-trace" && i + 1 < args.Length)
                    tickTracePath = args[++i];
                else if (args[i] == "--ticks" && i + 1 < args.Length)
                    traceTicks = int.Parse(args[++i]);
                else if (args[i] == "--state" && i + 1 < args.Length)
                    stateRows = int.Parse(args[++i]);
                else if (args[i] == "--duration")
                    printDuration = true;
                else if (args[i] == "--pattern" && i + 1 < args.Length)
                    showPattern = int.Parse(args[++i]);
                else if (args[i] == "--show-row" && i + 1 < args.Length)
                    showRow = int.Parse(args[++i]);
                else if (args[i] == "--sinc" && i + 1 < args.Length)
                    sincCount = int.Parse(args[++i]);
                else if (args[i] == "--frames" && i + 3 < args.Length)
                {
                    frameStart = int.Parse(args[++i]);
                    frameEnd = int.Parse(args[++i]);
                    frameCh = int.Parse(args[++i]);
                }
                else if (args[i] == "--solo" && i + 1 < args.Length)
                    soloCh = int.Parse(args[++i]);
                else if (args[i] == "--rate" && i + 1 < args.Length)
                    frameRate = int.Parse(args[++i]);
                else if (args[i] == "--help" || args[i] == "-h")
                {
                    Console.WriteLine("usage: ModuleDump [--json out] <module> ...");
                    return 0;
                }
                else
                    inputs.Add(args[i]);
            }

            if (sincCount >= 0)
            {
                DumpSinc(sincCount);
                return 0;
            }

            if (inputs.Count == 0)
            {
                Console.WriteLine("usage: ModuleDump [--json out] <module> ...");
                return 2;
            }

            if (extractUmxPath != null)
            {
                byte[] raw = File.ReadAllBytes(inputs[0]);
                if (!UmxContainer.TryExtract(raw, out byte[] moduleData))
                {
                    Console.WriteLine("not a UMX container");
                    return 1;
                }
                File.WriteAllBytes(extractUmxPath, moduleData);
                Console.WriteLine($"extracted {moduleData.Length} bytes to {extractUmxPath}");
                return 0;
            }

            if (patternsDirectory != null)
                Directory.CreateDirectory(patternsDirectory);

            foreach (string input in inputs)
            {
                CSoundFile snd = TrackerLoader.LoadFromFile(input);
                Dump(input, snd);
                if (jsonPath != null)
                    File.WriteAllText(jsonPath, JsonSerializer.Serialize(ToSummary(input, snd), new JsonSerializerOptions { WriteIndented = true }));
                if (patternsDirectory != null)
                    WritePatterns(snd, Path.Combine(patternsDirectory, Path.GetFileName(input) + ".patterns.bin"));
                if (showPattern >= 0 && showRow >= 0)
                    ShowRow(snd, showPattern, showRow);
                if (frameStart >= 0)
                    DumpFrames(snd, frameStart, frameEnd, frameCh, soloCh, frameRate);
                if (tickTracePath != null)
                    WriteTickTrace(snd, tickTracePath, traceTicks);
                if (stateRows >= 0)
                    WriteState(snd, stateRows);
                if (printDuration)
                {
                    using var module = LibOpenMPT.Module.LoadFromFile(input);
                    Console.WriteLine($"duration: {module.DurationSeconds:0.000} s");
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("module-dump: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    private static void DumpFrames(CSoundFile snd, int start, int end, int ch, int soloCh = -1, int rate = 48000)
    {
        snd.InitPlayback(rate, 2);
        if (soloCh >= 0)
        {
            for (int c = 0; c < snd.m_PlayState.Chn.Length; c++)
            {
                if (c != soloCh)
                    snd.m_PlayState.Chn[c].dwFlags |= ChannelFlags.CHN_MUTE;
            }
        }
        var buffer = new float[2];
        for (int f = 0; f < end; f++)
        {
            if (snd.Read(1, buffer) == 0)
                break;
            if (f + 1 < start)
                continue;
            ModChannel c = snd.m_PlayState.Chn[ch];
            Console.WriteLine(
                $"F {f + 1} ord={snd.m_PlayState.m_nCurrentOrder} pat={snd.m_PlayState.m_nPattern} row={snd.m_PlayState.m_nRow} tick={snd.m_PlayState.m_nTickCount} ch={ch} period={c.nPeriod} inc={c.increment.GetRaw()} pos={c.position.GetRaw()} lv={c.leftVol} nl={c.newLeftVol} nR={c.newRightVol} rl={c.rampLeftVol} nr={c.nRampLength} rpan={c.nRealPan} vol={c.nVolume} vp={c.nVibratoPos} vs={c.nVibratoSpeed} vd={c.nVibratoDepth} vt={c.nVibratoType} iv={c.nInsVol} ofv={c.nOldFineVolUpDown} pno={c.prevNoteOffset} c5={c.nC5Speed} venv={c.VolEnv.nEnvPosition} vval={(c.pModInstrument != null ? c.pModInstrument.VolEnv.GetValueFromPosition((int)c.VolEnv.nEnvPosition, 256) : -1)} penv={c.PitchEnv.nEnvPosition} ppos={c.PanEnv.nEnvPosition} pval={(c.pModInstrument != null ? c.pModInstrument.PanEnv.GetValueFromPosition((int)c.PanEnv.nEnvPosition, 64) : -1)} len={c.nLength} flags={(uint)c.dwFlags:x8} rn={c.rowCommand.note} ri={c.rowCommand.instr} nnote={c.nNote} nnew={c.nNewNote} nins={c.nNewIns} swap={c.swapSampleIndex} ins={(c.pModInstrument == null ? -1 : snd.Instruments.IndexOf(c.pModInstrument))} val={buffer[0].ToString("R", System.Globalization.CultureInfo.InvariantCulture)} smp={(c.pModSample == null ? -1 : snd.Samples.IndexOf(c.pModSample))}");
        }
    }

    private static void DumpSinc(int n)
    {
        for (int i = 0; i < n; i++)
            Console.WriteLine($"K {i} {CResampler.GKaiserSinc[i]}");
        for (int i = 0; i < n; i++)
            Console.WriteLine($"D2 {i} {CResampler.GDownsample2x[i]}");
        for (int i = 0; i < n; i++)
            Console.WriteLine($"D13 {i} {CResampler.GDownsample13x[i]}");
    }

    private static void Dump(string path, CSoundFile snd)
    {
        Console.WriteLine("file: " + Path.GetFileName(path));
        Console.WriteLine("type: " + snd.GetType() + ", title: " + snd.m_songName);
        Console.WriteLine($"channels: {snd.GetNumChannels()}, orders: {snd.Order.Current.Count}, patterns: {snd.GetNumPatterns()}, samples: {snd.GetNumSamples()}, instruments: {snd.GetNumInstruments()}");
        Console.WriteLine($"flags: {snd.m_SongFlags}; tempo-on-second-tick={snd.m_playBehaviour[(int)PlayBehaviour.kMODTempoOnSecondTick]}; pt-mode={(snd.m_SongFlags & SongFlags.SONG_PT_MODE) != 0}");
        Console.WriteLine($"tempo: mode={snd.m_nTempoMode} rows/beat={snd.m_nDefaultRowsPerBeat} rows/measure={snd.m_nDefaultRowsPerMeasure} swing={snd.m_tempoSwing.Count}");
        Console.WriteLine("order: " + string.Join(",", snd.Order.Current.GetRange(0, Math.Min(snd.Order.Current.Count, 64))));

        long totalCells = 0;
        long usedCells = 0;
        for (int p = 0; p < snd.Patterns.Count; p++)
        {
            Pattern pattern = snd.Patterns[p];
            totalCells += (long)pattern.Rows * pattern.Channels;
            foreach (var command in pattern.Commands)
            {
                if (!command.IsEmpty())
                    usedCells++;
            }
        }
        Console.WriteLine($"pattern cells: {usedCells}/{totalCells}");

        for (int i = 1; i <= snd.GetNumSamples(); i++)
        {
            ModSample sample = snd.Samples[i];
            if (sample.nLength == 0 && !sample.HasSampleData())
                continue;
            string hash = HashSample(sample);
            Console.WriteLine(
                $"  smp {i,2}: len {sample.nLength,7} loop {sample.nLoopStart,7}-{sample.nLoopEnd,-7} vol {sample.nVolume,3} pan {sample.nPan,3} fine {sample.nFineTune,4} rel {sample.RelativeTone,3} vib {sample.nVibType}/{sample.nVibSweep}/{sample.nVibDepth}/{sample.nVibRate} flags {sample.uFlags} sha {hash.Substring(0, 16)} fnv {FnvSample(sample):x16}");
        }

        for (int i = 1; i <= snd.GetNumInstruments(); i++)
        {
            ModInstrument? ins = i < snd.Instruments.Count ? snd.Instruments[i] : null;
            if (ins == null)
                continue;
            Console.WriteLine(
                $"  ins {i,2}: pan {ins.nPan,3} flags {ins.dwFlags} gvol {ins.nGlobalVol,3} nna {ins.nNNA,2} fade {ins.nFadeOut,5} key0 {ins.Keyboard[0],3} volenv {ins.VolEnv.dwFlags} nodes {ins.VolEnv.Count} name {ins.name}");
        }
    }

    private static Dictionary<string, object?> ToSummary(string path, CSoundFile snd)
    {
        var samples = new List<Dictionary<string, object?>>();
        for (int i = 1; i <= snd.GetNumSamples(); i++)
        {
            ModSample sample = snd.Samples[i];
            samples.Add(new Dictionary<string, object?>
            {
                ["index"] = i,
                ["name"] = i < snd.SampleNames.Count ? snd.SampleNames[i] : string.Empty,
                ["length"] = sample.nLength,
                ["loop_start"] = sample.nLoopStart,
                ["loop_end"] = sample.nLoopEnd,
                ["sustain_start"] = sample.nSustainStart,
                ["sustain_end"] = sample.nSustainEnd,
                ["volume"] = sample.nVolume,
                ["global_volume"] = sample.nGlobalVol,
                ["finetune"] = sample.nFineTune,
                ["relative_tone"] = sample.RelativeTone,
                ["c5speed"] = sample.nC5Speed,
                ["flags"] = sample.uFlags.ToString(),
                ["sha256"] = HashSample(sample),
            });
        }

        return new Dictionary<string, object?>
        {
            ["file"] = Path.GetFileName(path),
            ["type"] = snd.GetType().ToString(),
            ["title"] = snd.m_songName,
            ["channels"] = snd.GetNumChannels(),
            ["orders"] = snd.Order.Current.Count,
            ["patterns"] = snd.GetNumPatterns(),
            ["samples"] = snd.GetNumSamples(),
            ["instruments"] = snd.GetNumInstruments(),
            ["order_list"] = snd.Order.Current.ToArray(),
            ["sample_preamp"] = snd.m_nSamplePreAmp,
            ["song_flags"] = snd.m_SongFlags.ToString(),
            ["sample_details"] = samples,
        };
    }

    private static void WriteTickTrace(CSoundFile snd, string path, int ticks)
    {
        snd.InitPlayback(48000, 2);
        using var writer = new StreamWriter(path);
        writer.WriteLine("frame,order,pattern,row,speed,tempo,position_seconds");
        int lastOrder = int.MinValue;
        int lastPattern = int.MinValue;
        int lastRow = int.MinValue;
        int lastSpeed = int.MinValue;
        double lastTempo = double.MinValue;
        for (int tick = 0; tick < ticks; tick++)
        {
            if (!snd.AdvanceTick())
                break;
            int order = (int)snd.CurrentOrder;
            int pattern = (int)snd.CurrentPattern;
            int row = (int)snd.CurrentRow;
            int speed = (int)snd.CurrentSpeed;
            double tempo = snd.CurrentTempo.ToDouble();
            if (order == lastOrder && pattern == lastPattern && row == lastRow && speed == lastSpeed && tempo == lastTempo)
                continue;
            writer.Write(snd.RenderedFrames);
            writer.Write(',');
            writer.Write(order);
            writer.Write(',');
            writer.Write(pattern);
            writer.Write(',');
            writer.Write(row);
            writer.Write(',');
            writer.Write(speed);
            writer.Write(',');
            writer.Write(tempo.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            writer.Write(',');
            writer.WriteLine(snd.PositionSeconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            lastOrder = order;
            lastPattern = pattern;
            lastRow = row;
            lastSpeed = speed;
            lastTempo = tempo;
        }
    }

    private static void ShowRow(CSoundFile snd, int patternIndex, int row)
    {
        if (patternIndex < 0 || patternIndex >= snd.Patterns.Count)
            return;
        Pattern pattern = snd.Patterns[patternIndex];
        if (row < 0 || row >= pattern.Rows)
            return;
        Console.WriteLine($"pattern {patternIndex} row {row}:");
        for (int ch = 0; ch < pattern.Channels; ch++)
        {
            ModCommand m = pattern.GetCommand((uint)row, (ushort)ch);
            if (!m.IsEmpty())
                Console.WriteLine($"  ch{ch}: note={m.note} instr={m.instr} volcmd={m.volcmd} vol={m.vol} cmd={m.command} param=0x{m.param:x2}");
        }
    }

    private static void WriteState(CSoundFile snd, int maxRows)
    {
        snd.InitPlayback(48000, 2);
        Console.WriteLine($"type={(int)snd.GetType()} speed={snd.Order.Current.DefaultSpeed} tempo={snd.Order.Current.DefaultTempo.GetRaw()} orders={snd.Order.Current.Count} patterns={snd.GetNumPatterns()} samples={snd.GetNumSamples()}");
        var ps = snd.m_PlayState;
        for (int tick = 0; tick < 200000; tick++)
        {
            if (!snd.AdvanceTick())
                break;
            if (ps.m_nTickCount != 0)
                continue;
            Console.WriteLine($"ROW order={ps.m_nCurrentOrder} pat={ps.m_nPattern} row={ps.m_nRow} speed={ps.m_nMusicSpeed} tempo={ps.m_nMusicTempo.GetRaw()}");
            for (ushort ch = 0; ch < snd.m_PlayState.Chn.Length; ch++)
            {
                ModChannel c = ps.Chn[ch];
                if (c.nLength != 0 || c.nPeriod != 0 || c.rowCommand.IsNote() || c.rowCommand.command != EffectCommand.CMD_NONE)
                {
                    Console.WriteLine(
                        $"ch{ch} period={c.nPeriod} pos={c.position.GetRaw()} len={c.nLength} loop={c.nLoopStart}..{c.nLoopEnd} flags={(uint)c.dwFlags:x8} vol={c.nVolume} gvol={c.nGlobalVol} ivol={c.nInsVol} pan={c.nPan} inc={c.increment.GetRaw()} left={c.leftVol} right={c.rightVol} newL={c.newLeftVol} newR={c.newRightVol} ramp={c.nRampLength} lr={c.leftRamp} rr={c.rightRamp} rl={c.rampLeftVol} rr2={c.rampRightVol} filt={c.nCutOff} res={c.nResonance} A0={c.nFilter_A0} B0={c.nFilter_B0} B1={c.nFilter_B1} HP={c.nFilter_HP} y0={c.nFilter_Y0[0]},{c.nFilter_Y0[1]} y1={c.nFilter_Y1[0]},{c.nFilter_Y1[1]}");
                }
            }
            if ((int)ps.m_nRow >= maxRows)
                break;
        }
    }

    private static void WritePatterns(CSoundFile snd, string path)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var writer = new BinaryWriter(stream);
        writer.Write(new[] { (byte)'L', (byte)'M', (byte)'P', (byte)'P' });
        writer.Write(1);
        writer.Write(snd.GetNumPatterns());
        writer.Write((int)snd.GetNumChannels());
        for (int patternIndex = 0; patternIndex < snd.GetNumPatterns(); patternIndex++)
        {
            Pattern? pattern = patternIndex < snd.Patterns.Count ? snd.Patterns[patternIndex] : null;
            int rows = pattern != null ? (int)pattern.Rows : 0;
            writer.Write(rows);
            for (int row = 0; row < rows; row++)
            {
                for (int channel = 0; channel < snd.GetNumChannels(); channel++)
                {
                    ModCommand command = default;
                    if (pattern != null && row < pattern.Rows && channel < pattern.Channels)
                        command = pattern.GetCommand((uint)row, (ushort)channel);
                    writer.Write(command.note);
                    writer.Write(command.instr);
                    writer.Write((byte)command.volcmd);
                    writer.Write(command.vol);
                    writer.Write((byte)command.command);
                    writer.Write(command.param);
                }
            }
        }
    }

    private static ulong FnvSample(ModSample sample)
    {
        ulong h = 1469598103934665603UL;
        if (sample.Data8 != null)
        {
            foreach (sbyte b in sample.Data8)
            {
                h ^= unchecked((byte)b);
                h *= 1099511628211UL;
            }
        }
        else if (sample.Data16 != null)
        {
            foreach (short s in sample.Data16)
            {
                h ^= (byte)(s & 0xFF);
                h *= 1099511628211UL;
                h ^= (byte)((s >> 8) & 0xFF);
                h *= 1099511628211UL;
            }
        }
        return h;
    }

    private static string HashSample(ModSample sample)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        if (sample.Data8 != null)
        {
            var bytes = new byte[sample.Data8.Length];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = unchecked((byte)sample.Data8[i]);
            hash.AppendData(bytes);
        }
        else if (sample.Data16 != null)
        {
            hash.AppendData(MemoryMarshal.AsBytes(sample.Data16.AsSpan()));
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
