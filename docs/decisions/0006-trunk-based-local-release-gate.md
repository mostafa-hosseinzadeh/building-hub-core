# 0006 — Trunk-based on main with a local release gate, no hosted CI

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0019

## Context

The owner does not want GitHub Actions. GATE-02 expects CI as the gate that cannot be skipped, and BR-04 expects main to accept only checked changes.

## Options considered

1. **Local ci.sh + pre-push hook + release.sh that rebuilds and tests a clean checkout before producing an image** — Good: no infrastructure; nothing untested reaches production. Bad: a bad commit can reach main before review.
2. **Self-hosted CI runner on the server** — Good: a real unskippable gate. Bad: more to operate.
3. **Hosted CI** — Rejected by the owner.

## Decision

Option 1. Trunk-based development for the whole repository on `main` (deployed to production), short-lived branches, squash merges, conventional commits. Agents run the checks; test reports are committed to docs/test-reports only for minor versions.

## Consequences

Deliberate gap from GATE-02 and partly BR-04, recorded here. Pull requests include the ci.sh result and commit SHA. Revisit (option 2) if checks are skipped in practice.
