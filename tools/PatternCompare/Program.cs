using System;
using System.IO;

namespace LibOpenMPT.Tools.PatternCompare;

internal static class Program
{
    private sealed class Dump
    {
        public int Version;
        public int NumPatterns;
        public int NumChannels;
        public int[] Rows = Array.Empty<int>();
        public byte[][][] Cells = Array.Empty<byte[][]>();
    }

    private static readonly string[] FieldNames =
    {
        "note", "instrument", "volcmd", "volume", "command", "param",
    };

    private static int Main(string[] args)
    {
        try
        {
            bool requireExact = false;
            var inputs = new System.Collections.Generic.List<string>();
            foreach (string arg in args)
            {
                if (arg == "--require-exact")
                    requireExact = true;
                else if (arg == "--help" || arg == "-h")
                {
                    Console.WriteLine("usage: PatternCompare [--require-exact] <reference.bin> <candidate.bin>");
                    return 0;
                }
                else
                    inputs.Add(arg);
            }

            if (inputs.Count != 2)
            {
                Console.WriteLine("usage: PatternCompare [--require-exact] <reference.bin> <candidate.bin>");
                return 2;
            }

            Dump reference = ReadDump(inputs[0]);
            Dump candidate = ReadDump(inputs[1]);

            Console.WriteLine($"reference: {Path.GetFullPath(inputs[0])}: v{reference.Version}, {reference.NumPatterns} patterns x {reference.NumChannels} channels");
            Console.WriteLine($"candidate: {Path.GetFullPath(inputs[1])}: v{candidate.Version}, {candidate.NumPatterns} patterns x {candidate.NumChannels} channels");

            if (reference.Version != candidate.Version
                || reference.NumPatterns != candidate.NumPatterns
                || reference.NumChannels != candidate.NumChannels)
            {
                Console.WriteLine("header mismatch");
                return requireExact ? 2 : 0;
            }

            int differingCells = 0;
            int firstPattern = -1;
            int firstRow = -1;
            int firstChannel = -1;
            int firstField = -1;
            byte firstReference = 0;
            byte firstCandidate = 0;

            for (int pattern = 0; pattern < reference.NumPatterns; pattern++)
            {
                int referenceRows = reference.Rows[pattern];
                int candidateRows = candidate.Rows[pattern];
                if (referenceRows != candidateRows)
                {
                    if (firstPattern < 0)
                    {
                        firstPattern = pattern;
                        firstRow = -1;
                        firstChannel = -1;
                        firstField = -1;
                    }
                }

                int rows = Math.Min(referenceRows, candidateRows);
                if (referenceRows != candidateRows)
                    differingCells++;

                for (int row = 0; row < rows; row++)
                {
                    for (int channel = 0; channel < reference.NumChannels; channel++)
                    {
                        byte[] cellReference = reference.Cells[pattern][row * reference.NumChannels + channel];
                        byte[] cellCandidate = candidate.Cells[pattern][row * reference.NumChannels + channel];
                        for (int field = 0; field < 6; field++)
                        {
                            if (cellReference[field] != cellCandidate[field])
                            {
                                differingCells++;
                                if (firstPattern < 0)
                                {
                                    firstPattern = pattern;
                                    firstRow = row;
                                    firstChannel = channel;
                                    firstField = field;
                                    firstReference = cellReference[field];
                                    firstCandidate = cellCandidate[field];
                                }
                            }
                        }
                    }
                }

                if (referenceRows != candidateRows && firstPattern == pattern && firstRow < 0)
                {
                    Console.WriteLine($"pattern {pattern}: row count {referenceRows} vs {candidateRows}");
                }
            }

            if (differingCells == 0)
            {
                Console.WriteLine("exact: YES");
                return 0;
            }

            Console.WriteLine($"differing cells: {differingCells}");
            if (firstPattern >= 0)
            {
                if (firstRow < 0)
                    Console.WriteLine($"first diff: pattern {firstPattern} row count");
                else
                    Console.WriteLine($"first diff: pattern {firstPattern}, row {firstRow}, channel {firstChannel}, {FieldNames[firstField]} = {firstReference} vs {firstCandidate}");
            }

            return requireExact ? 2 : 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("pattern-compare: " + ex.Message);
            return 1;
        }
    }

    private static Dump ReadDump(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new BinaryReader(stream);
        string magic = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));
        if (magic != "LMPP")
            throw new InvalidDataException("not a pattern dump: " + path);

        var dump = new Dump
        {
            Version = reader.ReadInt32(),
            NumPatterns = reader.ReadInt32(),
            NumChannels = reader.ReadInt32(),
        };
        if (dump.NumPatterns < 0 || dump.NumPatterns > 65536 || dump.NumChannels < 0 || dump.NumChannels > 1024)
            throw new InvalidDataException("invalid dump header");

        dump.Rows = new int[dump.NumPatterns];
        dump.Cells = new byte[dump.NumPatterns][][];
        for (int pattern = 0; pattern < dump.NumPatterns; pattern++)
        {
            int rows = reader.ReadInt32();
            if (rows < 0 || rows > 65536)
                throw new InvalidDataException("invalid row count");
            dump.Rows[pattern] = rows;
            dump.Cells[pattern] = new byte[rows * dump.NumChannels][];
            for (int i = 0; i < dump.Cells[pattern].Length; i++)
                dump.Cells[pattern][i] = reader.ReadBytes(6);
        }

        return dump;
    }
}
