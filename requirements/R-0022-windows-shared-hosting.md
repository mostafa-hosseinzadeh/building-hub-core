# R-0022 — Deployment on Windows shared hosting

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0016, R-0017, R-0019, ADR 0003, ADR 0007, ADR 0017

## Problem

Many buildings cannot run their own server. Cheap Windows shared hosting (IIS with SQL Server) is widely available, but it gives no Docker, no cron, no shell, limited memory and an application pool that stops when idle. Source: owner's request, 2026-12-12.

## Goal

The whole application (API, WebAssembly client, user documentation) can be installed on a single Windows shared hosting site with a SQL Server database. Features that need what the host lacks are turned off or run by hand.

## Functional requirements

- **FR-1:** Each release must include a Windows package (a zip for one IIS site) that runs the full application with no Docker and no installed .NET runtime.
- **FR-2:** The application must support SQL Server as well as PostgreSQL; an installation uses one engine, chosen in configuration. Every integrity rule enforced in the database (ledger balance, immutability, audit chain, no overlaps) must exist for both engines.
- **FR-3:** A hosting profile (`Container` or `SharedHosting`) must set safe defaults for the host; the administrator's System page must list each capability as on, off or manual, with the reason.
- **FR-4:** Background jobs must run in one of three modes: in-process timers; triggered by a protected URL called from the host's scheduled tasks or an external scheduler; or manual, started from the System page. In every mode a job also runs when it is overdue and the application wakes up.
- **FR-5:** Long jobs (statement batches, exports, consistency checks) must work in short resumable chunks, so a stopped application pool continues them on the next run instead of losing them.
- **FR-6:** The administrator must be warned on the dashboard when a job is overdue by more than its period.
- **FR-7:** Database migrations must be possible without a shell: either applied at start-up behind a maintenance page (opt-in), or with the idempotent SQL script shipped in the package.
- **FR-8:** The deployment documentation must explain the Windows install, upgrade (with `app_offline.htm`), rollback, backups through the host panel, and which features are off.
- **FR-9:** The source must include a deploy tool, run from the operator's computer (Linux or Windows), that installs or upgrades a Windows package on the shared host without copying files by hand: it uploads `app_offline.htm`, uploads only the files that changed, deletes files the new release no longer has, never touches `App_Data` or `appsettings.Production.json`, removes `app_offline.htm`, then checks `/health/ready` and the version reported by `GET system/info`. It must offer a dry run that lists the changes, keep the host password out of command-line arguments and logs, and roll back by deploying an earlier package.

## Acceptance criteria

- **AC-1 (FR-1, FR-2):** Given the Windows package of a release and an empty SQL Server database, when it is uploaded to an IIS site and the setup wizard is completed, then login, a claim approval and a statement image work.
- **AC-2 (FR-4):** Given `Jobs:Mode=Manual` and a nightly consistency check overdue by one day, when the administrator presses "Run now", then the job runs and its result is listed in the job history.
- **AC-3 (FR-4, security):** Given `Jobs:Mode=Triggered`, when the trigger URL is called without the trigger token, then it returns 401 and runs nothing.
- **AC-4 (FR-5):** Given an export job stopped halfway by an application pool recycle, when jobs run again, then it continues from its last checkpoint and the finished export passes the manifest check.
- **AC-6 (FR-9):** Given a site running version N with files in `App_Data` and an `appsettings.Production.json`, when the deploy tool deploys package N+1, then `app_offline.htm` is present while files are copied, `App_Data` and the settings file are unchanged, files removed in N+1 are gone, and the tool exits with success only after `system/info` reports N+1 and `/health/ready` passes.
- **AC-7 (FR-9, security):** Given wrong credentials, a host certificate that fails validation, or a connection lost halfway, when the deploy tool runs, then it stops with a non-zero exit code and a clear message, sends no password in plain text, and running it again completes the deployment.
- **AC-5 (FR-2):** Given each database integrity test, when it runs on PostgreSQL and on SQL Server, then both pass.

## Non-functional requirements

- **NFR-1 (resources):** The application runs within 512 MB of memory on the shared host with 200 apartments and 5 years of data.
- **NFR-2 (performance):** R-0019 NFR-2 applies on the shared host after the application has warmed up; the first request after an idle stop completes within 15 seconds.
- **NFR-3 (compatibility):** IIS 10 with the ASP.NET Core Module, SQL Server 2019 or later (including Express).

## Constraints

- ClamAV, the host cron health check and Docker features are not available on shared hosting.
- Secrets may have to live in a settings file outside the public folder when the host panel offers no environment variables.

## Assumptions

- The host has the ASP.NET Core Module (the .NET hosting bundle) installed, allows a self-contained .NET application and provides HTTPS.

## Out of scope

- Linux shared hosting, MySQL or MariaDB, Windows services or scheduled tasks installed by the application.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-12 | Created as draft; SQL Server chosen for the Windows target, work starts before M2 | Owner's request | — |
| 2026-12-12 | Status agreed | Owner's review | Project owner, 2026-12-12 |
| 2026-12-13 | FR-9, AC-6, AC-7 added: deploy tool for the shared host | Owner's request | Project owner, 2026-12-13 |
