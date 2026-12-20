#!/usr/bin/env bash
# The full local gate (no hosted CI). See docs/testing/README.md, "Gates".
#   ./build/ci.sh          everything
#   ./build/ci.sh --fast   the pre-push subset: DCO, format, build, and every test that needs no Docker
set -euo pipefail
cd "$(dirname "$0")/.."

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
fast=false
[[ "${1:-}" == "--fast" ]] && fast=true
base="${CI_BASE:-origin/main}"

step() { printf '\n== %s\n' "$1"; }

step "DCO sign-off on commits since $base"
missing=0
for commit in $(git rev-list "$base..HEAD" 2>/dev/null || true); do
  author="$(git log -1 --format='%an <%ae>' "$commit")"
  if ! git log -1 --format='%(trailers:key=Signed-off-by,valueonly)' "$commit" | grep -qxF "$author"; then
    echo "missing 'Signed-off-by: $author' in $(git log -1 --format='%h %s' "$commit")"
    missing=1
  fi
done
[[ $missing == 0 ]] || { echo "Sign off with: git commit -s (see CONTRIBUTING.md)"; exit 1; }

step "Format and analyzers"
dotnet format BuildingHub.slnx --verify-no-changes

step "Build (Release, warnings are errors)"
dotnet build BuildingHub.slnx -c Release

if $fast; then
  step "Unit and architecture tests"
  for project in tests/BuildingHub.Domain.Tests tests/BuildingHub.Infrastructure.Tests tests/BuildingHub.Web.Client.Tests tests/BuildingHub.Architecture.Tests; do
    dotnet test --project "$project" -c Release --no-build
  done
  dotnet test --project tests/BuildingHub.Deploy.Tests -c Release --no-build --filter-not-trait "Needs=Docker"
  echo; echo "Fast gate passed."
  exit 0
fi

step "All tests, integration tests on PostgreSQL (Docker needed)"
BUILDINGHUB_TEST_DATABASE=PostgreSql dotnet test --solution BuildingHub.slnx -c Release --no-build

step "Integration tests on SQL Server (ADR 0017)"
BUILDINGHUB_TEST_DATABASE=SqlServer dotnet test --project tests/BuildingHub.Integration.Tests -c Release --no-build

step "Both engines have a migration for every model change"
dotnet tool restore >/dev/null
for project in src/BuildingHub.Infrastructure.Migrations.PostgreSql src/BuildingHub.Infrastructure.Migrations.SqlServer; do
  dotnet ef migrations has-pending-model-changes --project "$project" --startup-project "$project" --configuration Release --no-build
done

step "Known vulnerabilities (direct and transitive)"
report="$(dotnet list BuildingHub.slnx package --vulnerable --include-transitive 2>&1)"
echo "$report" | grep -E '^\s*>|has the following vulnerable' || true
if echo "$report" | grep -q 'has the following vulnerable'; then
  echo "Vulnerable packages found."; exit 1
fi

step "Dependency licences"
packages="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
mapfile -t assets < <(find src tools tests -path '*/obj/project.assets.json' | sort)
dotnet run build/tools/CheckLicenses.cs -- "$packages" THIRD-PARTY-NOTICES.md "${assets[@]}"
git diff --quiet -- THIRD-PARTY-NOTICES.md || { git --no-pager diff -- THIRD-PARTY-NOTICES.md; echo "THIRD-PARTY-NOTICES.md changed: review and commit it."; exit 1; }

step "WebAssembly download size budget (5 MB compressed)"
rm -rf artifacts/publish
dotnet publish src/BuildingHub.Api/BuildingHub.Api.csproj -c Release -o artifacts/publish >/dev/null
wwwroot=artifacts/publish/wwwroot
# Everything the browser downloads: compressed copies where they exist, otherwise the file itself (fonts, images).
bytes="$(find "$wwwroot" -type f ! -name '*.gz' -printf '%p\n' | while read -r file; do
  if [[ "$file" == *.br ]]; then stat -c %s "$file";
  elif [[ ! -f "$file.br" ]]; then stat -c %s "$file"; fi
done | awk '{s+=$1} END {print s+0}')"
echo "Client download (Brotli where available): $((bytes / 1024)) KiB"
[[ "$bytes" -gt 0 ]] || { echo "No client files found in $wwwroot."; exit 1; }
[[ "$bytes" -le $((5 * 1024 * 1024)) ]] || { echo "Over the 5 MB budget (R-0019)."; exit 1; }

step "Calendar comparison is up to date"
tmp="$(mktemp)"
dotnet run build/tools/CompareDotNetPersianCalendar.cs -- src/BuildingHub.Domain/Calendar/SolarHijriYears.csv "$tmp" >/dev/null
cmp -s "$tmp" src/BuildingHub.Domain/Calendar/DotNetPersianCalendarComparison.csv || { rm -f "$tmp"; echo "PersianCalendar result changed: re-run the tool and review (src/BuildingHub.Domain/Calendar/README.md)."; exit 1; }
rm -f "$tmp"

echo; echo "Full gate passed."
