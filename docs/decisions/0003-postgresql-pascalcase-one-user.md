# 0003 — PostgreSQL first, PascalCase names, one database user

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0007, R-0019

## Context

The server already runs PostgreSQL. SQL Server support may be added later. The MariaDB EF Core provider (Pomelo) historically lags behind new EF Core releases.

## Options considered

1. **PostgreSQL only now, SQL Server later via a separate migrations project** — Good: one engine to test; no provider-specific SQL in application code. Bad: database safety nets (triggers, exclusion constraints) must be rewritten per engine.
2. **Support PostgreSQL, MariaDB and SQL Server from the start** — Bad: triple testing of financial correctness; MariaDB provider lag.

Naming: PascalCase (matches C# names) versus snake_case (PostgreSQL convention). Users: one application user versus separate migrator and application users.

## Decision

PostgreSQL only, MariaDB dropped. PascalCase schema, table and column names. One database user, which also runs migrations through the separate migrate step.

## Consequences

Hand-written SQL must quote identifiers ("Ledger"."JournalLine"); a test checks trigger SQL. With one user, immutability of the ledger and audit log relies on triggers plus the audit hash chain and nightly checks, not on permissions. Each engine has its own migrations project and trigger SQL.
