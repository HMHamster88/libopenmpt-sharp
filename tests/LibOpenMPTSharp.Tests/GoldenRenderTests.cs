using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace LibOpenMPTSharp.Tests;

/// <summary>
/// Native-free regression gate: every file in the in-repo corpus must render to
/// the pinned managed PCM hash for both canonical profiles.
/// </summary>
[Trait("Category", "Golden")]
public sealed class GoldenRenderTests
{
    [Theory]
    [MemberData(nameof(GoldenCases))]
    public void ManagedRenderMatchesGoldenHash(string profile, string key, string expectedHash)
    {
        Assert.True(TestPaths.Manifest.Profiles.TryGetValue(profile, out GoldenProfile? settings),
            "Golden manifest is missing the profile '" + profile + "'.");
        Assert.NotNull(settings);

        string path = TestPaths.ResolveCorpusKey(key);
        string actual = PcmHash.Render(path, settings!);

        Assert.True(
            string.Equals(expectedHash, actual, StringComparison.Ordinal),
            $"Hash mismatch for {key} [{profile}]{Environment.NewLine}"
            + $"  expected {expectedHash}{Environment.NewLine}"
            + $"  actual   {actual}{Environment.NewLine}"
            + "If the rendering change is intentional, regenerate tests/golden/corpus-hashes.json "
            + "with tools/golden.ps1 -KeyBy RelativePath -Update.");
    }

    private static readonly HashSet<string> ModuleExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mod", ".s3m", ".xm", ".it", ".umx",
    };

    [Fact]
    public void ManifestCoversEveryCorpusFile()
    {
        string[] corpusFiles = Directory
            .EnumerateFiles(TestPaths.CorpusRoot, "*", SearchOption.AllDirectories)
            .Where(path => ModuleExtensions.Contains(Path.GetExtension(path)))
            .Select(path => Path.GetRelativePath(TestPaths.CorpusRoot, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        foreach (string profile in TestPaths.Manifest.Profiles.Keys)
        {
            Assert.True(TestPaths.Manifest.Hashes.TryGetValue(profile, out Dictionary<string, string>? hashes),
                "Golden manifest has no hashes for profile '" + profile + "'.");
            Assert.NotNull(hashes);

            string[] missing = corpusFiles.Except(hashes!.Keys, StringComparer.Ordinal).ToArray();
            string[] extra = hashes.Keys.Except(corpusFiles, StringComparer.Ordinal).ToArray();

            Assert.True(missing.Length == 0,
                $"Profile '{profile}' is missing corpus files: {string.Join(", ", missing)}");
            Assert.True(extra.Length == 0,
                $"Profile '{profile}' references files that are not in corpus/: {string.Join(", ", extra)}");
        }
    }

    public static IEnumerable<object[]> GoldenCases()
    {
        foreach (string profile in TestPaths.Manifest.Profiles.Keys.OrderBy(key => key, StringComparer.Ordinal))
        {
            if (!TestPaths.Manifest.Hashes.TryGetValue(profile, out Dictionary<string, string>? hashes))
                continue;

            foreach (KeyValuePair<string, string> entry in hashes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                yield return new object[] { profile, entry.Key, entry.Value };
            }
        }
    }
}
