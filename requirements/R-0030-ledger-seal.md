# R-0030 — Proof that posted entries were not changed

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0007, R-0019, R-0025, ADR 0025

## Problem

Triggers stop changes of posted entries, but whoever holds the database can turn them off and change an amount directly. Nobody would notice, and the original would be lost. Source: owner's request, 2026-12-23.

## Goal

A change of the ledger made outside the application is noticed, shows what the entry was and what was changed, and can be put back.

## Functional requirements

Release 1.0:

- **FR-1:** Posting an entry must store, in the same transaction, a signed copy of the entry and its lines. The signature needs a key that is not in the database, and covers the signature of the entry before it, so that a changed, removed, inserted or reordered entry is found.
- **FR-2:** This must hold from the first posted entry; an entry posted without a copy cannot be proven later.
- **FR-3:** A nightly job must check every entry against its copy, the signatures and the numbers without gaps, and alert when something differs (R-0019 FR-3).
- **FR-4:** In production the application must not start without the key. The key can be replaced; copies signed with earlier keys stay verifiable while those keys are configured.

After release 1.0:

- **FR-5:** An API answer that lists entries must check them and mark each changed one, with the names of the changed fields; the manager and the auditor also get the original values. Reports state when the last nightly check ran and whether it found something.
- **FR-6:** The manager must be able to put a changed entry back to its signed copy, never to typed values, with step-up TOTP and a reason. The repair is audited with both versions, and the auditor is notified.
- **FR-7:** When the copy itself does not verify, a repair must be refused and the manager pointed to restoring a backup (R-0025).

## Acceptance criteria

Release 1.0:

- **AC-1 (FR-1, FR-3):** Given a posted entry whose amount was changed in the database with the triggers off, when the nightly job runs, then an alert names the building, the fiscal year and the entry number.
- **AC-2 (FR-1, FR-3):** Given an entry and its copy deleted together from the middle of a year, when the job runs, then the gap is reported.
- **AC-3 (FR-1, security):** Given a copy changed together with its entry, without the key, when the job runs, then the signature does not verify and it is reported.
- **AC-4 (FR-4):** Given no key, when the application starts in production, then it stops with a message naming the setting.

After release 1.0:

- **AC-5 (FR-5):** Given a line changed from 5,000,000 to 500,000 IRR, when the auditor opens the entry, then it is marked, and 5,000,000 is shown as the original of that amount.
- **AC-6 (FR-6):** Given that entry, when the manager repairs it, then the amount is 5,000,000 again, both values are in the audit log, and the next check finds nothing.
- **AC-7 (FR-7, error):** Given a copy that does not verify, when the manager repairs its entry, then it is refused with `ledger.seal_broken`.

## Non-functional requirements

- **NFR-1 (performance):** Checking 5 years of a building with 100 apartments takes under 1 minute, in chunks (ADR 0017).

## Constraints

- Whoever holds both the database and the key can forge entries. On shared hosting that is the host.
- Removing the newest entries of a year together with their copies and the counter is found only against the figures of the previous check (ADR 0025).

## Out of scope

- Sealing other tables; the audit log has its own chain (R-0019 FR-1). Publishing signatures outside the installation.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-23 | Created: sealing and nightly check in release 1.0, marking and repair later | Owner's request and answers | Project owner, 2026-12-23; items marked [Proposed] on review |
| 2026-12-23 | Items marked [Proposed] accepted; marks removed | Merge of the pull request without comments (PR #41) | Project owner, 2026-12-23 |
| 2026-12-24 | Choices of step 3.3a: the key is required in every environment, not only in production (FR-4); the check is a job of its own, `LedgerSeal`; what it saw last is kept in a file in the log folder; a finding at the end of a year comes back every night until the operator deletes that file | Implementation of FR-1 to FR-4 | On review of the pull request |
