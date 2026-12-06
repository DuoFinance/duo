using System.Text.RegularExpressions;
using Xunit;

namespace DuoSwap.Tests;

/// <summary>
/// Drift tripwire for the manifest-permission inventory.
///
/// The expected sets below are the complete external-call inventory for the
/// four broad-permission contracts. Adding or removing a Contract.Call / GAS /
/// ContractManagement call must update this test and the inventory in
/// refactor.md before the manifest is narrowed.
/// </summary>
public class ExternalCallInventoryTests
{
    private sealed record Expected(
        string[] ContractCalls,
        string[] GasCalls,
        string[] ContractManagementCalls);

    private static readonly Dictionary<string, Expected> Inventory = new()
    {
        ["BondingCurve"] = new(
            ContractCalls: new[]
            {
                "addLiquidity",
                "getDeployFee",
                "getFeeTo",
                "getPairHash",
                "getReserve0",
                "getReserve1",
                "mint",
                "transfer",
            },
            GasCalls: new[] { "Transfer" },
            ContractManagementCalls: new[] { "Deploy", "GetMinimumDeploymentFee" }),
        ["SwapFactory"] = new(
            ContractCalls: new[] { "claimGASFrombNEO", "symbol" },
            GasCalls: new[] { "BalanceOf", "Transfer" },
            ContractManagementCalls: new[] { "Deploy", "GetMinimumDeploymentFee" }),
        ["SwapPair"] = new(
            ContractCalls: new[]
            {
                "balanceOf",
                "getBNeo",
                "getFeeTo",
                "isSaleToken",
                "onNEP17Payment",
                "transfer",
            },
            GasCalls: new[] { "BalanceOf", "Transfer" },
            ContractManagementCalls: new[] { "GetContract" }),
        ["SwapRouter"] = new(
            ContractCalls: new[]
            {
                "approvedTransfer",
                "balanceOf",
                "burn",
                "getPairHash",
                "getReserves",
                "mint",
                "swap",
                "transfer",
            },
            GasCalls: Array.Empty<string>(),
            ContractManagementCalls: new[] { "GetContract" }),
    };

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "BondingCurve")) &&
                Directory.Exists(Path.Combine(dir.FullName, "SwapFactory")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            "Repository root not found from " + AppContext.BaseDirectory);
    }

    private static string ReadContractSource(string folder)
    {
        var dir = Path.Combine(FindRepoRoot(), folder);
        return string.Join(
            "\n",
            Directory.GetFiles(dir, "*.cs", SearchOption.TopDirectoryOnly)
                .OrderBy(f => f)
                .Select(File.ReadAllText));
    }

    private static string[] ExtractMethods(string source, string pattern)
    {
        return Regex.Matches(source, pattern)
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToArray();
    }

    [Fact]
    public void ExternalCallInventory_MatchesSource()
    {
        foreach (var (folder, expected) in Inventory)
        {
            var source = ReadContractSource(folder);
            var calls = ExtractMethods(
                source,
                @"Contract\.Call\s*\([\s\S]*?""([A-Za-z_][A-Za-z0-9_]*)""");
            var gas = ExtractMethods(source, @"\bGAS\.([A-Za-z_][A-Za-z0-9_]*)")
                .Where(m => m != "Hash")
                .ToArray();
            var management = ExtractMethods(
                source,
                @"ContractManagement\.([A-Za-z_][A-Za-z0-9_]*)");

            Assert.Equal(expected.ContractCalls.OrderBy(v => v), calls);
            Assert.Equal(expected.GasCalls.OrderBy(v => v), gas);
            Assert.Equal(expected.ContractManagementCalls.OrderBy(v => v), management);
        }
    }
}
