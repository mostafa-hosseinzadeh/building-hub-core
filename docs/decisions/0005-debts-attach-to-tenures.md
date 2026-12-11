# 0005 — Debts and credit attach to tenures

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0002, R-0008, R-0011

## Context

Residents and owners change; a person's debt must not pass to the next occupant, and owner and resident money must stay separate.

## Options considered

1. **Per tenure (one ownership or residency record)** — Good: exact history, clean move-outs. Bad: the manager settles balances when a tenure ends.
2. **Per apartment role** — Bad: the next occupant inherits the previous one's debt.
3. **Per person** — Bad: mixes apartments and roles.

## Decision

Option 1. Co-owners share one ownership tenure. Owner-occupied apartments have one ownership and one residency tenure.

## Consequences

A "tenures to settle" list is needed. Statements are per tenure; access for owners and residents is derived from tenures and their dates.
