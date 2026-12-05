using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace DuoBondingCurveTests;

/// <summary>
/// Guards the hand-embedded DuoLaunchpad artifacts inside DuoBondingCurve.Helper.cs
/// against drift from the compiled Launchpad build outputs:
///   1. GetLaunchpadNef() byte blob must equal Launchpad/bin/sc/DuoLaunchpad.nef.
///   2. The full manifest built by BuildImmutableTokenManifest must equal
///      Launchpad/bin/sc/DuoLaunchpad.manifest.json for every field except the
///      runtime token name and deployment-specific `extra`.
/// If either check fails, recompile Launchpad and sync the embedded copies.
/// </summary>
public class ArtifactConsistencyTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "BondingCurve", "DuoBondingCurve.Helper.cs")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Launchpad")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException(
            "Repository root not found (looking for BondingCurve/DuoBondingCurve.Helper.cs) from " +
            AppContext.BaseDirectory);
    }

    private static string HelperSourcePath =>
        Path.Combine(FindRepoRoot(), "BondingCurve", "DuoBondingCurve.Helper.cs");

    private static byte[] ExtractEmbeddedNefBytes(string helperSource)
    {
        var start = helperSource.IndexOf("GetLaunchpadNef()", StringComparison.Ordinal);
        Assert.True(start >= 0, "GetLaunchpadNef not found in DuoBondingCurve.Helper.cs");

        var bodyStart = helperSource.IndexOf('{', start);
        var bodyEnd = helperSource.IndexOf("};", bodyStart, StringComparison.Ordinal);
        Assert.True(bodyStart >= 0 && bodyEnd > bodyStart, "GetLaunchpadNef body not found");

        var body = helperSource[bodyStart..bodyEnd];
        var matches = Regex.Matches(body, @"0x[0-9a-fA-F]{2}");
        Assert.True(matches.Count > 0, "No hex bytes found in GetLaunchpadNef body");

        return matches.Select(m => Convert.ToByte(m.Value[2..], 16)).ToArray();
    }

    private static JsonObject ExtractEmbeddedManifest(string helperSource)
    {
        const string marker = "return \"{\\\"name\\\":\\\"";
        var start = helperSource.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, "embedded Launchpad manifest return not found in DuoBondingCurve.Helper.cs");
        start += "return ".Length;

        var end = helperSource.IndexOf(';', start);
        Assert.True(end > start, "end of embedded Launchpad manifest return not found");

        var expression = helperSource[start..end];
        var fragments = Regex.Matches(expression, @"""(?:\\.|[^""\\])*""")
            .Select(match => match.Value[1..^1].Replace("\\\"", "\""))
            .ToArray();
        Assert.Equal(3, fragments.Length); // name and extra are concatenated at runtime.

        // The runtime name is the sale token name; `extra` carries project
        // metadata and is compared separately (its static Sourcecode field).
        var manifest = fragments[0] + "Launchpad-PLACEHOLDER" + fragments[1] + "{}" + fragments[2];
        return JsonNode.Parse(manifest)!.AsObject();
    }

    private static JsonObject LoadLaunchpadArtifactManifest()
    {
        var path = Path.Combine(FindRepoRoot(), "Launchpad", "bin", "sc", "DuoLaunchpad.manifest.json");
        Assert.True(File.Exists(path), $"Launchpad manifest not found at {path} — build Launchpad first");
        return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    }

    [Fact]
    public void EmbeddedNef_MatchesLaunchpadBuildOutput()
    {
        var nefPath = Path.Combine(FindRepoRoot(), "Launchpad", "bin", "sc", "DuoLaunchpad.nef");
        Assert.True(File.Exists(nefPath), $"Launchpad NEF not found at {nefPath} — build Launchpad first");

        var artifact = File.ReadAllBytes(nefPath);
        var embedded = ExtractEmbeddedNefBytes(File.ReadAllText(HelperSourcePath));

        Assert.Equal(artifact.Length, embedded.Length);
        for (int i = 0; i < artifact.Length; i++)
        {
            if (artifact[i] != embedded[i])
                Assert.Fail($"NEF byte mismatch at index {i}: embedded 0x{embedded[i]:X2} vs artifact 0x{artifact[i]:X2}. " +
                            "Recompile Launchpad and sync GetLaunchpadNef() in DuoBondingCurve.Helper.cs.");
        }
    }

    [Fact]
    public void EmbeddedManifest_MatchesLaunchpadBuildOutput()
    {
        var helperSource = File.ReadAllText(HelperSourcePath);
        var embedded = ExtractEmbeddedManifest(helperSource);
        var artifact = LoadLaunchpadArtifactManifest();
        var artifactExtra = artifact["extra"]?.AsObject();

        // The runtime name is the sale token name, and `extra` is assembled
        // per sale (description/social links). Every security-relevant field
        // must match exactly: groups, features, supported standards, full ABI,
        // permissions and trusts.
        embedded.Remove("name");
        artifact.Remove("name");
        embedded.Remove("extra");
        artifact.Remove("extra");

        Assert.True(
            JsonNode.DeepEquals(embedded, artifact),
            "Embedded Launchpad manifest differs from Launchpad/bin/sc/DuoLaunchpad.manifest.json.\n" +
            "Embedded:\n" + embedded.ToJsonString() + "\n" +
            "Artifact:\n" + artifact.ToJsonString() + "\n" +
            "Recompile Launchpad and sync BuildImmutableTokenManifest in DuoBondingCurve.Helper.cs.");

        // `extra` is runtime-built; its static Sourcecode field must still
        // match the audited build.
        Assert.Equal(
            "http://github.com/DuoFinance/Duo.git",
            artifactExtra?["Sourcecode"]?.GetValue<string>());
        Assert.Contains(
            "\\\"Sourcecode\\\":\\\"http://github.com/DuoFinance/Duo.git\\\"",
            helperSource);
    }
}
