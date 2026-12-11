#!/usr/bin/env bash
# The release gate (ADR 0006): builds image buildinghub:<version> only if the full ci.sh passes on a clean
# checkout of tag v<version>. ci.sh runs inside the .NET SDK container; integration tests start their
# PostgreSQL containers through the host Docker socket.
# Usage: ./build/release.sh 1.3.0
set -euo pipefail
cd "$(dirname "$0")/.."
version="${1:?usage: release.sh <version>}"
tag="v$version"
registry="${REGISTRY_MIRROR:-mcr.microsoft.com}"

git rev-parse -q --verify "refs/tags/$tag" >/dev/null || { echo "Tag $tag does not exist. Tag main first: git tag -s $tag"; exit 1; }

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
git clone --quiet --no-hardlinks "$(pwd)" "$work/src"
git -C "$work/src" checkout --quiet "$tag"
# The DCO check compares with the published main, not a possibly stale local branch.
git -C "$work/src" fetch --quiet "$(git remote get-url origin)" main:refs/remotes/origin/main

echo "== Full gate on a clean checkout of $tag"
docker run --rm \
  -v /var/run/docker.sock:/var/run/docker.sock \
  --add-host=host.docker.internal:host-gateway \
  -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal \
  -e CI_BASE=origin/main \
  -v "$work/src:/src" -w /src \
  -v buildinghub-nuget:/root/.nuget/packages \
  "$registry/dotnet/sdk:10.0-noble" \
  bash -c 'git config --global --add safe.directory /src && ./build/ci.sh'

echo "== Image buildinghub:$version"
docker build "$work/src" -t "buildinghub:$version" \
  --build-arg REGISTRY="$registry" \
  --build-arg NUGET_SOURCE="${NUGET_MIRROR:-}" \
  --build-arg VERSION="$version"

if [[ "$version" =~ ^[0-9]+\.[0-9]+\.0$ ]]; then
  echo "Minor release: write docs/test-reports/v$version.md (docs/test-reports/README.md)."
fi
echo "Built buildinghub:$version. Next: ./deploy/migrate.sh $version, then set BUILDINGHUB_VERSION and docker compose up -d."
