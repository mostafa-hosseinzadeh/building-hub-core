# Plan: BuildingHub Core implementation

Requirements: R-0001 to R-0027 · Task type: Design and planning · Status: accepted; 2026-12-12 amendment (R-0021, R-0022) accepted; 2026-12-13 deploy tool (R-0022 FR-9) accepted; 2026-12-14 multi-tenancy amendment (R-0023 to R-0027, ADR 0020 to 0022) accepted
Owner: Project owner · Accepted by: Project owner, 2026-12-11

Labels: **[C]** confirmed by the owner · **[R]** recommended · **[A]** assumption · **[N]** needs the owner's approval

The design details live in the linked documents; this plan states the decisions, the order of work and how each step is verified. A coding agent implements milestone by milestone without redesigning; anything that does not fit is raised as a concern (AGT-01).

## 1. Scope, boundaries and functional requirements

- **[C]** Multi-tenant from day one (owner's decision, 2026-12-14; supersedes the single-tenant line of 2026-12-11): one installation serves many buildings, one building per tenant, `TenantId` on every table of building data; the administrator runs the installation and defines each building's manager; the manager sets up the building, people and tenures (R-0023, ADR 0020). No plugins.
- **[C]** People are parties: Real (natural persons) are shared by all buildings and identified by mobile number, with an optional national code; Legal (companies) are kept per building and found by name. One Real party can be owner, resident, manager, auditor and service provider. Accounts are central and link to one Real party. Managers cannot search people across buildings; adding a known mobile reuses its party, and access to a building is an invitation its holder accepts; a number that changed hands is handled per building, and shared identity is changed only by the holder, by the only building that uses it, or by the administrator (ADR 0021).
- **[C]** Each building has a unique route, set once by its manager; only the administrator changes it, on a ticket, and keeps a redirect (R-0023).
- **[C]** Added 2026-12-14: installation wizard for an empty site that makes the first user administrator, on by default and without a setup code (`Setup:WizardEnabled`, R-0023 FR-1); tickets from managers and feedback from all users (R-0024); building backup, restore, list, download and upload by the manager (R-0025, ADR 0022); subscription fees per apartment for a month, quarter or year, free below a number of apartments the administrator sets, trials in days, managers' payment claims accepted by the administrator, and read-only access when unpaid (R-0026).
- **[C]** Added 2026-12-14: service providers are parties with service categories (cleaning, elevator servicing, water, electricity and others); individuals are shared Real parties found by mobile number, companies are Legal parties found by name in their building, duplicates accepted; payment details are kept per building and copied onto each expense, so one building's edit never changes another's payments; each new manager adds their own payment details (R-0027).
- **[C]** In scope: R-0001 to R-0027 (index in [requirements](../../requirements/README.md)).
- **[C]** Added 2026-12-12: Telegram and Bale bots, each optional, doing most of what the site does for managers and users, designed so more messengers can be added (R-0021, ADR 0018); deployment of the full application on a single Windows shared hosting site, with fewer capabilities or jobs run by hand where the host requires it (R-0022, ADR 0017).
- **[C]** Added 2026-12-13: a deploy tool in the source that installs and upgrades the Windows package on the shared host from the operator's computer (R-0022 FR-9).
- **[C]** Out of scope: payment gateways, SMS and paid notifications, commercial reporting or automation, other proprietary integrations, OCR, late fees and early-payment discounts, online payment of subscription fees, multiple currencies, MariaDB and MySQL, Linux shared hosting.
- **[C]** Priority: finance first (ledger, charges, claims, payments, reports), then handover, import and export.

## 2. Architecture and technology

- **[C]** Layered monolith grouped by feature; projects and rules in [architecture](../architecture/README.md) (ADR 0001; its single-tenant part superseded by ADR 0020).
- **[R]** Tenancy: shared tables with `TenantId`, tenant resolved from the route and checked against the caller's membership, EF Core query filters, tenant-scoped keys and composite foreign keys in the database, per-tenant audit chains, a tenant isolation test suite on both engines (ADR 0020).
- **[C]** Backend: .NET 10, ASP.NET Core 10 minimal APIs, EF Core 10, PostgreSQL or SQL Server, one per installation (ADR 0003, ADR 0017).
- **[C]** Two deployment targets: Docker Compose on the owner's server (ADR 0007) and one Windows shared hosting site (IIS, SQL Server) from a self-contained Windows package (ADR 0017). A hosting profile sets what is on, off or manual.
- **[C]** Frontend: Blazor WebAssembly with Fluent UI, served by the same host, calling the JSON API; PWA without offline data entry; no external network resources (ADR 0002).
- **[C]** Approved dependencies and exclusions: ADR 0016.
- **[C]** Statement rendering: SkiaSharp + HarfBuzzSharp (ADR 0008).
- **[R]** Every money movement goes through `LedgerPostingService` in the same transaction as its business record.
- **[R]** Jobs with database leases, due times and checkpoints; three modes: in-process, triggered by a protected URL, manual from the System page; overdue jobs also start on wake-up (ADR 0017). Job history in the database for 30 days.
- **[R]** Messenger bots: a provider-neutral `Messaging` feature (flows, notification outbox) calling the same use cases as the API, and one Telegram-shaped Bot API client registered for Telegram and Bale; webhooks by default (ADR 0018).

## 3. Repository and solution structure

**[C]** As in step 3 of planning:

```text
building-hub-core/
├─ README.md AGENTS.md LICENSE NOTICE TRADEMARKS.md CONTRIBUTING.md SECURITY.md handbook.settings.json
├─ BuildingHub.slnx Directory.Build.props Directory.Packages.props global.json .editorconfig
├─ requirements/  docs/  user-docs/{fa,en}/  templates/import/  prototypes/
├─ src/  BuildingHub.{Domain,Application,Contracts,Infrastructure,Infrastructure.Migrations.PostgreSql,Infrastructure.Migrations.SqlServer,Api,Web.Client}
├─ tests/ BuildingHub.{Domain,Application,Integration,Architecture,Web.Client,E2E}.Tests  perf/
├─ build/ ci.sh release.sh hooks/
├─ tools/ BuildingHub.Deploy/   (shared-hosting deploy tool, R-0022 FR-9; tests in tests/BuildingHub.Deploy.Tests)
└─ deploy/ compose.yaml compose.dev.yaml .env.example nginx/ migrate.sh healthcheck-cron.sh windows/{web.config,appsettings.Production.json.example,README}
```

- **[R]** `TreatWarningsAsErrors`, nullable enabled, central package versions, .NET analyzers at `recommended`.

## 4. Domain model, database and API

- **[C]** Domain: [domain](../domain/README.md) — tenures own debts and credit (ADR 0005); four funds, no loans between them; whole rials (ADR 0004); rules and decisions register; fixed chart of accounts.
- **[C]** Database: [database](../database/README.md) — PascalCase, one user, safety nets (triggers, exclusion constraints or their T-SQL equivalents) on both engines.
- **[R]** New schema `Messaging`: messenger links, recorded handles, link codes, conversation state, inbound update de-duplication, outbound messages, notification preferences (ADR 0018).
- **[C]** API: [api](../api/README.md) — `/api/buildinghub/v1/...`, GET and POST only, RFC 9457, idempotency keys (ADR 0010).
- **[C]** Until release 1.0, no backward compatibility and no data migration (owner's decision, 2026-12-14: nothing is deployed). Migrations carry schema changes on both engines but no data conversion; renamed APIs and contracts get no compatibility shims.
- **[A]** Default due date: issue date + 10 days, configurable per batch.
- **[A]** The fixed chart is a simplified building chart (domain document), not the full national chart.

## 5. Authentication and authorization

- **[C]** Optional accounts for owners and residents; ASP.NET Core Identity with same-site cookies; TOTP for admin, manager, incoming manager, auditor; reset by email or by a code from a manager or admin (ADR 0013).
- **[C]** The phone number is every account's main identity (required, unique, international form); email and username optional; bot-only accounts have a phone and no password (R-0003 FR-8 to FR-10, 2026-12-12).
- **[C]** Managers no longer change a shared person's mobile (R-0003 FR-9 to be revised): they link people by mobile, keep their own contact details on the building's link, and record that a number changed hands, which ends the old account's membership in their building and moves the building's link to the new number's party; number release, reset codes for shared or privileged accounts, and merges of Real parties are done by the administrator on a ticket (ADR 0021).
- **[R]** Administrator is a platform role without a tenant; other roles are per building; the administrator reads every building's data, read-only, and changes only routes, status and lifecycle (ADR 0020, revised 2026-12-14).
- **[R]** Bots link by the messenger's own-contact share matched to the account phone; link codes as fallback; TOTP to link a privileged account and again for bot financial actions after the step-up period, which the administrator sets (0–60 minutes, default 15); a phone change suspends old links (ADR 0018).
- **[C]** Roles and scopes: R-0004; admin cannot perform financial operations unless also manager; one active manager.
- **[C]** Past managers see their term's financial data and calculation inputs, not contact details.
- **[R]** Step-up TOTP for export, fiscal-year close or reopen, forced handover and bank account change.
- Details: [security](../security/README.md).

## 6. Financial transactions and payment verification

- **[C]** Double-entry ledger, balanced per fund, immutable, reversals only; gap-free numbering per fiscal year.
- **[C]** Fiscal year 1 Farvardin to end of Esfand by official calendar; months, seasons, years and gap-filler periods are reporting boundaries only; admin closes years.
- **[C]** Charge batches with split methods, exemptions, vacancy treatment, day-based or period-end proration (from rule versions), largest-remainder allocation, optional rounding unit, optional 0–10% buffer to the shortfall coverage reserve.
- **[C]** Claims: approve, approve with corrected amount, reject with reason; split across obligations fully or partly; oldest first by default; remainder to tenure credit; one transaction; idempotent.
- **[C]** Cash box, cash deposits, expenses paid by the manager personally (payable to manager), one active bank account.
- **[C]** Bank SMS (income and expense) and statement import, always confirmed by the manager; templates in code, named by bank; the current bank is Bank Mellat.
- **[C]** The manager keeps bank identifiers (card, account, IBAN, name alias) of people and the system uses them to suggest who a statement row belongs to (R-0020).
- **[C]** Each identifier belongs to one person; names differing only in Arabic/Persian letter forms are the same person. Encryption at rest is optional, off by default.
- **[C]** Transfer fees are recorded as a separate Bank fees expense line, suggested from a per-bank fee table.
- **[C]** Handover with snapshot, bank reconciliation, incoming manager acceptance, optional auditor note, forced handover by admin.
- **[R]** Nightly consistency job (fund balance, paid amounts vs allocations, tenure balances vs ledger) with alerts.
- Workflows and journal entries: [domain](../domain/README.md#standard-journal-entries).

```mermaid
sequenceDiagram
  actor P as Resident
  actor M as Manager
  participant API
  participant DB as PostgreSQL
  P->>API: POST payments/claims (receipt, Idempotency-Key)
  API->>DB: claim Submitted, file stored
  M->>API: POST payments/claims/{id}/approve (amount, allocations, Idempotency-Key)
  API->>DB: BEGIN
  API->>DB: review + payment + allocations + obligations.PaidAmount + journal entry + audit
  API->>DB: COMMIT (triggers check fund balance)
  API-->>M: approved (entry number)
```

## 7. File storage

- **[C]** Mounted volume or S3-compatible storage, chosen by configuration; never FTP; database and files outside containers. On shared hosting: `App_Data/files` (never served directly) or S3.
- **[C]** 5 MB; JPEG, PNG, WebP, PDF by signature; images re-encoded without metadata; never deleted when linked to financial records; ClamAV optional, off by default, built last.
- **[R]** `IFileStore` with `LocalFileStore` and `S3FileStore`; random keys; access only through the owning record.

## 8. Localization

- **[C]** Persian (RTL, default) and English; digits always stored and written Western, drawn with Persian shapes by a font feature; the administrator sets the building default and each user may override it (ADR 0019); Jalali by default, Gregorian optional; IRR stored, IRR or IRT displayed with thousands separators.
- **[C]** Official Solar Hijri table 1206–1498 embedded as `src/BuildingHub.Domain/Calendar/SolarHijriYears.csv` with official leap markers and corrected 1 Farvardin per year; the official PDF's date column is the equinox date (ADR 0009, [reference](../reference/solar-hijri-calendar.md)). The data file passed the consistency checks on 2026-12-11.
- **[C]** User documentation in Persian and English, served in the app.
- **[R]** Vazirmatn font bundled; `lang` and `dir` set on `html`; resource files per feature.

## 9. Security, logging and audit

- **[C]** ASVS 5.0 level 2; details in [security](../security/README.md).
- **[C]** Logs to console and rolling files; job statistics in the database; alerts by email and a Telegram or Bale channel (optional proxy, off by default), with recoveries.
- **[R]** Append-only audit log with hash chain, role acted as, verified nightly.
- **[R]** Host cron health check for "app is down" alerts; on shared hosting an external uptime monitor instead.
- **[R]** Bots: per-provider webhook secret, private chats only, no phone numbers in chats, every action audited with its channel.
- **[R]** Backup verification date recorded by the admin; dashboard warning after 30 days.

## 10. Testing

- **[C]** Backend pyramid, frontend trophy; tools in ADR 0016; details in [testing](../testing/README.md).
- **[C]** Agents run the checks; test reports committed for minor releases only.
- **[R]** Each acceptance criterion tagged in at least one test (REQ-09); golden-image tests for statements; calendar, import template and consistency tests.
- **[R]** Integration and database tests run on PostgreSQL and SQL Server in the full gate; the pre-push hook runs PostgreSQL only. Bot flows are tested against a fake `IMessengerChannel`; a recorded-update test per provider checks parsing.
- **[R]** No Windows machine in the gate: the Windows package is smoke-tested by hand on IIS (a Windows VM or the target host) before each minor release, with the result in the test report.

## 11. Deployment, configuration and CI/CD

- **[C]** Docker Compose for development and production on the owner's server; host nginx; host PostgreSQL; optional registry and NuGet mirrors; no GitHub Actions (ADR 0006, 0007).
- **[C]** Windows shared hosting: one IIS site, SQL Server, the self-contained package uploaded with `app_offline.htm` (strategy `recreate`); jobs triggered or manual; ClamAV, polling bots and the host cron check off (ADR 0017, [deployment](../deployment/README.md#windows-shared-hosting)).
- **[C]** Migrations on shared hosting: `Database:MigrateOnStartup` behind a maintenance page, or the shipped idempotent SQL script; containers keep `migrate.sh`. This relaxes "the app never migrates at start-up" for that profile only.
- **[C]** Deploy tool for shared hosting (R-0022 FR-9): `tools/BuildingHub.Deploy`, a .NET console app that `release.sh` also publishes as single-file `linux-x64` and `win-x64` binaries next to the Windows package. Command `deploy --package <zip> --site <site.json> [--dry-run]`; the site file (host, port, user, remote root, optional certificate fingerprint for hosts with a self-signed certificate) lives outside the repository; the password comes from `BUILDINGHUB_DEPLOY_PASSWORD` or a prompt. Steps: compare the package with the deploy manifest kept in `App_Data/deploy/manifest.json` (SHA-256 per file), upload `app_offline.htm`, upload changed files to temporary names and rename them, delete files no longer in the package, write the manifest, remove `app_offline.htm`, then wait for `/health/ready` and the expected version from `GET system/info`. Never touches the rest of `App_Data` or `appsettings.Production.json`; on failure it leaves `app_offline.htm` in place and a re-run continues. Rollback is deploying the previous package. Transport: FTPS with explicit TLS (offered by almost every Windows host); plain FTP refused. The transport sits behind a small interface so Web Deploy can be added later. This is the operator's deploy channel, unrelated to file storage, where FTP stays excluded (section 7).
- **[C]** Trunk-based on `main`; `main` is production; squash merges; conventional commits; one semver release for the whole app with the frontend build number on the About page; feature flags from configuration (ADR 0015).
- **[R]** Release by `release.sh` (the unskippable gate), `migrate.sh`, then `docker compose up -d` (strategy `recreate`).
- **[C]** Backups by the host; runbook in [deployment](../deployment/README.md#backup-and-restore-runbook-operator); the app exports data only.

## 12. Licensing and dependency management

- **[C]** AGPL-3.0-only (LICENSE replaced with the official AGPL text), DCO, TRADEMARKS.md (ADR 0012).
- **[R]** AGPL obligations as the owner should understand them:
  - Network use (section 13): anyone who runs a modified version for users over a network must offer those users its source. The footer "Source code" link points to the exact tag; operators who modify the code must point it at their own source.
  - Distribution: images and archives carry LICENSE, NOTICE and THIRD-PARTY-NOTICES.md.
  - Copyright: contributors keep their copyright; the notice says "The BuildingHub Core contributors"; DCO sign-off certifies the right to contribute.
  - Splitting code across repositories does not avoid the obligations for any code derived from this project. The commercial product must be written independently and must not copy code from here.
  - The trademark is separate from the licence; forks must rename.
- **[R]** Dependency licences allowed: MIT, BSD-2/3, Apache-2.0, ISC, MPL-2.0 (file-level, used unmodified), OFL-1.1 (fonts), PostgreSQL. CsvHelper used under Apache-2.0. ci.sh fails on anything else and regenerates THIRD-PARTY-NOTICES.md.
- **[C]** Package versions pinned centrally; new dependencies need approval.
- **[C]** New dependencies for R-0022 (approved 2026-12-12, ADR 0016): `Microsoft.EntityFrameworkCore.SqlServer`, `Testcontainers.MsSql`, `SkiaSharp.NativeAssets.Win32`, `HarfBuzzSharp.NativeAssets.Win32` (all MIT). The bots need none (own thin client over `HttpClient`).
- **[C]** New dependency for the deploy tool (R-0022 FR-9, approved 2026-12-13, ADR 0016): `FluentFTP` (MIT) for FTPS, because .NET's own `FtpWebRequest` is obsolete (SYSLIB0014). Tests use an FTPS server image through the existing Testcontainers package.

## 13. Phases and milestones

Estimates in t-shirt sizes (`planning.estimationUnit`). Each step is one or a few pull requests, each leaving `main` working. Requirement IDs go in branch names and commit trailers.

### M0 — Foundation and spike (L) **[R]**

| Step | Work | Verified by |
| --- | --- | --- |
| 0.1 | Solution skeleton, central packages (versions verified for .NET 10), analyzers, .editorconfig, empty projects with references per architecture | `dotnet build`; architecture test for layer directions |
| 0.2 | `build/ci.sh`, pre-push hook, DCO and licence checks, `release.sh`, `deploy/compose*.yaml`, `.env.example`, nginx example | ci.sh green on a clean clone; release.sh builds an image |
| 0.3 | Api host: RFC 9457 handler, correlation IDs, Serilog console and file, health checks, rate limiter, security headers, OpenAPI in Development only | Integration tests for 404, 500 and validation error formats; health returns 503 when the database is down |
| 0.4 | `SolarHijriCalendar` using the data file already in `src/BuildingHub.Domain/Calendar/`, and `Money`, `DateRange` value objects | Calendar tests listed in the reference document |
| 0.5 | Spike: Fluent UI Blazor RTL with Vazirmatn, `JalaliDatePicker`, Persian-digit number input, WebAssembly size measurement | bUnit tests; size ≤ 5 MB compressed; findings recorded (supersede ADR 0002 if it fails) |
| 0.6 | Spike: SkiaSharp + HarfBuzzSharp statement mock (PNG 1080 px, A4 PDF) in the runtime image (Ubuntu 24.04, see the spike findings) | Golden images reviewed by the owner; findings recorded (supersede ADR 0008 if it fails) |
| 0.7 | Database: DbContext, PascalCase naming, first migration with schemas, `migrate.sh`, Testcontainers fixture | Migration up and down test |

### M1 — Building, people and access (L) **[R]** — R-0001, R-0002, R-0003, R-0004, R-0018

Setup wizard; apartments with dated attributes; persons, tenures, co-owners, headcounts, vacancy; Identity, invitations, TOTP, resets; roles, terms (first manager assigned at setup), data scopes; client shell with language, digits, calendar and currency preferences; audit log foundation.
Verified by: acceptance criteria tests; per-role endpoint tests; axe on all M1 pages; steps 1.6 to 1.8 add the second engine, the Windows package and its deploy tool (R-0022) before M2.

From M2 on, every milestone writes its database safety nets for both engines and runs its integration tests on both (R-0022 FR-2), and every long job is chunked and resumable (FR-5).

Steps (agreed with the owner 2026-12-12; one pull request each; dependency, schema, API and security changes of M1 approved the same day):

| Step | Work | Verified by |
| --- | --- | --- |
| 1.1 | Identity in `Access`, cookie login with antiforgery, lockout, TOTP enrolment (key text, `otpauth://` link and QR) and recovery codes, session endpoint, role claims from assignments and terms, append-only audit log with hash chain, setup wizard (building, first administrator, first management term; chart and funds join in M2) | Integration tests for R-0001 AC-1, R-0003 AC-1 and AC-4, audit trigger and chain tests |
| 1.2 | Building settings, apartments with dated attributes, role-based endpoint policies | R-0001 AC-2 to AC-4; per-role endpoint tests |
| 1.3 | People, tenures, co-owners, headcounts, vacancy, exclusion constraints; owner and resident roles from tenures | R-0002 AC-1, AC-2, AC-4, AC-5 (AC-3 needs balances: M4) |
| 1.4 | Invitations, reset codes and email reset, change password and preferences, role assignment, past-manager and tenure data scopes; phone required as the main identity, phone change by manager or admin, `Channel` column in audit events (R-0003 FR-8, FR-9) | R-0003 AC-2, AC-3; R-0004 AC-2 to AC-4; phone change audit test |
| 1.5 | Client pages from the reviewed HTML prototypes (`prototypes/m1/`, UX-01): setup wizard, login, TOTP enrolment, apartments, people and tenures, preferences; digit style (building default, user override) drawn by font feature, digit conversion removed (ADR 0019) | bUnit tests; axe on all M1 pages |
| 1.6 | SQL Server engine (R-0022 FR-2): `Infrastructure.Migrations.SqlServer`, `Database:Provider`, `rowversion`, T-SQL versions of every safety net so far (audit chain with `sp_getapplock`, immutability, single building, open term, overlap triggers), SQL Server Testcontainers fixture, integration tests run on both engines, ci.sh runs both | Whole integration suite and direct-SQL trigger tests green on both engines; architecture test keeps provider types in Infrastructure |
| 1.7 | Hosting profile and job runner (R-0022 FR-3 to FR-7): `Hosting:Profile`, job modes with leases, due times, checkpoints and wake-up catch-up, trigger endpoint, job list and "Run now" API, migrate-at-start with maintenance page, `App_Data` paths, Windows package in `release.sh` (`web.config`, self-contained `win-x64`, idempotent SQL scripts, Windows native assets), `deploy/windows/` guide | R-0022 AC-2, AC-3; package builds in release.sh; manual IIS smoke test of the package (R-0022 AC-1 up to login) recorded |
| 1.8 | Deploy tool (R-0022 FR-9): `tools/BuildingHub.Deploy` with dry run, manifest diff, `app_offline.htm`, temporary-name uploads, stale-file deletion, health and version check; single-file binaries in `release.sh`; upgrade section of the guide rewritten around the tool, with the manual steps kept as a fallback | R-0022 AC-6, AC-7 against an FTPS server in Testcontainers and a stub site; deploy of the package to the IIS used for the 1.7 smoke test recorded |

### M1T — Tenancy, parties, tickets and subscriptions (L) **[C]** — R-0023, R-0024, R-0026, R-0021 FR-15, R-0003 and R-0004 revisions

Comes after steps 1.5 and 1.6 merge and before 1.7: every later feature, including the job runner of 1.7, is built tenant-aware once instead of twice.

| Step | Work | Verified by |
| --- | --- | --- |
| T.0 | Prototypes of the new screens (UX-01): installation wizard, building list and creation, building route, building switcher, invitations and "number changed hands", tickets, feedback, support access, subscription page and out-of-access page | Owner's review of the prototypes |
| T.1 | Tenancy core (ADR 0020): `Tenancy.Tenant`, `TenantId` on every building table, tenant-scoped unique keys and composite foreign keys, query filters, tenant from the route, per-tenant exclusion keys and overlap triggers, per-tenant audit chain, roles per tenant with a platform administrator; `Tenancy` migration on both engines | Tenant isolation suite (every endpoint, two buildings, both engines); architecture test classifying every entity as tenant-owned or central; existing tests pass per tenant |
| T.2 | Installation wizard with `Setup:WizardEnabled` (default true, no setup code; `--create-admin` server command when off) creating the administrator only; route set once by the manager (buildings have no route until then); route history with redirects; route change by the administrator; building switcher (buildings without a route included); building list for the administrator, buildings without a route included; suspend, reactivate, archive; the administrator's read-only access to every building; archived buildings read-only for members; platform settings (lookup limit, bot name) | R-0023 AC-1 to AC-3, AC-12; R-0004 AC-1; redirect tests for pages and API |
| T.3 | Building records (ADR 0021, revised): `People.BuildingParty`, Real (first and last name, unverified mobile, optional national code, checksum-validated, duplicates warned) or Legal (name, optional national ID), replacing the M1 `People.Person`, which tenures, co-owners and headcounts point to; no data conversion (section 4); name, mobile and national code edits on unlinked records only; lookup of a mobile held by a verified person showing the name only, audited, limit per manager per day set by the administrator (default 60); the manager's merge of duplicate records | R-0023 AC-5, AC-7; tenant isolation suite for parties |
| T.3a | Verified persons and memberships (ADR 0021, revised): `Identity.Person`; accounts belong to verified persons; `Tenancy.Membership`; invitations from records with a mobile and a role, shown to the verified person on the site; accept, with the manager's confirmation on a name mismatch; decline and invite again; "number no longer belongs to this person"; the administrator's manual verification; managers' invitation and reset codes, account creation and invitation codes removed, the administrator keeps reset codes (R-0003 FR-2, FR-5, FR-9, FR-10 revised); security stamp on membership and verification change | R-0023 AC-6, AC-8, AC-9; one test per fault in ADR 0021's table that does not need the bot |
| T.3b | Platform bot on Bale, verification part (R-0021 FR-15): the M4B spike for Bale with a live test bot, the `Messaging` core needed for it (adapter, webhook with a secret, update de-duplication, conversation state, outbox), contact-share verification creating the verified person and account, number move on a different messenger account, invitations to accept or decline, one-time sign-in and reset links; unverified web accounts sent to verify at sign-in; bot settings (token, proxy) in the platform settings, encrypted | R-0023 AC-10, AC-11; R-0021 AC-2; flow tests against a fake channel; spike findings in `docs/plan/spikes/` |
| T.3c | TOTP in the bot for privileged accounts; building creation by verified users, who become its managers (R-0023 FR-2); the administrator's merge of two verified persons proved in one bot session (ADR 0021 point 9) | R-0023 AC-13; flow tests against a fake channel |
| T.4 | Tickets and feedback (R-0024) with typed tickets for route change, number release and subscription | R-0024 AC-1 to AC-3 |
| T.5 | Subscriptions (R-0026): prices per apartment per period, free below X apartments, trials, payment claims, acceptance, grace, read-only gate, reminders, receipts in a `Billing` schema outside the building ledger | R-0026 AC-1 to AC-4 |
| T.6 | Client pages for T.2 to T.5 from the accepted prototypes, fa and en, right to left | bUnit tests; axe on every new page; headless check of the flows |

Building backup and restore (R-0025, ADR 0022) is planned with export in M6, because both serialise the same data and the ledger and files must exist first; from M1T on, each milestone adds its tables to the backup round-trip test so the format grows with the schema. **[C]**

### M2 — Ledger, rules and files (L) **[R]** — R-0006, R-0007, R-0017 (without ClamAV)

Chart of accounts and funds seed; fiscal years; `LedgerPostingService`; triggers and constraints; manual adjusting entry; year close and reopen; decisions, rules, versions, active rules page; file storage local and S3, upload pipeline.
Verified by: trial balance zero per fund; trigger tests with direct SQL; concurrency test for entry numbers; file signature and metadata tests.

### M3 — Charges, expenses and money accounts (XL) **[R]** — R-0008, R-0012, R-0027

Cost categories; allocation engine; batches with preview, issue, reverse; recurring templates; buffer and rounding; service providers as parties with service categories, companies per building and per-building payment details, the manager's own payment details required before personal expenses and reimbursements (R-0027); expenses naming a provider with the payment detail copied; other income, transfers, payable to manager, reimbursement; one active bank account.
Verified by: allocation property tests; AC tests with worked examples; journal entries per the standard table.

### M4 — Claims and payments (L) **[R]** — R-0010, R-0011

Claims with receipt image or text; review actions; allocations; credit, credit application, transfer, refund, write-off; idempotency records; tenures-to-settle list.
Verified by: concurrency and idempotency tests; consistency job.

### M4B — Messenger bots (L) **[R]** — R-0021, R-0019 FR-3

Comes after M4, because claims and balances are most of the bots' value. Telegram and Bale are each off until configured. The verification part of the platform bot, with the spike and `Messaging` core for its messenger, is built earlier in M1T step T.3b (ADR 0021, revised); B.1 to B.3 then cover Telegram and what T.3b left out.

| Step | Work | Verified by |
| --- | --- | --- |
| B.1 | Spike with test bots: Bale and Telegram Bot API differences (webhook secret header, deep-link `start` parameter, contact sharing and its user ID, button callbacks, edit and delete message, file download size, rate limits); findings recorded | Findings in `docs/plan/spikes/`; ADR 0018 confirmed or superseded |
| B.2 | `Messaging` core: neutral update and message model, `IMessengerChannel` with capabilities, Telegram-shaped client registered as Telegram and Bale, webhook endpoint per provider and polling (container profile only), update de-duplication, conversation state, outbox with retries and rate limits; operations alerts moved onto it | R-0021 AC-6; parsing tests on recorded updates; outbox retry tests |
| B.3 | Identity: bot-only accounts, contact-share linking, name change by the person in the bot (R-0021 FR-14), link codes, TOTP for privileged links and step-up with the administrator's step-up period setting, link suspension on phone change, recorded handles; site pages for one's own links and for the manager on the person page | R-0021 AC-1, AC-2, AC-4, AC-7, AC-8, AC-9; audit tests |
| B.4 | Owner and resident flows: apartments, balance and open debts, claims with receipt photo, PDF or text, claim status, active rules, building totals, language, notification choices and notifications | Flow tests against a fake channel; data-scope tests per role |
| B.5 | Manager, auditor and past-manager flows: pending claims with approve, corrected amount and reject (oldest first; custom split links to the site), expenses with receipt, cash receipts, other income, fund balances, unpaid list; new-claim notifications | R-0021 AC-3, AC-5; per-role tests; R-0021 NFR-3 timing under load |

### M5 — Reports, statements, bank data and estimates (XL) **[R]** — R-0014, R-0013, R-0020, R-0009, R-0021 (bot parts)

Statements (PNG, PDF, text, CSV, QR link), batch statements job; building summary, ledgers, trial balance, income statement, balance sheet per fund, unpaid list, bank reconciliation; Mellat SMS and statement templates and import with matching; people's bank identifiers with bulk import and suggestions; charge estimates.
Bots: statements as image and PDF, and bank SMS text forwarded to the bot for parsing and confirmation (R-0021 FR-8, FR-9).
Verified by: golden images; report totals equal ledger totals; parser sample tests; performance targets.

### M6 — Handover, historical import and export (L) **[R]** — R-0005, R-0015, R-0016

Handover normal and forced, snapshot and PDF; import template generator, staging, validation, dry run, commit, discard, go-live switch; export job with manifest, CSVs and optional encryption; building backup, scheduled backups, backup list, download, upload and restore into a new tenant that takes over the route (R-0025, ADR 0022).
Verified by: snapshot equals ledger; import of a 5-year sample workbook; export manifest checks.

### M7 — Hardening and 1.0 release (M) **[R]** — R-0017 (ClamAV), R-0019

ClamAV option; consistency and audit-chain jobs with alerts; host cron script; backup verification screen; System page with capabilities and overdue-job warning (R-0022 FR-3, FR-6); user documentation fa and en, including bot use and the Windows install guide; ASVS checklist including the bots; performance run on both targets (R-0022 NFR-1, NFR-2); manual accessibility pass; production deployment on the server; full R-0022 AC-1 on a Windows shared host; test report `docs/test-reports/v1.0.0.md`.

Checkpoints (settings): plan acceptance now; unclear requirements as they arise; owner review before each merge to `main`.

## 14. Risks and trade-offs

| # | Risk | Mitigation | Label |
| --- | --- | --- | --- |
| K1 | Allocation or posting bugs | Pure domain code, property tests, per-fund trial balance checks, nightly consistency job | [R] |
| K2 | Calendar errors | Official table with corrected first days; leap, noon-rule and anchor tests | [C] |
| K3 | Mixed-direction text in SkiaSharp | Separate cells, bidirectional run splitter, golden images, M0 spike | [R] |
| K4 | Fluent UI gaps (.NET 10, RTL, no Jalali picker) | M0 spike, own date picker, wrapped components | [R] |
| K5 | Large WebAssembly download | Trimming, lazy loading, Brotli, 5 MB budget in ci.sh | [R] |
| K6 | No hosted CI | release.sh gate, PR evidence, ADR 0006 | [C] |
| K7 | Backups never configured | Runbook, verification date, dashboard warning | [R] |
| K8 | Shared server resources | Container CPU and memory limits, pool limits, disk check | [R] |
| K9 | Bank format changes | Templates with sample tests, manual entry fallback, regex timeouts | [R] |
| K10 | Telegram filtered | Email always on; optional proxy | [C] |
| K11 | AGPL compliance by operators | Footer source link, NOTICE, licence check | [R] |
| K12 | Large scope for one maintainer | Usable milestones, finance first | [R] |
| K13 | Manager unreachable | Forced handover by admin | [C] |
| K14 | Admin also manager | Role recorded per audit event; dashboard notice | [C] |
| K15 | One database user can bypass triggers | Hash chain and nightly checks detect tampering | [C] |
| K16 | The two engines behave differently (locking, triggers, collation) | Same integration and trigger tests on both; engine-specific code only in migrations projects | [R] |
| K17 | Shared host stops the app pool; jobs do not run | Wake-up catch-up, trigger URL, manual run, overdue warning, chunked jobs | [R] |
| K18 | Shared host limits (memory, outbound network, no ASP.NET Core Module) | Requirements listed in the guide; 512 MB target; smoke test before each minor release | [R] |
| K19 | Phone number recycled or SIM swapped gives bot access | Manager keeps phones current; TOTP for privileged roles; links audited and visible to the user | [R] |
| K20 | Bale API differs from Telegram's or Bale is unreachable from abroad | B.1 spike; per-provider quirks and proxy; both bots optional | [R] |
| K21 | Financial data in third-party chats | Private chats only, no phone numbers, user chooses messengers | [R] |
| K22 | Host credentials leak from the deploy tool, or a failed upload leaves a half-updated site | FTPS only with certificate validation; password from the environment or a prompt, never in arguments or logs; site stays behind `app_offline.htm` until a re-run finishes | [R] |
| K23 | Data of one building shown to another (missed tenant filter, wrong ID from a client) | Query filters, tenant-scoped keys and composite foreign keys, tenant from the route only, isolation suite over every endpoint on both engines (ADR 0020) | [R] |
| K24 | Account takeover or wrong linking through phone changes | Managers never edit verified persons; accounts only through the holder's own contact share in the bot; linking on acceptance, with the manager's confirmation when names differ; a number moved in the messenger ends the old holder's sessions (ADR 0021) | [C] |
| K25 | A restore or an uploaded backup damages data or crosses tenants | Signed backups, restore into a new tenant only, no account changes, round-trip and tampering tests (ADR 0022) | [R] |
| K26 | The administrator, now running many buildings, is a single point of failure and of trust | Second administrator recommended; server-side recovery command for a lost administrator TOTP; the administrator only reads building data; administrator actions shown to the building's manager | [R] |
| K27 | Residents lose access to their statements when the manager does not pay | Read-only instead of closed, grace period, reminders, manager keeps export (R-0026) | [C] |
| K29 | Whoever reaches a fresh public installation first becomes administrator (the wizard has no setup code) | Operator finishes the wizard right after deploying; `Setup:WizardEnabled=false` with the `--create-admin` command for installations exposed before setup; the deploy guide says so | [C] |
| K30 | Entering a mobile shows the verified name behind a number | Exact number only, 60 lookups a day per manager by default (set by the administrator), each audited; no roles, buildings or contacts shown (ADR 0021) | [C] |
| K31 | Access depends on the platform bot: the messenger is filtered, unreachable from the server, or a person has no account in it | Bale first (owner's decision), checked by the spike in T.3b; optional proxy (K10); administrator's manual verification on a ticket; building records work without accounts (ADR 0021) | [C] |
| K28 | Payments redirected to a wrong account (a manager edits a provider's IBAN to their own, or a shared record is changed) | Payment details per building, step-up TOTP and audit on change, auditor notice for 30 days, warning when a payee detail equals the manager's or a member's, detail copied onto each expense (R-0027) | [R] |

Trade-offs accepted: single instance with short downtime per release; database safety nets written for two engines; drawing statements in code; import only before go-live; on shared hosting, some jobs run only when triggered or by hand.

## 15. Handbook compliance

Handbook 0.30.0 when this plan was written, read from the pinned local copy; the pin moved to 0.32.0 on 2026-12-14 for usage records per pull request (AGT-15). Rules checked in this plan:

| Rule | How it is met |
| --- | --- |
| WORK-03 | Settings, AGENTS.md, ADRs and checks (M0) exist before the first feature |
| WORK-05 | This planning task changed no source; only documents, settings and the licence |
| DES-01–03, PLAN-01, GEN-10, GEN-11 | Design reviewed step by step with the owner; small verifiable steps; privacy by design (resident counts, hidden contacts) |
| ARCH-01, ARCH-02, MONO-01–04 | ADRs 0001–0016; simplest structure; layer tests; local transactions; stateless instance |
| REQ-02, REQ-05, REQ-09 | One requirement file each with testable acceptance criteria; AC tags in tests |
| BR-01–06 | Trunk-based, short-lived branches named `<type>/<requirement>-<title>`, squash merges, agents on own branches |
| GATE-01–04 | ci.sh, hooks and release.sh; no bypassing; **gap:** no hosted CI (ADR 0006) |
| API-01–08, ERR-03, REL-01–03 | Routes, methods, RFC 9457, sorting, docs in Development only, metadata tests, idempotency |
| DATA-01–05, DBC-01–07 | Identities, change metadata, whole-day filters, one connection, no images in the database; migrations rules |
| FE-03, FE-17–21 | Shared components over Fluent UI; semantic HTML; text in resources; locale formatting; RTL from the start |
| AGT-01–03 | Concerns raised in the concern format; decisions followed and recorded |

Settings overrides and their reasons (handbook.settings.json keeps only non-default values):

| Setting | Value | Reason |
| --- | --- | --- |
| `project.stage` | greenfield | New repository |
| `agents.autonomy`, `agents.topology` | deliver, author-reviewer | Owner's choice |
| `delivery.backend.deployment.strategy` | recreate | One instance; rolling is impossible |
| `delivery.*.deployment.environments` | development, production | No staging environment |
| `delivery.frontend.versioning.scheme` | build-number | Embedded build number (ADR 0015) |
| `delivery.frontend.deployment.featureFlags` | true | Owner's choice |
| `operations.alerting.*` | email + Telegram `ops-alerts` | Owner's choice |
| `backend.jobs.statistics` | database | Job history shown in the app |
| `backend.caching.layers` | http | Owner's choice |
| `backend.logging.sinks` | console, file | No log platform |
| `stackNotes` | dotnet | .NET stack |
| `api.urlStyle`, `api.maxUrlLength` | long, 255 | Owner's choice |
| `api.errorFormat` | rfc9457 | New API without an existing contract (ERR-03) |
| `userDocumentation.serveInApp`, `languages` | true; fa, en | Owner's choice |

Settings removed because they equal the defaults: repositories, requirements, planning, workflow, the other agent settings, branching, backend versioning, architecture, frontend, testing, security, allowed methods, documentation, code comments.

## Additions accepted (2026-12-14) **[C]**

Features the multi-tenancy change needs that the owner did not list, proposed with it and accepted by the owner on 2026-12-14; most are written into R-0023 to R-0027 and ADR 0020 to 0022.

1. **Tenant isolation as a tested property**: the isolation suite and the entity classification test (ADR 0020), run on both engines by ci.sh.
2. **No silent super-user**: the manager sees every administrator action on their building. (Revised 2026-12-14: support access dropped; the administrator reads every building, read-only.)
3. **Administrator recovery**: a second administrator account recommended at setup, and a server-side command (`--reset-admin-2fa`, run on the host) for a lost authenticator, since there is no one above the administrator.
4. **Building lifecycle**: suspend, reactivate, archive, retention and deletion, with export always available until deletion (R-0023 FR-10).
5. **Building switcher and per-building sessions** for people in several buildings (R-0023 FR-8); bots ask which building when the person has more than one (R-0021).
6. **Leaving a building**: a user can end their own membership; the building keeps its `Person` record and history.
7. **Quotas per building**: storage for files and backups, members, and request rate, so one building cannot slow the others; usage shown in the building list.
8. **Grace period, reminders and receipts** for subscriptions (R-0026 FR-6 to FR-9).
9. **Announcements** from the administrator to all managers (maintenance windows, price changes), shown in the app and sent by email or bot.
10. **Terms of service and privacy notice** that each manager accepts when creating a building: the operator now processes the data of many buildings, and buildings must know what happens to their data, including on deletion.
11. **Platform audit chain** for administrator actions with no building (prices, buildings created, releases, merges).
12. **Reserved and offensive route names**: reserved list in R-0023 FR-3; the administrator can change any route on report.
13. **Service providers** (R-0027): service categories, payment history per provider, the manager's merge of duplicate companies, and a warning when a payee's account equals the manager's own.

## Open questions

- None.

## Progress

- 2026-12-11 Planning interview completed; plan, requirements, ADRs and documentation written on branch `docs/R-0000-implementation-plan`.
- 2026-12-11 Corrected Solar Hijri table (293 rows) added as the calendar data file and checked.
- 2026-12-11 .NET 10.0.11 PersianCalendar compared with the table: 0 differences in 293 years; result kept in `src/BuildingHub.Domain/Calendar/`.
- 2026-12-11 Bank Mellat SMS and statement structure captured in synthetic fixtures in `tests/Fixtures/` (no real values); R-0013 updated; R-0020 added for people's bank identifiers.
- 2026-12-11 Owner decisions: one identifier per person, optional encryption at rest, transfer fees as separate lines. **Plan accepted by the owner**; requirements R-0001 to R-0020 moved to `agreed`.
- 2026-12-11 M0 step 0.1: solution skeleton (seven projects, central package versions, analyzers as errors, .editorconfig) and architecture tests for layer directions and the PersianCalendar ban. Test projects for Application, Integration and Web.Client are added with their first tests (an empty xUnit project fails the run).
- 2026-12-11 M0 step 0.4: `SolarHijriCalendar`, `SolarHijriDate`, `Money`, `DateRange` with the calendar tests from the reference document and the .NET comparison test.
- 2026-12-11 M0 step 0.2 (part): `build/ci.sh` (DCO, format, build, tests, vulnerabilities, licences with THIRD-PARTY-NOTICES.md, calendar comparison), `--fast` pre-push hook. Still to do: `release.sh`, compose files, `.env.example`, nginx example.
- 2026-12-11 M0 step 0.3: API host with RFC 9457 errors (404, 405, 400, 500), correlation IDs, Serilog console and file, health checks (503 when the database is down), API rate limit, security headers, trusted proxies, OpenAPI in Development only; `GET system/info`. Integration and endpoint architecture tests.
- 2026-12-11 M0 step 0.7: `BuildingHubDbContext`, first migration with the 14 schemas, migration history in `System`, `--migrate`; Testcontainers fixture (PostgreSQL 17); migration up and down test.
- 2026-12-11 M0 step 0.2 (rest): Dockerfile (non-root, read-only root), compose files, `.env.example`, nginx example, `migrate.sh`, health-check cron script, `release.sh`; image checked end to end against a temporary database.
- 2026-12-11 M0 step 0.5 spike passed: Fluent UI 5.1.0 RTL with Vazirmatn, `JalaliDatePicker`, `MoneyInput`; client download 2,678 KiB; findings in [spikes/m0-5-fluent-ui-rtl.md](spikes/m0-5-fluent-ui-rtl.md). Visual check in a browser is left to the owner.
- 2026-12-11 M0 step 0.6 spike passed: SkiaSharp 4.159 + HarfBuzzSharp 15 statement renderer with a reduced bidi algorithm; Persian and English golden PNGs and an A4 PDF; tests pass inside the runtime image. The .NET 10 images are Ubuntu 24.04 (pinned `10.0-noble`), not Debian. Findings in [spikes/m0-6-statement-rendering.md](spikes/m0-6-statement-rendering.md); golden images await the owner's review.
- 2026-12-11 M0 release check: `release.sh` with a temporary local tag passed the full gate in the SDK container and built the image (431 MB after publishing for one architecture); the image migrated a fresh database and served the client, health and API. SDK raised to 10.0.405 (runtime 10.0.16, the current security release); calendar comparison unchanged. **M0 done in code**; waiting for the owner: golden-image review (0.6), the visual RTL check of the spike page (0.5), and approval of the Microsoft platform packages added in M0 (approved 2026-12-11, recorded in ADR 0016).
- 2026-12-12 M1 split into steps 1.1–1.5 with the owner; approvals for Identity EF Core stores and QRCoder (ADR 0016) and for M1's schema, API and security changes. TOTP enrolment offers the key as text and as an `otpauth://` link besides the QR code, because a phone cannot scan its own screen. HTML prototypes of the M1 screens come before step 1.5.
- 2026-12-12 M1 step 1.1: Identity (`Access.UserAccount`), cookie session with antiforgery header, lockout window, TOTP enrolment and login with recovery codes, role claims refreshed every minute, audit log with database-computed hash chain, setup wizard behind a one-time setup code, Data Protection keys in the database. The fallback authorization policy is not used (it would turn unknown routes into 401); the endpoint architecture test enforces a policy on every API endpoint.
- 2026-12-12 Owner asked to add Windows shared hosting and Telegram and Bale bots. Decisions: SQL Server as the Windows engine, work before M2 (steps 1.6 and 1.7), phone as every account's main identity with bot-only accounts. Added R-0021, R-0022, ADR 0017, ADR 0018, milestone M4B; R-0003 and R-0019 revised.
- 2026-12-12 Owner approved the amendment: R-0021 and R-0022 agreed, ADRs 0017 and 0018 accepted, migrate-at-start on shared hosting and the four Windows and SQL Server packages approved. The bot step-up period is set by the administrator (0–60 minutes, default 15).
- 2026-12-13 Owner asked for a deploy tool in the source that deploys to the shared host. Added R-0022 FR-9, AC-6, AC-7, step 1.8, risk K22; transport, dependency and scope change await approval.
- 2026-12-13 Owner approved the deploy tool: scope change (step 1.8), FTPS as the transport and the `FluentFTP` dependency (ADR 0016); R-0022 FR-9, AC-6 and AC-7 agreed.
- 2026-12-13 M1 step 1.1 merged (PR #3). M1 step 1.2: building settings (`POST building/settings`; the go-live date is fixed once live, the fiscal-year start changes with R-0007 in M2), apartments with dated area, parking and storage values (`building/apartments`, history extended from the latest value on, never rewritten; exclusion constraint with `btree_gist`), `Administration` role policy with acting roles for audit events, per-role endpoint tests. Apartment edits are last-write-wins with an audit trail (no version token), since only the administrator edits them.
- 2026-12-13 PR #5 (step 1.2) was merged into the docs branch of PR #4 one second after PR #4 had been merged, so step 1.2 never reached `main`; step 1.3 is built on top of it.
- 2026-12-13 M1 step 1.3: people (`people/persons`; phone stored normalised; audit events name changed fields, not contact details), ownership and residency tenures (`people/tenures` with `update` and `end`; co-owner shares total 100; an owner-occupied ownership also creates the residency, with the largest co-owner as contact, FR-4), headcounts and vacancy periods (`people/headcounts`, `people/vacancies`, freely corrected or deleted, since issued charges will keep their inputs), occupancy timeline (`people/occupancy`, vacant without a residency or inside a vacancy period). Exclusion constraints `EX_Tenure_NoOverlap`, `EX_Headcount_NoOverlap`, `EX_VacancyPeriod_NoOverlap`. `Management` (manager) and `ManagementRead` (manager, auditor) policies; past-manager, owner and resident reads come with the data scopes in step 1.4. Owner and resident roles from tenures of the linked person, from the first day on and after the end (R-0004 FR-5). R-0002 AC-4 is tested on the client title ("Resident of apartment 5", fa and en); AC-5 covers the zero headcount, the resident-based share itself is tested with charges in M3.
- 2026-12-13 M1 steps 1.2 and 1.3 merged (PR #6, which also brought step 1.2 to `main`). M1 step 1.4: phone numbers stored in international form (`+98…`; earlier national forms converted by the migration) and required on every account, user name optional (Identity's user validator and name claim replaced); accounts created without a password by the administrator or, for a recorded person, by the manager, with invitation codes (7 days) and reset codes (24 hours, R-0003 AC-3) shown once and stored as SHA-256; reset by email through MailKit (ADR 0016) with a queued message and a configured link address, unavailable without email (AC-2); password change and display preferences on the account and in the session; phone change by the manager or administrator, privileged accounts by the administrator only, audited with the last four digits; administrator and auditor assignment and ending by the administrator, manager refused with `access.use_handover` (R-0004 AC-4), exclusion constraint `EX_RoleAssignment_NoOverlap`, the last administrator kept; data scopes for past managers (term dates, no contact details) and owners and residents (own tenures and their dates) on people, tenures, headcounts, vacancies and occupancy (AC-2 and AC-3 tested there until the ledger and statements exist); `Channel` on audit events, covered by the hash. Integration tests now raise the test server's connection limit, since every test class runs its own host.
- 2026-12-13 M1 step 1.4 merged (PR #7). HTML prototypes of the M1 screens in `prototypes/m1/` (UX-01, UX-02): setup wizard, sign-in with the TOTP step, lockout, password reset with and without email and code redemption, TOTP enrolment, apartments with dated attributes, building settings, people with invitations, reset codes and phone change, one apartment's tenures, headcounts, vacancies and occupancy timeline, users and roles, own preferences and password, and the resident's own apartments; each page lists its requirement IDs and shows its empty, error and loading states. Checked in headless Chromium at desktop and phone width, light and dark, with axe (no violations); findings are listed on `prototypes/m1/index.html` (UX-04). Owner's review: the apartment page, codes passed on in person and the role menus accepted; digits drawn by the font (`ss01` in Vazirmatn) with Western text, the administrator setting the building default and each user able to override it (ADR 0019; R-0018 FR-3 and AC-7, R-0003 FR-6).
- 2026-12-14 M1 step 1.5: client pages from the reviewed prototypes on a typed API client (antiforgery header, 30-second timeout, reads retried on network errors and 502–504, writes never repeated, problems with field errors and the correlation ID): setup wizard, sign-in with the TOTP step, forgot password, code redemption, the emailed reset link, TOTP enrolment, own settings and password, building settings, apartments with their dated values, people with invitation and reset codes and phone change, one apartment's tenures, headcounts and vacant periods with a timeline, users and administrator or auditor roles, and the owner's or resident's own apartments. Display options are chosen at start (user preference, then building default, then this browser's choice) and set on the `html` element; digits are drawn by `ss01` and the Persian digit conversion is removed (ADR 0019). Fluent's adopted stylesheet sets large headings and `body { overflow: hidden }` after the page's own CSS, so the app overrides them with `:root`-prefixed rules. bUnit tests run against a fake HTTP back end, one at a time, since the display options are process-wide. axe in headless Chromium: no violations on every M1 page, Persian at desktop (light) and phone width (dark), English light and dark. Owner approved letting cookies follow the request in Development only (no `__Host-` prefix there), since the local stack over plain HTTP could not sign in.
- 2026-12-14 M1 step 1.6: SQL Server as the second engine (R-0022 FR-2, ADR 0017). `Database:Provider` (`PostgreSql` by default, or `SqlServer`) selects the provider; `BuildingHub.Infrastructure.Migrations.SqlServer` starts from one `Baseline` migration that stands for the five PostgreSQL migrations so far (no SQL Server installation existed), and an architecture test keeps the migration names in step from here on. `rowversion` replaces `xmin`; `json` becomes `nvarchar(max)` with `ISJSON`. T-SQL safety nets: audit hash chain under `sp_getapplock` (taken by the application before it inserts audit events, since SQL Server assigns the identity before the trigger runs), append-only trigger plus a foreign-key guard against TRUNCATE, `IX_Building_Single` and `IX_ManagementTerm_Open` on constant computed columns, overlap triggers raising error 51000 with the PostgreSQL constraint's name so the application maps both engines alike. Integration tests choose the engine with `BUILDINGHUB_TEST_DATABASE`; ci.sh runs them on both and fails when either migrations project lags behind the model; the pre-push hook still runs no Docker tests. New direct-SQL safety-net tests and a Persian-text audit chain test pass on both engines; an architecture test keeps database drivers and EF Core providers in Infrastructure and the migrations projects. Packages `Microsoft.EntityFrameworkCore.SqlServer` and `Testcontainers.MsSql` as approved in ADR 0016; the Windows native assets come with the package in step 1.7.
- 2026-12-14 Owner's plan change: multi-tenant from day one with `TenantId`, central accounts, building routes set once by the manager and changed by the administrator on a ticket, installation wizard on by default, tickets and feedback, building backup and restore by the manager, subscriptions with trials and managers' payment claims. Added ADR 0020 (supersedes the single-tenant part of ADR 0001), ADR 0021 (central accounts and phone-number changes, with the fault analysis and its resolution), ADR 0022 (supersedes ADR 0011 in part), R-0023 to R-0026 as drafts, milestone M1T before step 1.7 and M2, backup in M6, risks K23 to K27, proposed additions and open questions. R-0001 FR-1, R-0003 FR-2, FR-5, FR-9 and R-0004 FR-1 to FR-3 are revised when M1T starts.
- 2026-12-14 Owner's plan change: service providers (individuals by phone and reference identity, companies by name in a shared directory, duplicates accepted) with payment details for managers, and each new manager's own payment details. Added R-0027 as draft, planned in M3; R-0012 FR-1 (payee) and its "vendor management" exclusion are revised when R-0027 is agreed; risk K28.
- 2026-12-14 Owner's answers: no setup code in the installation wizard; read-only when the subscription is unpaid; price per apartment with a free limit below X apartments; residents contact their manager outside the app; proposed additions and backup in M6 accepted; people identified by mobile with an optional national code; companies per building; individuals shared as Real parties for every role, with Legal parties for companies and service categories on the building's link; payment details per building. ADR 0020 to 0022 accepted, R-0023 to R-0027 agreed; ADR 0021 rewritten around parties; risks K29 and K30.
- 2026-12-14 Owner's decision: a person's first and last name are kept on the shared Real party (the user's person data), editable by the administrator, by the active manager of the building that first recorded the party, and by the person through a messenger bot linked to that number (bot part in M4B, R-0021 FR-14). ADR 0021 point 4, R-0023 FR-9b and AC-7, R-0021 FR-14.
- 2026-12-14 M1T step T.0: HTML prototypes of the M1T screens in `prototypes/m1t/` (UX-01): installation wizard, the administrator's building list with creation by the manager's mobile, details, route redirects, suspension and archiving, the new manager's first setup (route set once, terms of service), the building switcher with invitations, invitation code and leaving a building, people and companies (adding by mobile with "not this person", the daily lookup limit, people without a mobile, name editing by the creating building only, "number changed hands", invitations), the manager's tickets with support access, the administrator's ticket queue with route change, number release and merging people, feedback, the manager's subscription page and payment claim, the administrator's billing settings and claims, the read-only building and announcements. Each page lists its requirement IDs and states. Checked in headless Chromium with axe at desktop and phone width, light and dark (no violations after the fixes listed on `prototypes/m1t/index.html`). Awaiting the owner's review.
- 2026-12-14 Owner's prototype review: adding by mobile with the verified name shown is kept; lookup limit 60 a day, set by the administrator; people are kept per building with an unverified mobile, and a central (verified) person exists only after the holder verifies their mobile through the platform's one bot, which every user is asked to do at first sign-in; managers send bot links instead of codes; people without a mobile stay tenure holders of the building, with no account; names are stored in the building and edited by the manager until the person is linked; users may decline a building and the manager may invite again; terms of service, sample prices and the administrator's menu accepted. ADR 0021 revised (linking on acceptance with the manager's confirmation when names differ; a number shared by another messenger account moves to it; managers' codes and manager-created accounts removed; manual verification by the administrator as fallback), R-0023 FR-2, FR-6, FR-7, FR-9b, FR-11, FR-12 and AC-5 to AC-11, R-0021 FR-3, FR-6, FR-14 and FR-15, ADR 0018 amended, step T.3 rewritten and T.3b added (verification part of the bot, from M4B), risks K24, K30 and K31; prototypes updated.
- 2026-12-14 Owner's decision: the platform bot uses Bale first; the ADR 0021 revision accepted as proposed (manager's confirmation when names differ, number move in the messenger, manual verification by the administrator, no manager codes, one bot link for everyone). R-0021 and R-0023 agreed.
- 2026-12-14 M1T step T.0 merged (PR #13). Owner's T.1 approvals: the tenancy schema and building routes in the API (`/api/buildinghub/v1/buildings/{route}/...`) and the client (`/{route}/...`); the building's manager configures the building (settings, apartments) and assigns its auditors, the administrator is a platform role that does not read building data (R-0004 revised); until T.2, setup creates the administrator and a first building whose route is entered in the wizard.
- 2026-12-14 M1T step T.1: `Tenancy.Tenant` (route unique and lower case; reserved words include the client's pages and asset folders) and `TenantId` on every building table, with alternate keys `(TenantId, Id)`, composite foreign keys so no row refers to another building's, unique indexes per building, query filters per request and stamping in `SaveChanges` (a row of another building, or a building row outside a building, is refused). A middleware resolves `{route}` after authentication: an unknown or inactive building, or one the caller holds no role in, answers 404 `tenancy.building_not_found`; the caller's roles there are added for the request. Roles: the administrator on the platform (`TenantId` null, `CK_RoleAssignment_Tenant`), auditors per building by its manager (`buildings/{route}/access/role-assignments`); `GET access/session` lists the user's buildings and `GET buildings/{route}/access/session` gives the roles there. One audit chain per building and one for the platform (advisory lock or application lock per chain; the tenant is not hashed). The `Tenancy` migration on both engines turns an existing building into the tenant `building-1` and keeps earlier audit events in the platform chain. Interim until T.3: reset and invitation codes for accounts and phone changes are the administrator's only (managers still invite the people of their building), and a phone change no longer rewrites the people records, which keep their building's mobile (ADR 0021 revised); the manager's screen for auditors comes with T.3. Client: building pages under `/{route}/`, the layout enters the building of the address, a start page to choose among several buildings. Tests: isolation suite over every building endpoint with two buildings, cross-building references refused, migration of an existing installation, entity classification in the architecture tests.
- 2026-12-14 M1T step T.1 merged (PR #14). Owner's decisions at the start of T.2: the platform cannot run without a bot, so buildings are created by users who verified their mobile in the platform bot and become their managers, not by the administrator (R-0023 FR-2, AC-13; building creation moves to T.3b); the administrator reads every building, read-only, and support access is dropped (ADR 0020 revised, R-0023 FR-5, AC-12, R-0004 FR-3, AC-1, R-0024 FR-1, FR-6, AC-2); the administrator's building list includes buildings without a route. The T.0 prototypes still show administrator-created buildings and support access; T.6 builds the pages to the revised requirements.
- 2026-12-14 M1T step T.2: installation wizard (`POST setup`, `Setup:WizardEnabled`, no setup code) creating the administrator only, closed for good by `System.PlatformSettings.InstalledAt`; `--create-admin` server command reading the password from standard input; the setup code removed. Buildings may have no route until their manager sets it once (`POST access/buildings/{id}/route`, `tenancy.route_fixed`); `Tenancy.TenantRoute` keeps every route held, with one unique index over routes in use, so an old route stays with its building while it redirects (308 for the API, 301 for pages, query kept) until the administrator removes the redirect. Administrator: building list with buildings without a route, manager, apartments, members and the manager's last sign-in (`Access.UserAccount.LastSignInAt`; storage shows 0 until files exist), details with route history, route change, redirect removal, suspend (with a reason), reactivate, archive (1, 2 or 5 years; deletion waits for the job runner of step 1.7), each audited in the building's chain; platform settings (lookup limit, bot messenger and user name; token and proxy in T.3b). The administrator enters every building read-only (`ManagementRead`, `ScopedRead` and the data scope include the administrator; POSTs refused with `tenancy.building_read_only`), archived buildings are read-only for members, suspended ones answer members `tenancy.building_suspended`; the building session reports status and read-only. Building creation (`CreateBuilding`) is used by tests until T.3b offers it to verified users. Client: the setup page creates the administrator only; buildings without a route are left out of the switcher until T.6. Migration `InstallationAndRoutes` on both engines copies current routes into the history and creates the settings row (installed when an administrator exists). From this step on, token and model usage is recorded per pull request in `docs/agent-usage/` and in the pull request's description (owner's request; handbook 0.32.0, AGT-15).
- 2026-12-14 M1T step T.2 merged (PR #15). Owner's decisions at the start of T.3: split into T.3 (building records) and T.3a (verified persons, memberships, invitations); the merge of verified persons moves to T.3b; no backward compatibility or data migration until 1.0, so M1 people are not converted and their account links are dropped (ADR 0021); the administrator keeps reset codes only, and account creation with invitation codes is removed (T.3a).
- 2026-12-14 M1T step T.3: `People.BuildingParty` replaces `People.Person` (Real with first and last name, Legal with legal name; unverified mobile; national code or national ID checked by its check digit, duplicates warned about in the save answer); `Identity.Person` (verified person, unique mobile and national code, owns at most one account) and the record's link to it are created here because the lookup and the linked-record rule need them, while verification and acceptance come in T.3a and the bot (tests create verified persons directly); owner and resident roles and data scopes follow linked records through the verified person's account; a linked record's kind, name and mobile cannot be changed by the building (`parties.name_change_not_allowed`, `parties.linked_change_not_allowed`); `POST people/parties/lookup` shows a verified person's name for one exact mobile, audited with the mobile masked, counted per user per platform day in `Identity.MobileLookupDay` against the administrator's limit (`tenancy.lookup_limit`, 429); the manager merges duplicate records (tenures, summed shares and the link move to the survivor); the manager's invitation of a recorded person is removed. API `people/persons` becomes `people/parties`. Migration `BuildingParties` on both engines removes M1 people, their tenures and co-owners instead of converting them (no data migration before 1.0). Client: person form with kind, first and last name or legal name, national code; the account card on the person page is gone until T.3a and T.6.
- 2026-12-15 M1T step T.3 merged (PR #16). Owner's decisions at the start of T.3a: the administrator's manual verification creates the verified person and an account without a password until the bot exists, and the administrator's reset code opens it; the manager assigns auditors to building records, and the role applies once the person accepts (schema change approved); every user but the administrator needs an active membership to enter a building, created by building creation, a manager term or an accepted invitation, while the administrator keeps read-only access without one; the administrator's account phone change is removed.
- 2026-12-15 M1T step T.3a: `Tenancy.Membership` (Invited, Active, Declined, Removed) is checked with the roles on every request, and a change that gives or ends access renews the account's security stamp; `GET access/invitations` lists a verified person's open invitations (unlinked Real records with their mobile and a role, not from buildings they declined or were removed from), `POST .../accept` links the record or, when the names differ after Persian letter normalisation, keeps the acceptance on `BuildingParty.PendingPersonId` until the manager's `confirm-link`, and `POST .../decline` declines; the manager sees a record's invitation status and the bot link, invites again, and releases a number that no longer belongs to the person, which ends the link and membership at once and keeps the record and its tenures; `POST access/persons/verify` is the administrator's manual verification (`Identity.Person.Method` Messenger or Manual); auditor assignments move to records (`RoleAssignment.PartyId`, moved by a merge); account creation, invitation codes, managers' codes and phone changes are removed. Migration `Memberships` on both engines deletes invitation codes and building role assignments instead of converting them (no data migration before 1.0); existing buildings' managers get no membership, so development databases are created again. Client: the Users page verifies a mobile instead of creating an account, and the User page shows whether the mobile is verified. The manager's invitation screens and the invitee's site page come with the client step of M1T.
- 2026-12-18 M1T step T.3a merged (PR #17). Owner's decisions at the start of T.3b: the spike uses a live Bale test bot, whose token stays out of the repository; T.3b is split into T.3b (spike, `Messaging` core, verification, number moves, invitations, sign-in and reset links, bot settings) and T.3c (TOTP in the bot, building creation by verified users, merge of verified persons); the bot token and proxy are set by the administrator in the platform settings, stored encrypted with ASP.NET Data Protection and never returned by the API; schema change approved: a `Messaging` schema (received updates, conversation state, outbox, messenger accounts), one-time link tokens stored hashed in `Identity`, bot columns in `System.PlatformSettings`, on both engines.
- 2026-12-18 M1T step T.3b: spike on a live Bale test bot (`docs/plan/spikes/m1t-3b-bale-bot.md`, probe `build/tools/BaleProbe.cs`): ADR 0018 stands, with the webhook secret as a path segment (Bale documents no secret header), shared numbers without `+`, and Markdown broken in sent text because a backslash does not escape it. `Messaging` core: the port `IMessengerChannel` with a neutral update model, a Telegram-shaped `BotApiChannel` registered as Bale, the webhook `POST messengers/{provider}/updates/{secret}`, long polling with `Messaging:Polling` (development compose), de-duplication (`Messaging.ReceivedUpdate`), conversation state (`Messaging.Conversation`), and the outbox (`Messaging.OutboundMessage`, sent by a worker, giving up on a 403, honouring `retry_after`). The platform bot verifies a mobile from the sender's own contact only (R-0021 AC-2, R-0023 AC-10), asks the name with the building records' name as a suggestion, and creates the verified person and an account, or verifies the unverified account holding the number; a number shared by another messenger account moves to it (R-0023 AC-11): the old person keeps account, links and memberships but loses the verified mobile, their bot links, open links and sessions end, and they are told through the outbox; a change of number on the same messenger account updates the mobile. Invitations are listed, accepted and declined in the bot through the site's use cases, audited with channel `Bale`. One-time sign-in and reset links (`Access.OneTimeLink`, 15 minutes, hashed, in the URL fragment, never stored in the outbox; not for TOTP accounts until T.3c) and client pages `link/sign-in` and `link/reset`; a connect link from the site (`POST access/account/connect-link`) opens the bot for a signed-in unverified account, shown on the start page, and such an account enters no building once the bot is set up (`tenancy.verification_required`). Bot settings by the administrator (`GET`/`POST platform/bot`, `POST platform/bot/connect`): token and proxy encrypted with Data Protection, never returned. Phone numbers are unique among verified accounts. Migration `PlatformBot` on both engines. The number move is audited in the platform chain only, as the tenant scope enters one building per request; the client page for the bot settings comes with T.6.
- 2026-12-18 M1T step T.3b merged (PR #18). Owner's decisions at the start of T.3c: buildings are created on the site by verified users and the bot links to the page; a user may create at most the administrator's per-user limit, a platform default (3) with an optional override per account; privileged accounts finish linking in the bot with a TOTP code typed in the chat, after which sign-in links are allowed and the site still asks for TOTP, while the step-up period and financial step-up wait for M4B; a merge of verified persons starts with the old account signed in on the site, which asks for a merge link that opens the bot in the chat verified as the new person, the person confirms there, and the administrator approves or refuses; the old account survives with its credentials and roles and takes the new mobile, while the new person's memberships, records and messenger link move to it and the bot-made account is locked and kept. Schema change approved: `System.PlatformSettings.MaxBuildingsPerUser`, `Access.UserAccount.MaxBuildings`, `Identity.PersonMerge`, and `MergedIntoId` on `Identity.Person` and `Access.UserAccount`, on both engines.
- 2026-12-18 M1T step T.3c: an account with TOTP is linked to a bot chat only after a current code typed there, which the bot deletes from the chat; a wrong code counts as a failed sign-in and is audited; an account that must have TOTP and has none is sent to the site first. Sign-in links from the bot now open accounts with TOTP too, replacing the password only: the site asks for the code (`TotpRequired`, through a sign-in manager that exposes Identity's two-factor sign-in). Verified users create buildings on the site (`POST access/buildings`, page `account/buildings/new`, linked from the bot's menu, the start page and the account page) and become their managers, sent to TOTP enrolment at once; the administrator creates none; a user creates up to the account's limit (`POST access/users/{id}/building-limit`) or the platform's (`maxBuildingsPerUser` in `platform/settings`, default 3), counting buildings whose first management term is theirs. Merges of verified persons: the old account asks for a merge link on its account page, the person confirms in the chat verified as the new person, and the administrator approves or refuses on the new page `users/merges` (`access/person-merges`); on approval the old account keeps its credentials and roles and takes the new mobile, the new person's records, memberships, management terms, role assignments and messenger links move to it (a duplicate record in a building where the old person is linked already is unlinked for the manager to merge), and the new person and account are kept, locked. `TenantScope.Visit` lets a platform use case change several buildings in one transaction, so the merge and the number move are audited in each building's chain too (closes the T.3b gap against ADR 0021 point 10). Migration `BotTotpBuildingsMerge` on both engines.
- 2026-12-18 M1T step T.3c merged (PR #19). Owner's decisions at the start of T.4: the typed ticket "number release" becomes "manual verification", since the manager releases a number in the building (R-0023 FR-7), and the administrator verifies a record's mobile from the ticket (ADR 0021 point 2); ticket attachments and the feedback screenshot wait for the upload pipeline of M2, and the subscription ticket's payment claim and action come with T.5; notices in the app by unread marks, in the platform bot and by email where configured; schema change approved: a `Support` schema with `Ticket`, `TicketMessage` (building tables) and `Feedback` (central), on both engines; the pages come with T.6.
- 2026-12-19 M1T step T.4: tickets from the active manager (`buildings/{route}/support/tickets`: open, list, read, reply, close, reopen within 14 days) with the states Open, WaitingForManager, WaitingForAdministrator, Resolved and Closed, and the administrator's desk outside any building (`platform/tickets`: every building's tickets, filters by state, category and building, the time the oldest unanswered ticket has waited; answer, resolve, and the decision on a typed ticket). An approved route change changes the route, keeps the old one redirecting and resolves the ticket in one transaction, audited in the building's chain (R-0024 AC-1); an approved manual verification creates the verified person and account with the administrator's message as the audited reason. `BuildingRoutes.ChangeInScopeAsync` and `ManualVerification.VerifyInTransactionAsync` let the ticket run them inside its own transaction. Feedback from every signed-in user (`access/feedback`), seen only by its sender and the administrator (`platform/feedback`, one reply each; AC-3). Notices: unread marks per side, `GET access/support/summary`, a short notice in the platform bot through the outbox, and email after the commit (`IEmailNotices`), with the ticket number and category only. Migration `TicketsAndFeedback` on both engines. Open points: an incoming manager (handover, M6) cannot open tickets yet; tickets of a suspended building cannot be opened by its manager (the building is closed to members), and the read-only gate of T.5 must let tickets through (R-0026 AC-2); the one-time sign-in link for a manually verified person is not handed out in the ticket, since the manager would then hold the person's account, so the administrator's reset code stays the way in.
