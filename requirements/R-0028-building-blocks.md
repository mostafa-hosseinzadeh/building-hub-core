# R-0028 — Building blocks

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0001, R-0004, R-0006, R-0008, R-0012, R-0014, R-0015, ADR 0023

## Problem

Some buildings have several blocks. Some of their costs belong to one block, such as repairing its roof or its own water bill, and only that block's apartments should pay them. Most buildings have one block and should not have to think about it. Source: owner's decision, 2026-12-22.

## Goal

The manager records costs, charges and rules for the whole building or for one block, and sees what each block paid, spent and has left. A building with one block never sees the word.

## Functional requirements

- **FR-1:** Every apartment must belong to exactly one block. A new building gets one block, and its apartments go into it.
- **FR-2:** While a building has one block, no page, filter, report, statement or import error may mention blocks, except the section of the building settings where the manager divides the building and a short note on the page that creates a building. The note says when to divide it and what cannot be changed later. When the manager adds the second block, they also name the first and choose the apartments of the second.
- **FR-3:** The manager must be able to add, rename and order blocks, and remove a block that has no apartment and no record. Lists show the blocks in the manager's order. The auditor and the administrator read the blocks.
- **FR-4:** Apartment numbers must be unique within a block. With more than one block, the block's name must be shown with the number everywhere (for example "A-1"). The apartment list is grouped by block.
- **FR-5:** The manager must be able to move an apartment to another block until a charge for a single block has been issued to it; after that its block is fixed. Charges for the whole building do not fix it, so a building in use can still be divided into blocks.
- **FR-6:** An expense, other income, a charge line, a recurring template line and a rule must each be for the whole building (the default) or for one block. A charge line for a block is split among that block's apartments only. It may follow a rule of the building or of that block; a line for the whole building follows building rules only.
- **FR-7:** Funds and money accounts must stay shared by the whole building. Journal lines carry the block of the record behind them, and the system must show for each block and fund what was charged, collected, spent and is left. An expense that takes a block's money below zero gives a warning, not a refusal.
- **FR-8:** Records made before the second block was added must stay records of the whole building.
- **FR-9:** With more than one block, lists and reports of apartments, debts, charges, expenses and the journal must have a block filter.
- **FR-10:** Owners and residents must see reports of the whole building and of their own blocks in full, and of other blocks only the totals per cost category. The manager must be able to open the other blocks' reports in full. The rules of every block are visible to all members.
- **FR-11 (after release 1.0):** When the block shown with an apartment changes (the building is divided, the apartment moves, or its block is renamed), its owners and residents with an account must be notified in the app and in the bot, with one notice for each person and change.

## Acceptance criteria

- **AC-1 (FR-1, FR-2):** Given a new building, when the manager adds an apartment, then no block is asked for or shown, and the apartment is in the building's only block.
- **AC-2 (FR-4):** Given blocks A and B, when apartment 1 is added to each, then both are accepted; a second apartment 1 in block A is refused with `building.apartment_number_taken`.
- **AC-3 (FR-6):** Given block A with 2 apartments and block B with 3, when a roof repair of 10,000,000 IRR for block A is issued with the equal method, then each apartment of A owes 5,000,000 and those of B owe nothing.
- **AC-4 (FR-7):** Given 10,000,000 IRR charged and collected for block A, when an expense of 12,000,000 for block A is entered, then a warning shows that block A would be 2,000,000 short, and the expense can still be saved.
- **AC-5 (FR-5, error):** Given a charge for block A was issued to apartment A-1, when the manager moves it to block B, then it is refused with `building.apartment_block_in_use`.
- **AC-6 (FR-10, security):** Given the default setting, when a resident of block A requests block B's expense list, then the answer is 403, and B's totals per cost category are returned by the summary.

## Constraints

- One manager, one charges account and one set of books per building; a project of one block may have an account of its own after release 1.0 (R-0031). A block with its own manager or its own charges account is a building of its own.
- The setting of FR-10 hides details, not totals: with two blocks, a member can work out the other block's total from the building's total and their own block's.

## Out of scope

- Costs shared by some blocks only, as a kind of their own: use a line for the whole building with the other apartments exempted.
- Managers, funds or bank accounts per block; blocks inside blocks.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-22 | Created and agreed | Owner's decision when agreeing the steps of M3: shared funds with a block label, summaries of other blocks by default, numbers unique per block | Project owner, 2026-12-22 |
| 2026-12-22 | FR-2: exception for the section of the settings that divides the building; FR-3: order and readers; FR-4: list grouped by block | Review of the M3 prototypes (`prototypes/m3/`, proposals 1 and 2, UX-04) | Project owner, 2026-12-22 (merge of PR #39) |
| 2026-12-22 | With step 3.1: each line of an adjusting entry may name a block of its own; a rule's block is chosen when it is added and does not change; a block's name has at most 20 characters and is unique whatever its letter case | Implementation of step 3.1 | Project owner, 2026-12-23 (merge of PR #40) |
| 2026-12-23 | FR-2: the page that creates a building tells the manager about blocks | Owner's request in the review of step 3.1 | Project owner, 2026-12-23 |
| 2026-12-23 | FR-11: notices of block changes, after release 1.0; constraint: accounts of projects | Owner's request; R-0031 | Project owner, 2026-12-23 |
| 2026-12-23 | FR-7: money left is charged less spent, with the collected amount beside it (question 3 of the M3 prototypes); charged counts all income recorded for the block, other income included | `prototypes/m3/`, step 3.3 | Project owner, 2026-12-22 (merge of PR #39); other income: merge of PR #43 |
| 2026-12-24 | FR-5, with step 3.5: a reversed charge fixes the block too, the number may still change, and dividing a building again refuses such an apartment | Implementation of step 3.5 | Project owner, 2026-12-24 (merge of PR #48) |
| 2026-12-25 | FR-7, with step 3.6: before saving, the expense form works out the shortage of the block from the money left that the server reports, and the page of the recorded expense shows the server's own figure; AC-4 is tested in the client | Client pages of step 3.6 | Proposed; accepted with the merge of the step's pull request |
