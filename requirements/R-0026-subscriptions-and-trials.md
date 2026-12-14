# R-0026 — Building subscriptions, trials and access when unpaid

- **Status:** draft
- **Owner:** Project owner
- **Related:** R-0010, R-0016, R-0023, R-0024, ADR 0020

## Problem

Running the installation costs the operator hosting and operation expenses. The administrator needs to charge each building a fee, give trials, and limit buildings that do not pay. Source: owner's decision, 2026-12-14.

## Goal

The administrator sets fees per period and trials. Managers claim their payments much as residents claim theirs (R-0010); a period becomes active when the administrator accepts the claim. A building without an active period or trial is out of access, with a clear message.

## Functional requirements

- **FR-1:** The administrator must be able to set subscription prices for monthly, quarterly and annual periods (whole rials), each period enabled or disabled. A price change applies to periods that start after it.
- **FR-2:** The administrator must be able to turn the subscription requirement on or off for the installation and for each building (for example, free buildings).
- **FR-3:** The administrator must be able to set the trial length in days (default 30) for new buildings, and to extend one building's trial.
- **FR-4:** A manager must be able to register a subscription payment claim: chosen period, amount, payment date, reference and a receipt image or text. The claim is linked to a ticket (R-0024).
- **FR-5:** The administrator must be able to accept the claim, which makes the period active from the later of the claim's start and the end of the current period. They may also reject it with a reason, or ask for more information. Each action is audited and notified.
- **FR-6:** The manager must see the subscription state: trial or active until a date, the claims and their states, and a reminder 14, 7 and 1 days before the end.
- **FR-7:** After the end of the trial or the last active period, a grace period applies (set by the administrator, default 7 days). During it, a banner is shown to the manager.
- **FR-8:** After the grace period, the building is out of access:
  - Every member sees a message that the subscription fee is not paid. It explains that the fee covers hosting and operation expenses and tells them to contact the manager.
  - The manager can still sign in to the subscription page, tickets and export (R-0016), and nothing else.
  - No data is deleted, and access returns as soon as a period is accepted.
- **FR-9:** Subscription money is the operator's, not the building's: it is never posted to the building's ledger (R-0007). It is recorded in the platform's own `Billing` tables, with a receipt the manager can download.

## Acceptance criteria

- **AC-1 (FR-8):** Given a building whose last period ended 8 days ago with the default grace period, when a resident opens the site, then they see the unpaid-subscription message and no building data.
- **AC-2 (FR-8):** In the same case, when the manager signs in, then they can open the subscription page, tickets and export, and every other endpoint answers 402 with `billing.subscription_inactive`.
- **AC-3 (FR-5):** Given an accepted quarterly claim while 10 days of the current period remain, then the new period starts after those 10 days.
- **AC-4 (FR-9):** No `Ledger` row is written by any subscription action.

## Out of scope

- Online payment gateways (out of scope for the project); automatic invoices with tax; prorated refunds.

## Open questions

- Should out of access be read-only for members instead of closed (members keep seeing their own statements)? The owner asked for no access; read-only is gentler for residents who did nothing wrong.
- Price per building or per apartment count? Assumed per building with three period prices.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-14 | Created as draft | Owner's decision | — |
