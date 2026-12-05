using System.Numerics;
using Xunit;
using Neo;
using Neo.Network.P2P.Payloads;
using Neo.SmartContract;
using Neo.SmartContract.Testing;

namespace DuoSwap.Tests;

using static TestUtils;

/// <summary>
/// DUO-2026-004: the Router only works when the signer's witness can reach the
/// nested token transfers. CalledByEntry fails; a minimal CustomContracts set
/// (Router + input tokens + pair) succeeds. The contract cannot inspect the
/// witness scope itself, so Global also succeeds on-chain — the frontend must
/// still forbid Global and use the minimal CustomContracts set.
/// </summary>
public class RouterWitnessScopeTests
{
    private readonly TestEngine _engine;
    private readonly UInt160 _factoryHash;
    private readonly UInt160 _routerHash;
    private readonly UInt160 _tokenA;
    private readonly UInt160 _tokenB;
    private readonly UInt160 _pairHash;

    public RouterWitnessScopeTests()
    {
        _engine = CreateEngine();

        var (factoryNef, factoryManifest) = LoadContract("DuoSwapFactory");
        _factoryHash = DeployContract(_engine, factoryNef, factoryManifest, Owner);

        var (routerNef, routerManifest) = LoadContract("DuoSwapRouter");
        _routerHash = DeployContract(_engine, routerNef, routerManifest, new object[] { _factoryHash });

        Invoke(_engine, _factoryHash, "setRouter", _routerHash);
        Invoke(_engine, _factoryHash, "setBonding", Bonding);

        var (tokenNef, tokenManifestA) = LoadContract("TestToken");
        tokenManifestA.Name = "TestTokenA";
        _tokenA = DeployContract(_engine, tokenNef, tokenManifestA, null);

        var (_, tokenManifestB) = LoadContract("TestToken");
        tokenManifestB.Name = "TestTokenB";
        _tokenB = DeployContract(_engine, tokenNef, tokenManifestB, null);

        Invoke(_engine, _tokenA, "initialise", Owner);
        Invoke(_engine, _tokenB, "initialise", Owner);

        // Fund Owner with GAS from the validators, then deploy the pair through
        // the factory (the Router only routes against an existing pair here).
        var gasHash = _engine.Native.GAS.Hash;
        var validatorsList = _engine.ProtocolSettings.StandbyValidators;
        var m = validatorsList.Count - (validatorsList.Count - 1) / 3;
        var validatorsScript = Contract.CreateMultiSigRedeemScript(m, validatorsList.ToArray());
        var validatorsAddr = validatorsScript.ToScriptHash();
        var deployFee = Invoke(_engine, _factoryHash, "getDeployFee").GetInteger();
        _engine.SetTransactionSigners(WitnessScope.Global, validatorsAddr, Owner);
        Invoke(_engine, gasHash, "transfer", validatorsAddr, Owner, deployFee, null);

        _engine.SetTransactionSigners(WitnessScope.Global, Owner);
        var pairData = new ContractParameter(ContractParameterType.Array)
        {
            Value = new ContractParameter[]
            {
                new(ContractParameterType.Hash160) { Value = _tokenA },
                new(ContractParameterType.Hash160) { Value = _tokenB },
            }
        };
        var gasScript = gasHash.MakeScript(
            "transfer",
            new ContractParameter(ContractParameterType.Hash160) { Value = Owner },
            new ContractParameter(ContractParameterType.Hash160) { Value = _factoryHash },
            new ContractParameter(ContractParameterType.Integer) { Value = deployFee },
            pairData);
        _engine.Execute(gasScript);

        var pairResult = Invoke(_engine, _factoryHash, "getPairHash", _tokenA, _tokenB);
        _pairHash = new UInt160(pairResult.GetSpan());
    }

    private void UseScope(WitnessScope scope)
    {
        _engine.SetTransactionSigners(scope, Owner);
        if (scope == WitnessScope.CustomContracts)
        {
            _engine.Transaction.Signers[0].AllowedContracts = new[]
            {
                _routerHash,
                _tokenA,
                _tokenB,
                _pairHash,
            };
        }
    }

    private void AddLiquidity()
    {
        Invoke(
            _engine,
            _routerHash,
            "addLiquidity",
            Owner,
            _tokenA,
            _tokenB,
            1_000_000_000,
            1_000_000_000,
            0,
            0,
            long.MaxValue);
    }

    [Fact]
    public void AddLiquidity_CalledByEntry_Reverts()
    {
        UseScope(WitnessScope.CalledByEntry);
        var ex = Assert.ThrowsAny<Exception>(AddLiquidity);
        Assert.Contains("ASSERT", ex.Message);
    }

    [Fact]
    public void AddLiquidity_MinimalCustomContracts_Succeeds()
    {
        UseScope(WitnessScope.CustomContracts);
        AddLiquidity();

        var lp = Invoke(_engine, _pairHash, "balanceOf", Owner).GetInteger();
        Assert.True(lp > 0);
    }

    [Fact]
    public void AddLiquidity_Global_Succeeds_WalletMustWarn()
    {
        // Neo contracts cannot read the witness scope. This test documents the
        // on-chain behavior; the wallet is responsible for warning the user
        // about Global scope. The contract cannot and should not reject it.
        UseScope(WitnessScope.Global);
        AddLiquidity();

        var lp = Invoke(_engine, _pairHash, "balanceOf", Owner).GetInteger();
        Assert.True(lp > 0);
    }
}
