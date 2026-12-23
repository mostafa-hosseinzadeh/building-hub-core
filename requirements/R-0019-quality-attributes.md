# R-0019 — Quality attributes: security, audit, observability, performance, accessibility, operations

- **Status:** agreed
- **Owner:** Project owner
- **Related:** all requirements; ADRs 0006, 0007, 0010, 0011, 0013

## Problem

The system handles money and personal data for real buildings in production. It must be secure, auditable, observable and accessible, and run reliably on one server. Source: planning interview, 2026-12-11.

## Goal

Measurable quality targets that every milestone is checked against.

## Functional requirements

- **FR-1 (audit):** Every create, change and financial action must write an append-only audit event with time, user, role acted as, action, record, changes, correlation ID and a hash of the previous event; a nightly job must verify the chain.
- **FR-2 (observability):** The app must expose `/health/live` and `/health/ready` (database and file storage), write structured logs to console and rotating files, and keep job run statistics in the database for 30 days (on shared hosting, file logs only; R-0022).
- **FR-3 (alerting):** Alerts at warning or above must be sent by email and, where configured, a Bale channel (Telegram after release 1.0), with recoveries; each messenger must support an optional proxy, off by default; a host cron script (or, on shared hosting, an external uptime monitor) must alert when the app is unreachable.
- **FR-4 (consistency):** A nightly job must check that each fund balances, obligation paid amounts match allocations, and tenure balances match the ledger, and alert on any difference.
- **FR-5 (backup awareness):** The administrator must be able to record the date of the last verified restore; the dashboard must warn after 30 days.
- **FR-6 (AGPL):** Every page must show a "Source code" link to the exact released version.

## Acceptance criteria

- **AC-1 (FR-1):** Given an audit event modified directly in the database, when the nightly job runs, then an alert names the first broken event.
- **AC-2 (FR-2):** Given the database is down, when `/health/ready` is called, then it returns 503 within 5 seconds.
- **AC-3 (FR-6):** Given release v1.2.0, when the footer link is followed, then it opens the source at tag v1.2.0.

## Non-functional requirements

- **NFR-1 (security):** OWASP ASVS 5.0 level 2, verified by checklist per minor release; no high or critical known vulnerabilities in dependencies at release.
- **NFR-2 (performance):** 95th percentile API response under 500 ms for 50 concurrent users with 200 apartments and 5 years of data.
- **NFR-3 (client size):** WebAssembly first load at most 5 MB compressed; interactive within 5 s on a mid-range phone over 4G.
- **NFR-4 (accessibility):** WCAG 2.2 AA; automated axe checks on every page in E2E tests with no serious or critical violations; manual keyboard and screen reader pass per minor release.
- **NFR-5 (compatibility):** Latest two versions of Chrome, Firefox, Safari and Samsung Internet; screens from 360 px wide.
- **NFR-6 (availability):** Single instance; planned downtime per release under 2 minutes.
- **NFR-7 (privacy):** Personal data is limited to what calculations and contact need; contact details hidden from past managers; no third-party network calls from the client.
- **NFR-8 (maintainability):** Architecture tests enforce layer rules; line coverage of Domain at least 90%.

## Constraints

- Production on one Docker host with the existing nginx; database and files outside containers (ADR 0007), or on one Windows shared hosting site with SQL Server (R-0022, ADR 0017).

## Assumptions

- None.

## Out of scope

- High availability and multi-instance deployment.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-12 | FR-2, FR-3 and constraints cover Windows shared hosting and Bale alerts | R-0021, R-0022 | Project owner, 2026-12-12 |
| 2026-12-23 | FR-3: Bale channel in release 1.0, Telegram later | R-0021 | Project owner, 2026-12-23 |
