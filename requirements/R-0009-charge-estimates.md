# R-0009 — Charge estimates

- **Status:** agreed, for after release 1.0
- **Owner:** Project owner
- **Related:** R-0006, R-0008

## Problem

When the manager sets a new fixed charge, they want to base it on real past costs, for example "the new fixed charge minus the average water bill over the last 12 months", but today they calculate it by hand. Source: planning interview, 2026-12-11.

## Goal

The manager can build an estimate from past actual expenses and turn it into a new charge rule version.

## Functional requirements

- **FR-1:** The manager must be able to create an estimate with a date window and a formula made of terms: fixed amounts and averages, sums or maxima of past expenses per cost category over the window, added or subtracted.
- **FR-2:** The estimate must show the result total and the per-apartment result under a chosen split method.
- **FR-3:** Estimates must be saved as drafts and must never post to the ledger.
- **FR-4:** The manager must be able to turn an estimate into a new rule version or recurring charge template, linked to a decision.

## Acceptance criteria

- **AC-1 (FR-1):** Given water expenses of 6, 8 and 10 million IRR in the last 3 months, when the estimate is "12,000,000 − average(water, 3 months)", then the result is 4,000,000.
- **AC-2 (FR-3):** Given a saved estimate, when the trial balance is viewed, then nothing has changed.

## Non-functional requirements

- No change from R-0019.

## Constraints

- None.

## Assumptions

- Formulas are built from a fixed set of term types, not free-text expressions.

## Out of scope

- Inflation forecasting.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-23 | Moved from M5 to after release 1.0 | Owner: postpone what release 1.0 does not need | Project owner, 2026-12-23 |
