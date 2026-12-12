# 0017 — Windows shared hosting as a second target, with SQL Server and job modes

- **Status:** accepted
- **Date:** 2026-12-12
- **Deciders:** Project owner
- **Requirements:** R-0022, R-0019

## Context

ADR 0007 deploys with Docker Compose on the owner's server, and ADR 0003 uses PostgreSQL only. The owner now wants the full application to also run on a single Windows shared hosting site. Such hosts run IIS with the ASP.NET Core Module and offer SQL Server, rarely PostgreSQL. They give no shell, no Docker, no cron, limited memory, and stop the application pool when the site is idle, so in-process timers do not run reliably. This amends ADR 0003 (engines) and ADR 0007 (deployment targets); both stay in force for the container target.

## Options considered

Database on the Windows target:

1. **SQL Server as a second engine** — Good: offered by almost every Windows host, including SQL Server Express. Bad: every database safety net is written and tested twice.
2. **PostgreSQL only, remote if needed** — Good: one engine. Bad: few hosts qualify; a remote database adds latency and another bill.
3. **MySQL or MariaDB** — Rejected again for the provider lag (ADR 0003).

Jobs:

1. **In-process timers only** — Bad: idle shutdown and recycles stop them.
2. **Three modes: in-process, triggered by a protected URL, manual from the System page; plus catch-up when overdue** — Good: works on any host. Bad: jobs must be due-based, idempotent and resumable.

## Decision

- **SQL Server is the second engine** (owner's choice, 2026-12-12), selected by `Database:Provider` (`PostgreSql` or `SqlServer`); minimum SQL Server 2019 (compatibility level 150). A project `BuildingHub.Infrastructure.Migrations.SqlServer` holds its migrations and T-SQL. Application code stays engine-neutral; anything engine-specific lives in the migrations projects or behind a small interface in Infrastructure.
- Engine equivalents: `xmin` → `rowversion`; advisory lock → `sp_getapplock`; `EXCLUDE USING gist` → an insert and update trigger that checks overlaps under `UPDLOCK, HOLDLOCK`; partial unique indexes → filtered unique indexes; `jsonb`/`json` → `nvarchar(max)` with `ISJSON`; `timestamptz` → `datetimeoffset`. SQL Server has no deferred triggers, so the fund-balance check runs when the posting service seals the entry in the same transaction (design fixed in step 1.6 and recorded in the database document).
- Integration and trigger tests run on both engines (Testcontainers images for PostgreSQL 17 and SQL Server 2022); the full gate runs both, the pre-push hook runs PostgreSQL only.
- Work starts before M2 (owner's choice), so each later milestone writes its safety nets for both engines.
- **Hosting profile** `Hosting:Profile` (`Container`, `SharedHosting`) sets defaults: job mode, log and file paths under `App_Data`, ClamAV off, bot updates by webhook only, migrate-at-start allowed.
- **Job modes** `Jobs:Mode`: `InProcess` (default in containers), `Triggered` (`POST /api/buildinghub/v1/system/jobs/run-due` with a bearer trigger token, called by the host panel's scheduled task or an external scheduler), `Manual` (the administrator's "Run now"). In every mode, a cheap check after requests and at start-up starts overdue jobs at most once a minute. Jobs keep their next due time and a checkpoint in the database and work in chunks of under 30 seconds.
- **Windows package**: `release.sh` also publishes a self-contained `win-x64` build with `web.config` (in-process hosting, 6 MB request limit), the idempotent SQL scripts for both engines and the Windows SkiaSharp and HarfBuzzSharp native assets, as `buildinghub-<version>-win-x64.zip`.
- **Migrations without a shell**: `Database:MigrateOnStartup` (default `false`; the shared-hosting guide turns it on) applies pending migrations at start-up under an application lock and serves a maintenance page until done. The idempotent script is the alternative. The container target keeps `migrate.sh`.
- **Secrets on shared hosting**: environment variables from the host panel when offered, otherwise `appsettings.Production.json`, which in-process hosting never serves; the guide says to restrict its permissions.

## Consequences

Two engines double the database test time and the work for every trigger. Code must not use engine-only features outside the migrations projects; an architecture test checks that `Npgsql` and `Microsoft.Data.SqlClient` types appear only in Infrastructure. Shared-hosting installations lose ClamAV, the host cron health check and polling bots, and rely on an external uptime monitor and on someone running overdue jobs. New dependencies, approved by the owner on 2026-12-12 (ADR 0016): `Microsoft.EntityFrameworkCore.SqlServer`, `Testcontainers.MsSql`, `SkiaSharp.NativeAssets.Win32`, `HarfBuzzSharp.NativeAssets.Win32` (all MIT). Migrate-at-start on shared hosting approved the same day.
