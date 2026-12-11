# R-0013 — Bank statement import and SMS parsing

- **Status:** draft
- **Owner:** Project owner
- **Related:** R-0010, R-0011, R-0012

## Problem

The manager receives a bank SMS for every deposit and withdrawal on the building account and can download statements from internet banking. Typing these into the system by hand is slow and error-prone. Source: planning interview, 2026-12-11.

## Goal

Bank data enters the system by paste or file, is matched to claims and expenses, and is never posted without the manager's confirmation.

## Functional requirements

- **FR-1:** The manager must be able to paste one or more bank SMS messages; the system must parse amount, direction, date and time, reference and balance using per-bank templates.
- **FR-2:** A parsed deposit must be suggested as a match for a pending claim (same amount, near date or same reference) or turned into a direct payment for a chosen tenure; a parsed withdrawal must become a draft expense.
- **FR-3:** The manager must be able to import CSV or Excel statements for the single active bank account using a saved column mapping per bank.
- **FR-4:** Imported transactions must be deduplicated by a hash of account, date, amount, direction and reference.
- **FR-5:** Each imported transaction must be matched to at most one payment or expense, or marked ignored with a reason.
- **FR-6:** Nothing parsed or imported must post to the ledger until the manager confirms it.
- **FR-7:** A message that no template can read must produce a clear "could not read" result and allow manual entry.

## Acceptance criteria

- **AC-1 (FR-1):** Given a sample deposit SMS from a supported bank, when pasted, then amount, date, time and reference are extracted exactly (tests use anonymised samples).
- **AC-2 (FR-4):** Given a statement imported twice, when the second import completes, then it reports all rows as duplicates and creates nothing.
- **AC-3 (FR-2):** Given a pending claim of 5,000,000 on 1404/02/10 and a parsed deposit of 5,000,000 on 1404/02/10, when the manager opens the deposit, then the claim is the first suggestion.

## Non-functional requirements

- **NFR-1 (security):** Every regular expression runs with a timeout of 100 ms (ReDoS).

## Constraints

- One active bank account at a time.
- Templates are part of the code, each with sample tests; a format change needs a release.

## Assumptions

- Initial templates cover the banks for which the owner provides anonymised SMS and statement samples.

## Out of scope

- Direct bank API connections (commercial product).

## Open questions

- [ ] Which banks and sample messages to support first — Project owner, before milestone 5.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
