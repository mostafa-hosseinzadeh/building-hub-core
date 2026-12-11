# R-0011 — Payments, allocation, credit and refunds

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0002, R-0007, R-0010, R-0012

## Problem

People pay more or less than they owe, pay in cash to the manager, and move out with money left over. The manager must track all of it without mixing owner and resident money. Source: planning interview, 2026-12-11.

## Goal

Every rial received is either settling an obligation or held as credit on a tenure, and credit is never lost.

## Functional requirements

- **FR-1:** The manager must be able to record a payment directly (without a claim), into the bank account or the cash box.
- **FR-2:** Credit must belong to a tenure and be held in an advances (liability) account per fund.
- **FR-3:** The manager must be able to apply credit to open obligations of the same tenure.
- **FR-4:** The manager must be able to refund credit from the bank or cash box.
- **FR-5:** The manager must be able to transfer credit to another tenure of the same person (for example when moving to another apartment).
- **FR-6:** The manager must be able to record a cash deposit from the cash box to the bank as a transfer.
- **FR-7:** An unpaid obligation of an ended tenure must be settleable by write-off against the shortfall coverage reserve, with a reason.

## Acceptance criteria

- **AC-1 (FR-3):** Given credit of 500,000 and an open obligation of 800,000, when the manager applies credit, then the obligation has 300,000 outstanding and credit is 0.
- **AC-2 (FR-4, error):** Given credit of 500,000, when a refund of 600,000 is entered, then it is refused with `payments.refund_exceeds_credit`.
- **AC-3 (FR-6):** Given 3,000,000 in the cash box, when 3,000,000 is deposited, then the cash box is 0 and the bank is 3,000,000 higher; fund balances are unchanged.

## Non-functional requirements

- No change from R-0019.

## Constraints

- Credit cannot move between owner and resident roles without a reversing entry and reason.

## Assumptions

- None.

## Out of scope

- Interest on credit.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
