using System.Text.Json.Nodes;
using Xunit;

namespace DuoSwap.Tests;

/// <summary>
/// Baseline guard for N3 manifest permissions.
///
/// Current policy keeps every contract on `*:*`; manifest permissions are not
/// a defense against malicious callees. If a concrete attack chain makes a
/// narrowed permission necessary, update this test in the same commit so the
/// change is deliberate and auditable.
/// </summary>
public class ManifestPermissionBaselineTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SwapFactory", "DuoSwapFactory.cs")) &&
                File.Exists(Path.Combine(dir.FullName, "Launchpad", "DuoLaunchpad.cs")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            "Repository root not found from " + AppContext.BaseDirectory);
    }

    private static string ContractFolder(string contract) => contract switch
    {
        "DuoBondingCurve" => "BondingCurve",
        "DuoLaunchpad" => "Launchpad",
        "DuoSwapFactory" => "SwapFactory",
        "DuoSwapPair" => "SwapPair",
        "DuoSwapRouter" => "SwapRouter",
        _ => contract,
    };

    private static JsonObject LoadManifest(string contract)
    {
        var path = Path.Combine(
            FindRepoRoot(),
            ContractFolder(contract),
            "bin",
            "sc",
            $"{contract}.manifest.json");
        Assert.True(File.Exists(path), $"{contract} manifest not found at {path} — build the contract first");
        return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    }

    private static JsonArray Permissions(JsonObject manifest) =>
        manifest["permissions"]?.AsArray() ?? new JsonArray();

    private static void AssertWildcardAll(JsonObject manifest)
    {
        var permissions = Permissions(manifest);
        var entry = Assert.Single(permissions).AsObject();
        Assert.Equal("*", entry["contract"]?.GetValue<string>());
        Assert.Equal("*", entry["methods"]?.GetValue<string>());
    }

    [Fact]
    public void AllContracts_CurrentPermissionsAreWildcardAll()
    {
        // Current policy: every contract keeps the broad manifest until a
        // concrete attack chain shows the permission gap is a necessary link.
        // Update this test when/if one manifest is narrowed.
        foreach (var contract in new[]
                 {
                     "DuoBondingCurve",
                     "DuoLaunchpad",
                     "DuoSwapFactory",
                     "DuoSwapPair",
                     "DuoSwapRouter",
                 })
        {
            var manifest = LoadManifest(contract);
            AssertWildcardAll(manifest);
            Assert.Empty(manifest["trusts"]?.AsArray() ?? new JsonArray());
        }
    }
}
