#!/usr/bin/env bash
# Builds the Windows package buildinghub-<version>-win-x64.zip (R-0022 FR-1, FR-7, ADR 0017): a self-contained
# win-x64 publish with the Windows SkiaSharp and HarfBuzzSharp libraries, the IIS web.config, the idempotent
# migration scripts of both engines, an example settings file and the licence files. Needs only the .NET SDK, so
# release.sh runs it in the SDK container after the full gate; it can also run on its own.
# Usage: ./build/package-windows.sh <version> [output folder, default artifacts/windows]
set -euo pipefail
cd "$(dirname "$0")/.."
version="${1:?usage: package-windows.sh <version> [output folder]}"
out="${2:-artifacts/windows}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
site="$out/site"
zip="$out/buildinghub-$version-win-x64.zip"
rm -rf "$site" "$zip"

echo "== Publish win-x64, self-contained"
dotnet publish src/BuildingHub.Api/BuildingHub.Api.csproj -c Release -r win-x64 --self-contained true -o "$site" \
  -p:Version="$version" -p:InformationalVersion="$version" -p:IsTransformWebConfigDisabled=true
cp deploy/windows/web.config deploy/windows/appsettings.Production.json.example "$site/"
cp LICENSE NOTICE THIRD-PARTY-NOTICES.md "$site/"
# The deploy tool (tools/BuildingHub.Deploy) reads the version it must see the site report from this file.
printf '{"version":"%s"}\n' "$version" > "$site/BuildingHub.package.json"
# Development settings, the WebAssembly debugging proxy and the native libraries' debug symbols (over 120 MB) never
# ship; the application's own symbols stay, for readable stack traces in the logs.
rm -rf "$site/appsettings.Development.json" "$site/BlazorDebugProxy"
find "$site" -maxdepth 1 -name '*.pdb' ! -name 'BuildingHub.*' -delete
mkdir -p "$site/App_Data/logs"
: > "$site/App_Data/logs/.keep"

echo "== Idempotent migration scripts"
dotnet tool restore >/dev/null
for engine in SqlServer PostgreSql; do
  project="src/BuildingHub.Infrastructure.Migrations.$engine"
  lower="$(echo "$engine" | tr '[:upper:]' '[:lower:]')"
  dotnet ef migrations script --idempotent --project "$project" --startup-project "$project" --configuration Release \
    --output "$site/migrations-$lower.sql"
done

echo "== Check the package"
for file in BuildingHub.Api.exe BuildingHub.Api.dll BuildingHub.package.json web.config appsettings.json appsettings.Production.json.example \
  libSkiaSharp.dll libHarfBuzzSharp.dll Microsoft.Data.SqlClient.SNI.dll migrations-sqlserver.sql migrations-postgresql.sql \
  wwwroot/index.html LICENSE NOTICE; do
  [[ -e "$site/$file" ]] || { echo "Missing from the package: $file"; exit 1; }
done
compgen -G "$site/wwwroot/_framework/*.wasm*" >/dev/null || { echo "Missing from the package: the WebAssembly client"; exit 1; }

echo "== Zip"
dotnet run build/tools/MakeZip.cs -- "$site" "$zip"
