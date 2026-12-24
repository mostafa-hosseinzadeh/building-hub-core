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
- **FR-8:** After a residency has ended, the manager must be able to move its whole unpaid debt, with a reason, to the ownership tenure or, by agreement, to the running residency of the same apartment. Only the unpaid part moves; it keeps its due dates, the original debts keep their history and are marked as moved, and the receiver sees where the debt came from. It is audited, refused while a claim on the debt is pending, and can be taken back until something is paid on it.
- **FR-9:** A move to the new resident must wait for their answer. Until then the debt stays with the former resident and is not counted as the new resident's. If they accept, it moves to them; if they deny it, it moves to the ownership tenure. The manager may withdraw the request before the answer. For a resident without an account, the manager records the answer, with a note or a signed file. Each request and answer is kept and audited.
- **FR-10:** The manager must be able to deactivate a debt whose due date is more than two years past, and make it effective again, with a reason each time. Debts stay effective until the manager deactivates them. A deactivated debt is not counted as owed or overdue, takes no payment or credit and is not moved; it stays in the ledger and its history, and reports show such debts on a line of their own. It is not a write-off (FR-7). It is audited, and refused while a claim on the debt is pending.
- **FR-11:** An opening debt (R-0032) must be paid, credited, moved and deactivated like any other debt. Its due date is the day since when it is owed, or the start day if none was entered.

## Acceptance criteria

- **AC-1 (FR-3):** Given credit of 500,000 and an open obligation of 800,000, when the manager applies credit, then the obligation has 300,000 outstanding and credit is 0.
- **AC-2 (FR-4, error):** Given credit of 500,000, when a refund of 600,000 is entered, then it is refused with `payments.refund_exceeds_credit`.
- **AC-3 (FR-6):** Given 3,000,000 in the cash box, when 3,000,000 is deposited, then the cash box is 0 and the bank is 3,000,000 higher; fund balances are unchanged.
- **AC-4 (FR-8):** Given a resident who left owing 2,000,000 IRR of a 3,000,000 debt, when the manager moves the debt to the owner, then the owner owes 2,000,000 marked with its origin, the former resident owes 0, and the fund's receivables are unchanged in total.
- **AC-5 (FR-8, error):** Given a running residency, when the manager moves its debt, then it is refused with `payments.residency_not_ended`.
- **AC-6 (FR-9):** Given a former resident's debt of 2,000,000 IRR offered to the new resident, when the new resident denies it, then the owner owes it and the new resident owes nothing; had they accepted, they would owe it.
- **AC-7 (FR-10):** Given a debt due 1402/01/10, when the manager deactivates it on 1404/02/01, then it is no longer in the amount owed and the trial balance is unchanged; when it is made effective again, it is owed again.
- **AC-8 (FR-10, error):** Given a debt that is one year overdue, when the manager deactivates it, then it is refused with `payments.debt_too_recent`.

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
| 2026-12-22 | FR-8, AC-4, AC-5: moving a former resident's debt | Owner's decisions on the steps of M3 | Project owner, 2026-12-22 |
| 2026-12-22 | FR-8, FR-9, AC-6: a move to the new resident needs their agreement, and a denied debt goes to the owner; FR-10, AC-7, AC-8: debts over two years old can be deactivated and made effective again | Owner's review of the steps of M3 | Project owner, 2026-12-22 |
| 2026-12-24 | FR-11: opening debts | R-0032 | Project owner, 2026-12-24 |
