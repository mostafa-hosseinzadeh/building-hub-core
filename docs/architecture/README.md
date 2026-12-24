# Architecture

Status: accepted in planning, 2026-12-11; bots and Windows shared hosting proposed 2026-12-12. Decisions: ADR 0001, 0002, 0003, 0007, 0008, 0010, 0013, 0017, 0018.

## Context

```mermaid
flowchart LR
  OW[Owners and residents<br/>phones] -->|HTTPS| BH[BuildingHub Core]
  MG[Manager] -->|HTTPS| BH
  AD[Administrator, auditor] -->|HTTPS| BH
  BH --> PG[(PostgreSQL or SQL Server)]
  BH --> FS[(Volume, App_Data or S3-compatible storage)]
  BH -.->|alerts| SMTP[SMTP server]
  TG[Telegram Bot API, after release 1.0] <-.->|webhook or polling, messages, alerts; optional proxy| BH
  BL[Bale Bot API] <-.->|webhook or polling, messages, alerts; optional proxy| BH
  CRON[Host cron or external uptime monitor] -->|/health/ready| BH
  SCH[Host panel scheduled task, optional] -.->|jobs/run-due| BH
```

## Containers

```mermaid
flowchart TB
  subgraph Browser
    WASM["Web.Client<br/>Blazor WebAssembly + Fluent UI"]
  end
  subgraph Host["Docker host"]
    NGX["nginx (host service)<br/>TLS, headers, 6 MB body limit"]
    subgraph app["app container"]
      API["BuildingHub.Api<br/>endpoints, Identity, jobs, static files"]
    end
    CLAM["clamav container<br/>optional, after release 1.0"]
  end
  PG[("PostgreSQL")]
  FS[("Files")]
  WASM -->|same-site cookie| NGX --> API
  API --> PG
  API --> FS
  API -.-> CLAM
```

On Windows shared hosting the same `BuildingHub.Api` host runs in-process under IIS (ASP.NET Core Module) instead of the container and nginx, against SQL Server (ADR 0017).

## Layers and projects

| Project | Responsibility | References |
| --- | --- | --- |
| `BuildingHub.Domain` | Entities, value objects (`Money`, `DateRange`), ledger posting rules, allocation engine, `SolarHijriCalendar`, rule settings. No I/O, no EF attributes. | — |
| `BuildingHub.Application` | Use cases per feature (`Payments/ApproveClaim.cs`), authorization policies and data scopes, ports (`IFileStore`, `IStatementRenderer`, `IClock`, `IEmailSender`, `IAlertSink`, `IMessengerChannel`); the `Messaging` feature holds the provider-neutral bot flows (ADR 0018). | Domain, Contracts |
| `BuildingHub.Contracts` | Request and response records, error codes, enums shared with the client. | — |
| `BuildingHub.Infrastructure` | `BuildingHubDbContext` and entity configurations, repositories where useful, file stores, SkiaSharp renderer, SMS and bank parsers, ClosedXML import and template builder, MailKit, the Telegram-shaped Bot API client registered for Telegram and Bale, export writer. | Application, Domain |
| `BuildingHub.Infrastructure.Migrations.PostgreSql` | EF Core migrations, trigger SQL, seed data. | Infrastructure |
| `BuildingHub.Infrastructure.Migrations.SqlServer` | The same for SQL Server, with T-SQL triggers (ADR 0017). | Infrastructure |
| `BuildingHub.Api` | Composition root, minimal API endpoint groups per area, Identity, RFC 9457 error handling, hosted job runner, health checks, static files for the client and user docs. | all above |
| `BuildingHub.Web.Client` | Features per area, shared components wrapping Fluent UI, localization resources, typed API client, Jalali date picker. Compiles the calendar source files from Domain (linked, not referenced) so both sides use one implementation. | Contracts |
| `tools/BuildingHub.Deploy` | The shared-hosting deploy tool (R-0022 FR-9): a console app on the operator's computer that deploys the Windows package over FTPS (FluentFTP) behind `app_offline.htm`; references no BuildingHub project. | — |

Rules (MONO-01, MONO-02): dependencies point down the table only; feature folders call each other only through their public use cases; enforced by `BuildingHub.Architecture.Tests`.

Client rule from the M0 spike ([findings](../plan/spikes/m0-5-fluent-ui-rtl.md)): do not use Fluent UI features that load libraries from a CDN (sortable lists, drag and drop, `MaskPattern`).

## Use case shape

Each command use case is a plain class with one public `ExecuteAsync` method:

1. Load what it needs (tracked).
2. Check authorization and data scope.
3. Call domain methods, which enforce invariants and return a result or a domain error.
4. Build the journal entry through `LedgerPostingService` when money moves.
5. Write audit events.
6. Save once inside one transaction, within the EF execution strategy so a transient retry repeats the whole unit (DATA-01).

Queries are separate classes that project directly to Contracts types with `AsNoTracking()`.

## Cross-cutting concerns

| Concern | Approach |
| --- | --- |
| Transactions | One database transaction per command (MONO-03). No messaging between features. |
| Concurrency | Optimistic concurrency with PostgreSQL `xmin` (SQL Server `rowversion`) on claims, obligations, handovers, batches; conflicts return 409 `concurrency.conflict`. |
| Idempotency | `Idempotency-Key` on financial POSTs, stored in `System.IdempotencyRecord` (ADR 0010). The use case runs its work through `Idempotency.RunAsync`, which claims the key, does the work and stores the answer in one transaction. |
| Files | `StoredFiles` checks, cleans and stores uploads through `IFileStore` (a folder or S3, by configuration) and `IImageCleaner` (SkiaSharp). A use case takes the uploads its request names with `StoredFiles.LinkAsync` in its own transaction; `StoredFiles` decides reads by the owning record, so every new owner is added there (R-0017). |
| Errors | Expected failures are `Result` values with stable codes; unexpected exceptions handled only in the API exception handler; RFC 9457 everywhere, including 404 and model binding (ERR-01 to ERR-03). |
| Jobs | One runner with three modes (`Jobs:Mode`: in-process timers, triggered by `POST system/jobs/run-due` with a token, or manual); overdue jobs also start after requests and at start-up. Each job claims a lease row in `System.JobLease`, keeps its next due time and checkpoint, and works in chunks under 30 seconds; run history in `System.JobRun`, 30 days (MONO-04, JOB-09, ADR 0017). Jobs so far (step 1.7a): the subscription check, the daily consistency check of every ledger and, since step 3.3a, of its signed copies (R-0030), and cleanup of idempotency records (step 2.2), cleanup of job runs and of handled bot updates; later: statement batches, exports, audit chain check, cleanup of expired exports. The bot's outbox and email are queues sent by their own workers while the application runs, in every mode. |
| Caching | HTTP only: immutable cache for hashed client assets; ETag on reports and statements. |
| Logging | Serilog to console and rolling files (14 days, 50 MB per file); correlation ID on every log line and error response; no personal data or secrets in logs (LOG rules). |
| Configuration | `appsettings.json` + environment variables; secrets only from environment or Docker secrets; options validated at start-up (CONF rules). |
| Feature flags | `Microsoft.FeatureManagement` from configuration; flags listed in docs/deployment. |
| Time | `IClock` (`TimeProvider`) everywhere; building time zone from settings. |
| Localization | Resource files fa and en in client; server returns codes, not texts, except for rendered statements and emails. |
| Messenger bots | Webhook `POST messengers/{provider}/updates` checked by a per-provider secret (polling only in the container profile); updates de-duplicated; flows call the same use cases with the same authorization, data scopes and idempotency; outgoing messages through the `Messaging.OutboundMessage` outbox (ADR 0018). |
| Hosting profile | `Hosting:Profile` (`Container`, `SharedHosting`) sets the defaults for jobs, paths, ClamAV, bot delivery and migrations; the System page shows each capability (ADR 0017). |
