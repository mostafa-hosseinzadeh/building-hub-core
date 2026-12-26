# R-0012 — Expenses, other income and money accounts

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0007, R-0008, R-0013, R-0017

## Problem

Managers pay building costs from the bank account, from a cash box or from their own pocket, and receive occasional income (for example rent for an antenna on the roof). Operational and capital costs must be reported separately. Source: planning interview, 2026-12-11.

## Goal

Every expense and income item is categorised, linked to its evidence when available, and posted to the right fund and money account.

## Functional requirements

- **FR-1:** The manager must be able to record an expense with date, cost category, fund, kind (operational or capital/exceptional), amount, payee, description, paid from (bank, cash box, manager personally) and optional attachments. The expense is for the whole building or for one block (R-0028).
- **FR-2:** An expense paid by the manager personally must be credited to "payable to manager" for the current term; the manager must be able to record reimbursement.
- **FR-3:** The manager must be able to record other income with category, fund, amount and money account. Bank interest is one such income; the manager chooses its fund.
- **FR-4:** The system must have exactly one active bank account at a time; the building's manager may replace it, keeping the old one in history and moving the building's money in it with a transfer. Its details, reserve and personal use: R-0029. Accounts for projects come after release 1.0 (R-0031).
- **FR-5:** A warning must be shown when an expense has no attachment; the building's manager must be able to turn the warning off.
- **FR-6:** An expense must be creatable from a parsed bank SMS (R-0013); the raw SMS text is kept with the expense as evidence.

## Acceptance criteria

- **AC-1 (FR-2):** Given the manager paid a 2,000,000 IRR plumber personally, when recorded, then "payable to manager" is 2,000,000 and the bank is unchanged.
- **AC-2 (FR-4, error):** Given an active bank account, when the manager adds a second active one, then it is refused with `treasury.one_active_bank_account`.
- **AC-3 (FR-1):** Given capital and operational expenses in 1404, when the income statement is viewed, then they appear in separate sections.

## Non-functional requirements

- No change from R-0019.

## Constraints

- Payable to manager must be zero or explicitly carried over before a handover (R-0005).

## Assumptions

- None.

## Out of scope

- Purchase orders. Service providers: R-0027.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-22 | FR-4, FR-5, AC-2: the building's manager, not the administrator; FR-1: expenses of one block | Owner's decisions on the steps of M3; the administrator only reads a building's data (R-0023 FR-5) | Project owner, 2026-12-22 |
| 2026-12-23 | FR-3: bank interest; FR-4: account details and personal use in R-0029, several accounts later in R-0031 | Owner's request and answers | Project owner, 2026-12-23 |
| 2026-12-23 | Answers to the questions of the M3 prototypes: an expense is operational or capital by the account of its category; the categories of other income are the income accounts that nothing else posts to; an expense that takes a fund below zero gets the same warning as one of a block; a reimbursement is not above what is owed, from the funds that owe it (questions 4 to 7) | `prototypes/m3/` | Project owner, 2026-12-22 (merge of PR #39) |
| 2026-12-23 | Choices of step 3.3: bank money goes to the account in use now whatever the date, reversals too, so a replaced account stays empty; a replacement is dated from the old account's last entry to today and is not reversed; a deposit or a move between funds takes no more than the fund has there; an expense the manager was paid back for is reversed only after the reimbursement; a fund is short when bank and cash less what it owes to managers is below zero; up to 10 files for a record | Step 3.3 | Project owner, 2026-12-23 (merge of PR #43) |
| 2026-12-25 | With step 3.6, choices for the owner's review: (1) the warnings of a missing attachment and of a short block or fund show while the expense is written and again after it is recorded, and never stop it; (2) the form offers the owner, resident operating and reserve funds, not the shortfall reserve, which money leaves only by a move between funds; (3) other income has a page for each record, which the prototype did not show, because its journal entry leads there; (4) a past manager opens only the manager's account, with all of their own terms, and a manager appointed again sees every term, like any manager; (5) the menu has a new group, Charges and spending, and the cost categories are under Accounting | Client pages of step 3.6 | Proposed; accepted with the merge of the step's pull request |
