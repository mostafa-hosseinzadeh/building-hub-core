# 0012 — AGPL-3.0-only, DCO and a trademark policy

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0019

## Context

The project is open source; a separate commercial product will be written independently and never reuse this code.

## Options considered

1. **AGPL-3.0-only + DCO + TRADEMARKS.md** — Good: network-use clause keeps hosted modifications open; DCO is light for contributors. Bad: the maintainer cannot relicense contributions.
2. **AGPL + CLA** — Good: allows relicensing. Bad: friction for contributors; not needed since the commercial product is separate.
3. **GPL-3.0 or a permissive licence** — Bad: no obligation for hosted modified versions.

## Decision

Option 1. All dependencies must have licences compatible with AGPL-3.0 (MIT, BSD, Apache-2.0, OFL for fonts; CsvHelper used under Apache-2.0). A footer link offers the source of the running version. ci.sh checks licences and generates THIRD-PARTY-NOTICES.md.

## Consequences

Splitting code across repositories does not avoid AGPL obligations; the commercial product must not copy code from here unless its owner accepts AGPL for that code. No proprietary code may enter this repository.
