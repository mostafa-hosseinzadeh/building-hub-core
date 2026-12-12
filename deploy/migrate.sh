#!/usr/bin/env bash
# Applies database migrations with the given image version, then exits (docs/deployment/README.md, "Release").
# Usage: ./deploy/migrate.sh 1.3.0
set -euo pipefail
cd "$(dirname "$0")"
version="${1:?usage: migrate.sh <version>}"
BUILDINGHUB_VERSION="$version" docker compose run --rm --no-deps -T app --migrate
