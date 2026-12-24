# R-0007 — Chart of accounts, funds, ledger and fiscal years

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0008, R-0010, R-0011, R-0012, R-0018, ADR 0004, ADR 0009

## Problem

Building finances are often kept in spreadsheets that do not balance and cannot be audited. Owners' money, residents' money and reserves are mixed. Source: planning interview, 2026-12-11.

## Goal

A standard double-entry ledger where each fund always balances, nothing posted can be changed silently, and reports can be produced for any financial period, while data entry stays as simple as filling in a form.

## Functional requirements

- **FR-1:** The system must seed a fixed chart of accounts when a building is created; the building's manager must be able to add accounts, rename them and deactivate unused ones, but not delete or change the type of a used account. Accounts the system posts to itself may be renamed but not deactivated, and an account with a balance in an open fiscal year must not be deactivated.
- **FR-2:** The system must have four funds: Owner, Resident operating, Reserve, Shortfall coverage reserve.
- **FR-3:** Every journal entry must balance within each fund; entries must be immutable after posting; corrections must be reversing entries with a reason. Only adjusting entries are reversed from the journal, once each; an entry that comes from a record (charge, payment, expense) is reversed through that record, and a closing entry by reopening its year. A reversing entry is not reversed.
- **FR-4:** Journal entries must be numbered without gaps within a fiscal year.
- **FR-5:** Fiscal years must default to 1 Farvardin to the last day of Esfand (29 or 30 per the official calendar); the building's manager must be able to change the start day (day 1 to 29 of a month) for future years, creating a gap-filler period, which has its own entry numbers and is closed on its own like a short fiscal year. The change may be cancelled until the gap-filler period starts. The first period of a building starts on the start day of its books (the initial period, R-0032).
- **FR-6:** Months, seasons, fiscal years and gap-filler periods must be reporting boundaries only; the ledger is the single source of data.
- **FR-7:** The building's manager must be able to close a fiscal year (re-entering TOTP), which posts closing entries per fund and blocks further posting in it; reopening requires a reason and TOTP, reverses the closing entries and is audited. Years close in order, after they have ended, and only the last closed year may be reopened.
- **FR-8:** Moving money between funds must require a decision record (R-0006).
- **FR-9:** Users never type debits and credits for normal work; forms (charge, payment, expense, transfer) generate entries. A manual adjusting entry form exists for the manager with a required reason; it must not use receivables, advances, payable to manager or fund balance accounts, which their own forms keep equal to the records behind them. Opening balances have a form of their own (R-0032).

## Acceptance criteria

- **AC-1 (FR-3):** Given an entry with Resident fund debit 100 and Owner fund credit 100, when posted, then it is refused with `ledger.fund_unbalanced`.
- **AC-2 (FR-3):** Given a posted entry, when a correction is needed, then the manager posts a reversal; both entries remain visible and linked.
- **AC-3 (FR-5):** Given fiscal year 1403 (a leap year in the official table), when it is created, then it ends on 1403/12/30.
- **AC-4 (FR-7):** Given a closed fiscal year 1403, when an expense dated 1403/11/10 is posted, then it is refused with `ledger.period_closed`.
- **AC-5 (FR-4):** Given 50 concurrent postings, when they complete, then entry numbers are 1..50 with no gaps or duplicates.

## Non-functional requirements

- **NFR-1 (integrity):** The trial balance per fund is zero after every integration test and in the nightly consistency job.
- **NFR-2 (performance):** Trial balance for 5 years of a 100-apartment building returns in under 2 seconds.

## Constraints

- Amounts are whole rials stored as 64-bit integers (ADR 0004).

## Assumptions

- The fixed chart is a simplified building chart (see docs/domain), not the full national chart of accounts.

## Out of scope

- Tax reporting; payroll.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-21 | FR-1, FR-5, FR-7: the building's manager, not the administrator, edits the chart, changes the fiscal-year start and closes and reopens years; the chart is seeded when a building is created | The administrator only reads a building's data (R-0023 FR-5) | Project owner, 2026-12-21 |
| 2026-12-21 | FR-1: limits of deactivation; FR-3: which entries are reversed from the journal; FR-5: start day 1 to 29, gap-filler period numbered and closed on its own; FR-7: TOTP to reopen, order of closing and reopening; FR-9: accounts a manual entry must not use | Review of the M2 prototypes (`prototypes/m2/`, UX-04) | Project owner, 2026-12-21 |
| 2026-12-23 | FR-3: signed copy of each entry | R-0030, ADR 0025 | Project owner, 2026-12-23 |
| 2026-12-24 | FR-5: initial period; FR-9: opening balances | R-0032 | Project owner, 2026-12-24 |
| 2026-12-24 | FR-3: no signed copy of each entry | Owner's decision: the platform's operators are trusted (ADR 0027) | Project owner, 2026-12-24 |
