# R-0013 — Bank statement import and SMS parsing

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0010, R-0011, R-0012, R-0020; samples in `tests/Fixtures/` (anonymised)

## Problem

The manager receives a bank SMS for every deposit and withdrawal on the building account and can download statements from internet banking. Typing these into the system by hand is slow and error-prone. Source: planning interview, 2026-12-11.

## Goal

Bank data enters the system by paste or file, is matched to claims and expenses, and is never posted without the manager's confirmation.

## Functional requirements

- **FR-1:** The manager must be able to paste one or more bank SMS messages; the system must parse account, direction, amount, balance after, and date and time (and a reference when the bank sends one) using per-bank templates. The first template is Bank Mellat (format in `tests/Fixtures/README.md`); its two-digit Solar Hijri year `YY` means `14YY`.
- **FR-2:** A parsed deposit must be suggested as a match for a pending claim (same amount, near date or same reference) or turned into a direct payment for a chosen tenure; a parsed withdrawal must become a draft expense.
- **FR-3:** The manager must be able to import CSV or Excel statements for the single active bank account using a saved column mapping per bank.
- **FR-4:** Bank transactions must be deduplicated across SMS and statement imports by account, direction, amount, balance after, and date and time to the minute (SMS messages carry no reference). The statement's serial number is stored when present.
- **FR-5:** Each imported transaction must be matched to at most one payment, expense, other income, refund or transfer, or marked personal (R-0029 FR-7), or ignored with a reason. The other party may be a person, a provider or company of the building (R-0020, R-0027), or the bank itself, for fees and interest.
- **FR-6:** Nothing parsed or imported must post to the ledger until the manager confirms it.
- **FR-7:** A message that no template can read must produce a clear "could not read" result and allow manual entry.
- **FR-8:** Statement import must normalise headers and text (Arabic ي and ك to Persian ی and ک, Persian digits to Western, repeated spaces) before matching columns and patterns.
- **FR-9:** Statement import must check balance continuity (previous balance + credit − debit = balance) and show a warning where it breaks.
- **FR-10:** Withdrawals must get a suggested cost category from description patterns (water bill → Water, electricity bill → Electricity); the manager confirms.
- **FR-11:** Templates are named by bank; the current building bank is Bank Mellat, so the first templates are `Mellat` SMS and `Mellat` statement.
- **FR-12:** The counterparty column of statement rows must be matched against people's bank identifiers (R-0020) to suggest the person and tenure.
- **FR-13:** A transfer withdrawal that includes a bank fee must be recorded as two lines: the transfer amount (to the chosen expense, reimbursement or refund) and the fee as a separate expense in Bank fees (5600). The fee is suggested from a per-bank fee table in configuration (for example card-to-card and account transfer fees) and the manager can correct it.

## Acceptance criteria

- **AC-1 (FR-1):** Given `tests/Fixtures/Sms/sms-deposit.txt`, when pasted, then the result is: account 1234567890, deposit, 2,500,000 IRR, balance 31,240,000, 1403/11/08 09:41.
- **AC-1b (FR-1):** Given `tests/Fixtures/Sms/sms-withdrawal.txt`, when pasted, then the result is: withdrawal, 4,350,000 IRR, balance 26,890,000, 1403/11/12 18:05, and a draft expense is offered.
- **AC-2 (FR-4):** Given a statement imported twice, when the second import completes, then it reports all rows as duplicates and creates nothing.
- **AC-3 (FR-2):** Given a pending claim of 5,000,000 on 1404/02/10 and a parsed deposit of 5,000,000 on 1404/02/10, when the manager opens the deposit, then the claim is the first suggestion.
- **AC-4 (FR-3, FR-8):** Given `tests/Fixtures/BankImport/mellat-statement-sample.csv`, when imported with the Mellat profile, then 55 transactions are read with correct direction, amount, balance, date and time, although the header spells رديف with ي.
- **AC-5 (FR-4):** Given a deposit created from an SMS, when a statement containing the same account, amount, balance after and minute is imported, then the row is matched to the existing transaction, not duplicated.
- **AC-6 (FR-9):** Given the sample statement (non-contiguous blocks), when imported, then exactly 6 continuity warnings appear, at rows 13, 19, 26, 27, 28 and 55.
- **AC-8 (FR-13):** Given a withdrawal of 3,006,000 and a configured card-to-card fee of 6,000, when the draft expense opens, then it shows 3,000,000 for the transfer and 6,000 for Bank fees.
- **AC-7 (FR-10):** Given the row `برداشت قبض آب(همراه بانک)شماره…`, when the draft expense opens, then the suggested category is Water.

## Non-functional requirements

- **NFR-1 (security):** Every regular expression runs with a timeout of 100 ms (ReDoS).

## Constraints

- One active bank account at a time in release 1.0 (several: R-0031).
- An uploaded statement file is not kept after its rows are read (R-0029 FR-9, proposed).
- Templates are part of the code, each with sample tests; a format change needs a release.

## Assumptions

- The first supported bank is Bank Mellat (SMS and CSV statement export). Other banks are added when samples are provided.

## Out of scope

- Direct bank API connections (commercial product).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | FR-13: transfer fees recorded separately | Owner decision | Project owner |
| 2026-12-11 | Counterparty matching through R-0020; templates named by bank (Mellat) | Owner request | Project owner |
| 2026-12-11 | Bank Mellat SMS and statement formats; dedupe without reference; FR-8 to FR-10; fixture-based criteria | Owner supplied samples | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-23 | FR-5: personal rows, more kinds of match, the bank as the other party; constraint on the uploaded file (proposed) | R-0029 | Project owner, 2026-12-23 |
