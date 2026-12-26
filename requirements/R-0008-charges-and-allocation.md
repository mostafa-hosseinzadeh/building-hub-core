# R-0008 — Charges and allocation

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0001, R-0002, R-0006, R-0007, R-0009, R-0012

## Problem

The manager must split recurring and one-off costs fairly among apartments, using different methods for different costs (for example the fixed monthly charge per apartment, water by residents, gas by area), and must also add lists of debts per apartment marked as owner or resident costs. Doing this by hand causes errors and disputes. Source: planning interview, 2026-12-11.

## Goal

The manager prepares a charge batch, previews each apartment's share, and issues it; the shares always add up to the total and each one explains how it was calculated.

## Functional requirements

- **FR-1:** The manager must be able to create a charge batch for a period (month or custom dates) with one or more lines. Each line is for the whole building or for one block (R-0028).
- **FR-2:** Each line must have a cost category (which sets the payer role, owner or resident, the fund and the account), an amount (total or per apartment), a split method, and optionally a linked expense it recovers.
- **FR-3:** Split methods must be: equal, by area, by resident count (resident-days when day-based proration is used), by custom ratio per apartment, fixed per apartment, and manual list (amount per apartment).
- **FR-4:** Each line must support exemptions (apartments that do not pay) and a vacancy treatment (full, percentage, none) for vacant apartments. Each cost category must hold a default vacancy treatment, which the manager may change on the line: full for base charges, where the manager may set a percentage instead, and none for water, gas and electricity. A rule the line follows takes precedence over the default.
- **FR-5:** A line must either follow a rule version in force (R-0006), whose settings it takes unchanged, or have settings of its own, including day-based or period-end proration; the preview marks such a line "no rule".
- **FR-6:** Allocation must use the largest-remainder method so that shares add up exactly to the line total in whole rials; optional rounding up to a unit (for example 10,000 IRR) posts the difference to a rounding account.
- **FR-7:** An optional collection buffer of 0–10% must create a separate obligation per apartment credited to the shortfall coverage reserve and shown as its own statement line.
- **FR-8:** Preview must show each apartment's share and the inputs used (area, headcount, days, ratio, exemption, vacancy).
- **FR-9:** Issuing must create obligations per tenure and post one journal entry in one transaction; a batch can be reversed only as a whole with a reason.
- **FR-10:** Recurring charge templates must let the manager issue the monthly fixed charge with one action per period; no charge is issued automatically by a timer.
- **FR-11:** Owner contributions for major expenses must be charged to ownership tenures in the Owner fund; the regular reserve contribution goes to the Reserve fund.
- **FR-12:** A line that spans a tenure change must split the share between the tenures by days (day-based) or assign it to the tenure at period end (period-end).
- **FR-13:** A resident cost must be owed by the residency running on each day (day-based) or at period end (period-end), also while the apartment is marked vacant. Where no residency runs, the ownership tenure owes it, and the cost keeps its own fund. Where neither runs, issuing is refused with `charges.no_payer`, naming the apartments.

## Acceptance criteria

- **AC-1 (FR-6):** Given a water bill of 1,000,000 IRR split equally among 3 apartments, when issued, then the shares are 333,334, 333,333 and 333,333 and add up to 1,000,000.
- **AC-2 (FR-3):** Given gas 9,000,000 IRR by area for apartments of 60, 90 and 150 m², when previewed, then the shares are 1,800,000, 2,700,000 and 4,500,000.
- **AC-3 (FR-4):** Given water by residents with vacancy treatment "none" and apartment 3 vacant all month, when issued, then apartment 3 has no water obligation.
- **AC-4 (FR-7):** Given a 5% buffer on a 1,000,000 IRR line for one apartment, when issued, then the statement shows 1,000,000 for the cost and 50,000 for the buffer, credited to the shortfall reserve.
- **AC-5 (FR-12):** Given day-based proration and a resident change on day 11 of a 30-day month, when issued, then the outgoing tenure gets 10/30 and the incoming 20/30 of the apartment's share.
- **AC-6 (FR-9, error):** Given an issued batch with a payment allocated to one of its obligations, when the manager reverses the batch, then it is refused with `charges.batch_has_payments` until those allocations are reversed.
- **AC-7 (FR-4, FR-13):** Given apartment 3 without a residency all month, a base charge of 1,000,000 IRR with vacancy 50% and a water line with vacancy "none", when issued, then its owner owes 500,000 for the base charge and nothing for water.
- **AC-8 (FR-13):** Given a running residency and a vacancy period covering the month, when the base charge is issued, then the resident owes it, not the owner.

## Non-functional requirements

- **NFR-1 (correctness):** Allocation is covered by property tests: for random inputs, shares are non-negative and add up to the total.
- **NFR-2 (performance):** Preview of a 200-apartment batch with 10 lines returns in under 1 second.

## Constraints

- No late fees or early-payment discounts in v1.

## Assumptions

- Due date defaults to the batch issue date plus a configurable number of days (default 10).

## Out of scope

- Metered consumption per apartment (sub-meters).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-22 | FR-1: lines for one block; FR-4: vacancy defaults per cost category; FR-5: lines without a rule; FR-13, AC-7, AC-8: who owes the costs of a vacant apartment | Owner's decisions on the steps of M3 | Project owner, 2026-12-22 |
| 2026-12-23 | FR-2, FR-4: 14 cost categories to start with; the reserve contribution is paid by the resident; a category in use keeps its payer, fund and accounts (question 4 of the M3 prototypes) | `prototypes/m3/`, step 3.3 | Project owner, 2026-12-22 (merge of PR #39) |
| 2026-12-24 | With step 3.4, choices for the owner's review: (1) period-end proration takes everything from the last day of the period: payer, residents, area, ratio and vacancy; (2) a manual amount is charged as entered, also to a vacant apartment, and is still split by days when residents change; (3) an apartment that is lived in without a recorded number of residents stops a line split by residents (`charges.value_missing`) instead of paying nothing, while a vacant one counts as nobody; (4) FR-13 asks for a payer only on days that cost something, so not for exempt apartments or vacancy "none"; (5) a line that nobody would pay is refused (`charges.nobody_pays`); (6) rounding up is per tenure, and the buffer is a percentage of the rounded share | Implementation of the allocation engine | Project owner, 2026-12-24 (merge of PR #47) |
| 2026-12-24 | Answers 8 to 11 of the M3 prototypes: a charge for a period that has not ended uses what is recorded on the day of issue, and later changes do not alter it; a recurring charge is issued once for a period unless that charge was reversed; what vacant and exempt apartments do not pay of a total is shared by the others; a charge is issued only with the shares its preview showed (`charges.preview_outdated`) | `prototypes/m3/`, step 3.5 | Project owner, 2026-12-22 (merge of PR #39) |
| 2026-12-24 | With step 3.5, choices for the owner's review: (1) a line follows the version of its rule in force on the last day of the period, and cannot be issued when there is none; (2) the issue date is not in the future and the due date not before it; (3) a recurring charge counts as issued for a period when an unreversed charge of it has any day of the period, and a draft of it is checked again when it is issued; (4) a draft or a recurring charge uses its cost category as it is on the day of issue, and an issued charge fixes the category, the rule version and the block of its apartments, also after it was reversed; (5) a draft may be deleted, a period is a year at most and a charge has up to 50 lines; (6) an expense a line recovers is a reference: the amounts may differ, and it may be reversed after the charge was issued, not before; (7) dates and people of a tenure may still be corrected after charges: its debts stay with the tenure, so a corrected name is also the name on its debts | Implementation of step 3.5 | Project owner, 2026-12-24 (merge of PR #48) |
| 2026-12-26 | With step 3.7a, choices for the owner's review: (1) a recurring charge is edited on its own page, not in a dialog as in the prototype, because its lines open a form of their own; (2) every change of a line is saved at once; the first line creates a recurring charge, and its last line cannot be removed; (3) a recurring charge issued at once is dated today, and another date goes through a draft; (4) after a reversal, "New draft from this one" starts a charge with the same lines; (5) an expense can be charged from its page, which starts a draft with one line that recovers it; (6) the name of a new charge follows its period until it is edited; (7) the building settings have the days to pay a charge, 0 to 365 | Client pages of step 3.7a | Proposed; accepted with the merge of the step's pull request |
