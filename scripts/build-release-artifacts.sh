#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

# The artifact tests read the shared bin/sc output, so a Debug build after a
# Release build can silently change what is under test. Rebuild every embedded
# artifact from a clean Release build immediately before running the artifact
# tests.
for project in SwapPair Launchpad SwapFactory SwapRouter BondingCurve; do
  rm -rf "$project/bin/sc"
done

# Order matters: SwapFactory embeds the Pair artifact; BondingCurve embeds the
# Launchpad artifact.
dotnet build SwapPair/DuoSwapPair.csproj -c Release
dotnet build Launchpad/DuoLaunchpad.csproj -c Release
dotnet build SwapFactory/DuoSwapFactory.csproj -c Release
dotnet build SwapRouter/DuoSwapRouter.csproj -c Release
dotnet build BondingCurve/DuoBondingCurve.csproj -c Release

dotnet test tests/Swap.Tests/DuoSwap.Tests.csproj -c Release \
  --filter FullyQualifiedName~PairArtifactConsistencyTests
dotnet test tests/BondingCurveTests/DuoBondingCurveTests.csproj -c Release \
  --filter FullyQualifiedName~ArtifactConsistencyTests
