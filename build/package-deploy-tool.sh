#!/usr/bin/env bash
# The shared-hosting deploy tool (R-0022 FR-9) as single-file binaries for the operator's computer:
# buildinghub-deploy-<version>-linux-x64 and buildinghub-deploy-<version>-win-x64.exe in <out>.
# Usage: ./build/package-deploy-tool.sh <version> [out=artifacts/windows]
set -euo pipefail
cd "$(dirname "$0")/.."

version="${1:?usage: $0 <version> [out]}"
out="${2:-artifacts/windows}"
mkdir -p "$out"

for rid in linux-x64 win-x64; do
  echo "== Deploy tool, $rid"
  publish="$out/deploy-$rid"
  rm -rf "$publish"
  dotnet publish tools/BuildingHub.Deploy/BuildingHub.Deploy.csproj -c Release -r "$rid" --self-contained true \
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none \
    -p:Version="$version" -p:InformationalVersion="$version" -o "$publish"
  suffix=""; [[ "$rid" == win-* ]] && suffix=".exe"
  mv "$publish/buildinghub-deploy$suffix" "$out/buildinghub-deploy-$version-$rid$suffix"
  rm -rf "$publish"
done
ls -l "$out"/buildinghub-deploy-"$version"-*
