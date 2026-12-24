# R-0025 — Building backup and restore by the manager

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0016, R-0017, R-0019, R-0023, R-0024, ADR 0022

## Problem

A manager has no way to recover their building from a mistake or keep their own copy of its data. Source: owner's decision, 2026-12-14.

## Goal

The manager backs up and restores their own building, lists backups, downloads them and uploads one, without being able to harm other buildings or central accounts.

## Functional requirements

- **FR-1:** The manager must be able to start a backup of their building. The backup holds all the building's data and files, in the format of ADR 0022.
- **FR-2:** The manager must see the list of backups: time, kind (manual, scheduled, uploaded), size, app version, who made it, and whether it verifies.
- **FR-3:** The manager must be able to download a backup (step-up TOTP; download audited) and delete a manual or uploaded backup. Scheduled backups expire by retention.
- **FR-4:** The manager must be able to upload a backup. It is checked (signature, format version, references, audit chain) before it is listed. A backup without this installation's signature is refused with `backup.foreign_or_altered`, and the manager is pointed to a ticket (R-0024).
- **FR-5:** The manager must be able to restore a listed backup: the system shows what will change (counts per kind, date range); restoring asks for TOTP and builds a new copy of the building. When the copy is complete, it takes over the route, and the current state is archived, read-only, for the retention period. An archived state can be restored the same way.
- **FR-6:** A restore must never create, change or link central accounts. Memberships in the backup become pending invitations (ADR 0021).
- **FR-7:** Scheduled backups run nightly where the hosting profile allows jobs. Retention defaults to 7 daily and 4 weekly copies; the administrator sets the per-building storage quota for backups.
- **FR-8:** While a backup or restore runs, the building shows a notice. Writes are refused with `backup.in_progress` during the takeover step of a restore only.

## Acceptance criteria

- **AC-1 (FR-5):** Given a building with posted entries, when a backup from yesterday is restored, then the building shows yesterday's data, today's state is archived and readable, and no journal entry or audit event was updated or deleted.
- **AC-2 (FR-4, security):** Given a backup whose JSON was edited to carry another building's `TenantId`, when it is uploaded, then it is refused and nothing is written.
- **AC-3 (FR-6, security):** Given a backup listing a manager with phone P, when it is restored, then P gets a pending invitation and no account is created or changed.
- **AC-4:** Round trip: backup, then restore into an empty installation of the other engine, gives the same trial balance, statements and audit-chain verification.

## Non-functional requirements

- **NFR-1 (performance):** Backup and restore of a building with 50 apartments and 5 years of data finish within 5 minutes on the shared-hosting profile, run as a job with checkpoints (ADR 0017).
- **NFR-2 (security):** Backups are signed (ADR 0022) but not encrypted (ADR 0027); download links are single-use and expire after 5 minutes.

## Out of scope

- Restoring part of a building (one table, one date range); restore across major format versions without the migration path that a release provides.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-14 | Created as draft | Owner's decision; supersedes the "in-app backup and restore" exclusion | — |
| 2026-12-14 | Owner's answers recorded; status agreed | Owner's review | Project owner, 2026-12-14 |
| 2026-12-23 | FR-4: the signed copies of journal entries are checked too | R-0030, ADR 0025 | Project owner, 2026-12-23 |
| 2026-12-24 | NFR-2: backups are not encrypted; FR-4: no signed copies of entries to check | Owner's decision: the platform's operators are trusted (ADR 0027) | Project owner, 2026-12-24 |
