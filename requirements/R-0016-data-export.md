# R-0016 — Export all data

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0017, R-0019, ADR 0011

## Problem

The building must never be locked into the system, and an administrator needs a copy of all data for analysis or for moving elsewhere. Backups themselves are handled by the hosting provider. Source: planning interview, 2026-12-11.

## Goal

The administrator can download a complete, documented export of all data.

## Functional requirements

- **FR-1:** The administrator must be able to start an export, re-entering their TOTP code.
- **FR-2:** The export must be a zip with `manifest.json` (app version, schema migration, creation time, row counts per table, SHA-256 per file), one JSON file per table, the uploaded files (optional, on by default), and CSV files for the ledger, trial balance, apartments, balances per tenure and payments.
- **FR-3:** The export must not be encrypted, and its CSV files must open in Excel with Persian text and amounts intact.
- **FR-4:** Exports must be produced by a background job and be downloadable for 7 days, then deleted.
- **FR-5:** Starting and downloading an export must be audited.

## Acceptance criteria

- **AC-1 (FR-2):** Given an export, when the manifest is checked, then each file's SHA-256 matches and row counts equal the database counts at export time.
- **AC-2 (FR-1):** Given a manager without the administrator role, when they request an export, then the response is 403.

## Non-functional requirements

- **NFR-1 (performance):** Export of 5 years for 100 apartments without files completes in under 2 minutes.

## Constraints

- Export is not a backup; there is no in-app restore or scheduled backup (ADR 0011).

## Assumptions

- None.

## Out of scope

- Import of an export file.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-24 | FR-3: no passphrase; the CSV files open in Excel | Owner's decision: the platform's operators are trusted (ADR 0027) | Project owner, 2026-12-24 |
