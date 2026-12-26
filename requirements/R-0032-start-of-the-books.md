# R-0032 — Start of a building's books

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0005, R-0007, R-0008, R-0011, R-0012, R-0015, R-0029, ADR 0026

## Problem

A building joins the system in the middle of a year, with money in the bank and with debts. Until these are in the ledger, every balance is wrong, and many buildings have no usable records to import. Source: owner's request, 2026-12-24.

## Goal

A manager starts using the system with a few known figures, and may add the history behind them later (R-0015).

## Functional requirements

- **FR-1:** The manager must be able to start the books in one of two ways: with opening balances on a start day (this requirement), or with imported history that becomes effective first (R-0015). A building that started with opening balances may still import its history later.
- **FR-2:** The first period must run from the start day to the end of that fiscal year. It is called the initial period, may be shorter than a year, and has its own entry numbers and closing, like a gap-filler period (R-0007 FR-5).
- **FR-3:** The manager must be able to enter, for the start day, the debt of each tenure as one sum. A sum belongs to one fund, by default the owner fund for owners and the resident operating fund for residents, and a tenure may have sums in several funds; it may have a day since when it is owed; and a credit of a tenure can be entered in the same way.
- **FR-4:** The manager must be able to enter the initial value of each fund. It is entered as the fund's money in the bank and in the cash box, and what the fund owes to managers. The bank amounts of all funds must equal the building's part of the bank account's opening balance (R-0029 FR-6).
- **FR-5:** The system must calculate each fund's opening balance from these figures (money and debts, less credits and what is owed to managers) and post it as one balanced entry per fund on the start day. The manager sees this opening balance sheet before confirming it.
- **FR-6:** Money received or spent before the start day must not be entered in the initial period. It comes only with imported history.
- **FR-7:** The figures must stay a draft that can be filled in over several visits. Confirming them needs a TOTP code; until then nothing is posted, and charges, payments and expenses cannot be recorded.
- **FR-8:** After confirmation, owners and residents must see their opening debt, marked as such. They cannot accept or reject it. It is paid like any other debt.
- **FR-9:** The manager must be able to correct a confirmed figure while the initial period is open, with a reason. The old entry is reversed and a new one posted, and the tenure sees the change. An opening debt is not reduced below what was already paid of it.

## Acceptance criteria

- **AC-1 (FR-4, FR-5):** Given the resident operating fund with 50,000,000 IRR in the bank, 2,000,000 in the cash box, 8,000,000 of residents' debts, 1,000,000 of credits and 4,000,000 owed to the manager, when the manager confirms, then the fund's opening balance is 55,000,000 and its entry balances.
- **AC-2 (FR-4, error):** Given a bank account whose building's part is 80,000,000 IRR and funds with 79,000,000 in the bank together, when the manager confirms, then it is refused with `ledger.opening_bank_differs`, which states the difference.
- **AC-3 (FR-2):** Given fiscal years from 1 Farvardin and a start day of 1405/07/15, when the books start, then the initial period is 1405/07/15 to the last day of Esfand 1405 and the next year starts on 1406/01/01.
- **AC-4 (FR-6, error):** Given that start day, when an expense dated 1405/07/14 is recorded, then it is refused with `ledger.no_fiscal_year`.
- **AC-5 (FR-8):** Given an opening debt of 3,000,000 IRR of apartment 5's resident, when the resident signs in, then the debt is shown as an opening debt without a way to accept or reject it.
- **AC-6 (FR-7, error):** Given opening balances not yet confirmed, when a charge is issued, then it is refused with `ledger.books_not_started`.

## Non-functional requirements

- **NFR-1 (integrity):** After confirmation the trial balance of each fund is zero (R-0007 NFR-1).

## Constraints

- The books start once. The go-live date (R-0015) is the start day and does not change afterwards.

## Assumptions

- A manager knows the debts and the money of the start day, or can agree on them outside the system.

## Out of scope

- Disputes about opening debts inside the system.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-24 | Created | Owner's answer to the question of step 3.3 (PR #43): how a building's first money enters the ledger | Project owner, 2026-12-24 |
| 2026-12-24 | Items marked [Proposed] accepted; marks removed | Owner's review of PR #44 | Project owner, 2026-12-24 |
| 2026-12-25 | With step 3.5a, choices for the owner's review: (1) the start day is the go-live date of the building settings; books do not start on a day still ahead, nor with a debt or a tenure from after that day, and somebody who left before it may still owe; (2) the manager confirms or corrects only the figures that were shown (`ledger.opening_balances_changed`), and a correction needs a TOTP code too; (3) drafts of charges can be made before the start, issuing them not; (4) a building without money or debts may start with empty figures; (5) a bank account entered before the start holds the balance of the start day; later its building's part changes only together with the opening balances; (6) what a fund owes to a manager belongs to a management term in the system; (7) a correction cannot bring that below what the manager was paid back | Implementation of step 3.5a | Project owner, 2026-12-25 (merge of PR #49) |
| 2026-12-26 | Prototype of the start of the books and of an opening debt as its payer sees it, with eight questions and a proposed answer each (`prototypes/m3/index.html`); the pages and AC-5 follow in step 3.7b after the owner's review | UX-01, step 3.7a | Project owner, 2026-12-26 (all eight proposed answers accepted) |
| 2026-12-26 | With step 3.7b, choices for the owner's review: (1) every co-owner sees the whole opening debt of their ownership, as it is one debt; (2) a manager or auditor who lives in the building sees their own there too; (3) a correction that only changes the day a debt is owed since is not told to the payer, who sees the new day; (4) a figure that a correction added or took back is shown as added on that day, or as 0 with the amount before; (5) of several corrections the last one is told; (6) apartments without an owner or a resident on the start day are named below the table; (7) "Confirm" saves what was typed first, so only saved figures are confirmed; (8) the correction can change the building's part of the bank account in the same form | Implementation of step 3.7b | Waiting for the owner's review |
