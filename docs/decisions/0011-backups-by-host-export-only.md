# 0011 — Backups by the host; the app only exports

- **Status:** accepted; in-app backup exclusion superseded by ADR 0022 when accepted (2026-12-14)
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0016, R-0019

## Context

The database and files live outside the containers. In-app restore is the most dangerous operation in a system and depends on engine-specific tools.

## Options considered

1. **Host backs up PostgreSQL and file storage; the app offers export all data** — Good: smallest scope; standard tools. Bad: depends on the operator setting backups up.
2. **In-app backup, restore and scheduled backups** — Bad: large, risky scope.

## Decision

Option 1. docs/deployment includes a backup and restore runbook. The admin records the last verified restore date; the dashboard warns after 30 days.

## Consequences

An operator who never configures backups can lose data; the dashboard warning reduces this risk.
