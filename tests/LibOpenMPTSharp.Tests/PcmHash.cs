using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using LibOpenMPT;

namespace LibOpenMPTSharp.Tests;

/// <summary>
/// Renders a module exactly like <c>tools/RenderWav</c> and hashes the raw PCM
/// that would be written to the WAV <c>data</c> chunk. This keeps the test and
/// <c>tools/golden.ps1</c> byte-compatible.
/// </summary>
internal static class PcmHash
{
    public static string Render(string path, GoldenProfile profile)
    {
        int frameChunk = profile.Chunk > 0 ? profile.Chunk : 4096;
        long maxFrames = profile.MaxSeconds > 0
            ? (long)Math.Ceiling(profile.MaxSeconds * (double)profile.Rate)
            : long.MaxValue;

        using var module = Module.LoadFromFile(path, profile.Rate);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        long totalFrames = 0;
        if (profile.Int16)
        {
            var buffer = new short[frameChunk * 2];
            while (totalFrames < maxFrames)
            {
                int wanted = (int)Math.Min(frameChunk, maxFrames - totalFrames);
                int frames = module.ReadInt16(buffer.AsSpan(0, wanted * 2));
                if (frames <= 0)
                    break;
                hash.AppendData(MemoryMarshal.AsBytes(buffer.AsSpan(0, frames * 2)));
                totalFrames += frames;
            }
        }
        else
        {
            var buffer = new float[frameChunk * 2];
            while (totalFrames < maxFrames)
            {
                int wanted = (int)Math.Min(frameChunk, maxFrames - totalFrames);
                int frames = module.Read(buffer.AsSpan(0, wanted * 2));
                if (frames <= 0)
                    break;
                for (int i = 0; i < frames * 2; i++)
                {
                    if (!float.IsFinite(buffer[i]))
                        throw new InvalidDataException($"{path} produced a non-finite sample at frame {totalFrames + i / 2}.");
                }
                hash.AppendData(MemoryMarshal.AsBytes(buffer.AsSpan(0, frames * 2)));
                totalFrames += frames;
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
