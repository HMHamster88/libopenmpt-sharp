using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace LibOpenMPTSharp.Tests;

/// <summary>
/// Locates the repository and the corpus golden manifest without relying on the
/// current working directory, so <c>dotnet test</c> works from any folder.
/// </summary>
internal static class TestPaths
{
    public static string RepoRoot { get; } = FindRepoRoot();

    public static string CorpusRoot => Path.Combine(RepoRoot, "corpus");

    public static GoldenManifest Manifest { get; } = LoadManifest();

    public static string ResolveCorpusKey(string key)
    {
        string relative = key.Replace('/', Path.DirectorySeparatorChar);
        string path = Path.Combine(CorpusRoot, relative);
        if (!File.Exists(path))
            throw new FileNotFoundException("Corpus file from the golden manifest is missing: " + key, path);
        return path;
    }

    private static GoldenManifest LoadManifest()
    {
        string path = Path.Combine(RepoRoot, "tests", "golden", "corpus-hashes.json");
        if (!File.Exists(path))
            throw new FileNotFoundException("Missing corpus golden manifest: " + path, path);

        using FileStream stream = File.OpenRead(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<GoldenManifest>(stream, options)
               ?? throw new InvalidDataException("Empty corpus golden manifest: " + path);
    }

    private static string FindRepoRoot()
    {
        string? overrideRoot = Environment.GetEnvironmentVariable("LIBOPENMPT_REPO_ROOT");
        if (!string.IsNullOrEmpty(overrideRoot))
            return Path.GetFullPath(overrideRoot);

        for (DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "corpus"))
                && File.Exists(Path.Combine(dir.FullName, "LibOpenMPTSharp.sln")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            "Could not locate the repository root from " + AppContext.BaseDirectory
            + ". Expected to find LibOpenMPTSharp.sln and corpus/, or set LIBOPENMPT_REPO_ROOT.");
    }
}

internal sealed class GoldenManifest
{
    public int Version { get; init; }
    public string? GeneratedBy { get; init; }
    public string? KeyBy { get; init; }
    public Dictionary<string, GoldenProfile> Profiles { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, Dictionary<string, string>> Hashes { get; init; } = new(StringComparer.Ordinal);
}

internal sealed class GoldenProfile
{
    public int Rate { get; init; }
    public bool Int16 { get; init; }
    public int Chunk { get; init; }
    public int MaxSeconds { get; init; }
}
