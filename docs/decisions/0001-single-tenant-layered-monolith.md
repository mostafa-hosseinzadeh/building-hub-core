# 0001 — Single-tenant layered monolith, grouped by feature

- **Status:** accepted; single-tenant part superseded by ADR 0020 when accepted (2026-12-14)
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0001, R-0007, R-0019

## Context

One installation serves one building. One maintainer works with coding agents. Almost every feature writes to the same ledger in the same transaction. A separate commercial product will never reuse this code.

## Options considered

1. **Layered monolith, code grouped by feature** — Good: simplest to build, test and run; one transaction keeps money consistent (MONO-03). Bad: boundaries rely on discipline and architecture tests.
2. **Modular monolith** — Good: enforced module boundaries. Bad: module contracts and mapping for no team or release need; the ledger crosses every module anyway (ARCH-02).
3. **Microservices** — Rejected: distributed consistency for money with no scaling or team need.

## Decision

Option 1: projects Domain, Application, Contracts, Infrastructure, Infrastructure.Migrations.PostgreSql, Api and Web.Client, with feature folders inside each, one dependency direction (MONO-01) checked by ArchUnitNET (ARCH-03). No tenant identifiers, no plugin system, no abstractions for code sharing.

## Consequences

Easy: one deployable, one transaction per use case, simple debugging. Harder: discipline at feature boundaries; reviewed through architecture tests. Revisit if several teams start working on the code.
