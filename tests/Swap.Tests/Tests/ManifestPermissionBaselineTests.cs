using System.Text.Json.Nodes;
using Xunit;

namespace DuoSwap.Tests;

/// <summary>
/// Baseline guard for the N3 manifest permission tightening work.
///
/// The broad contracts below currently ship with `*:*`. When their call-graph
/// inventory is complete and their manifests are narrowed, update the expected
/// permission set here in the same commit. This keeps permission changes
/// explicit and prevents an accidental broad/narrow drift.
/// </summary>
public class ManifestPermissionBaselineTests
{
    private const string ContractManagementHash =
        "0xfffdc93764dbaddd97c48f252a53ea4643faa3fd";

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
    public void Launchpad_PermissionsStayNarrow()
    {
        var manifest = LoadManifest("DuoLaunchpad");
        var permissions = Permissions(manifest);

        Assert.Equal(2, permissions.Count);

        var management = permissions[0]!.AsObject();
        Assert.Equal(ContractManagementHash, management["contract"]?.GetValue<string>());
        Assert.Equal(
            new[] { "getContract" },
            management["methods"]?.AsArray().Select(v => v!.GetValue<string>()));

        var payment = permissions[1]!.AsObject();
        Assert.Equal("*", payment["contract"]?.GetValue<string>());
        Assert.Equal(
            new[] { "onNEP17Payment" },
            payment["methods"]?.AsArray().Select(v => v!.GetValue<string>()));

        Assert.Empty(manifest["trusts"]?.AsArray() ?? new JsonArray());
    }

    [Fact]
    public void BroadContracts_CurrentPermissionsAreWildcardAll()
    {
        // These are the contracts waiting for a full external-call inventory.
        // Update this test when each manifest is narrowed.
        foreach (var contract in new[]
                 {
                     "DuoBondingCurve",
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
