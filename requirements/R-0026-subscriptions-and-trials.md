# R-0026 — Building subscriptions, trials and access when unpaid

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0010, R-0016, R-0023, R-0024, ADR 0020

## Problem

Running the installation costs the operator hosting and operation expenses. The administrator needs to charge each building a fee, give trials, and limit buildings that do not pay. Source: owner's decision, 2026-12-14.

## Goal

The administrator sets fees per period and trials. Managers claim their payments much as residents claim theirs (R-0010); a period becomes active when the administrator accepts the claim. A building without an active period or trial is out of access, with a clear message.

## Functional requirements

- **FR-1:** The administrator must be able to set the subscription price per apartment for monthly, quarterly and annual periods (whole rials), each period enabled or disabled. A period's fee is the price times the building's active apartments on the day the claim is registered. A price change applies to periods that start after it.
- **FR-1b:** The administrator must be able to make buildings with fewer than a set number of active apartments free (setting "free below X apartments", off by default). Such buildings need no subscription while they stay below it. When a building reaches the limit, its trial starts.
- **FR-1c:** The administrator must be able to set the operator's deposit account, an IBAN with its holder's name, which managers see on the subscription page and when registering a payment. The IBAN must be `IR` followed by 24 digits and pass the ISO 13616 mod-97 check; unlike R-0020 FR-3, a failure is an error, because managers pay into it. Both are left empty to show no account.
- **FR-2:** The administrator must be able to turn the subscription requirement on or off for the installation and for each building (for example, free buildings).
- **FR-3:** The administrator must be able to set the trial length in days (default 30) for new buildings, and to extend one building's trial.
- **FR-4:** A manager must be able to register a subscription payment claim: chosen period, amount, payment date, reference and a receipt image or text. The claim is linked to a ticket (R-0024).
- **FR-5:** The administrator must be able to accept the claim, which makes the period active from the later of the claim's start and the end of the current period. They may also reject it with a reason, or ask for more information. Each action is audited and notified.
- **FR-6:** The manager must see the subscription state: trial or active until a date, the claims and their states, and a reminder 14, 7 and 1 days before the end.
- **FR-7:** After the end of the trial or the last active period, a grace period applies (set by the administrator, default 7 days). During it, a banner is shown to the manager.
- **FR-8:** After the grace period, the building is read-only (owner's decision, 2026-12-14):
  - Every member keeps reading what their role allows, and sees a banner that the subscription fee is not paid. The banner explains that the fee covers hosting and operation expenses and tells them to contact the manager.
  - Every write is refused, except the manager's subscription claims, tickets and export (R-0016), and jobs that only read.
  - No data is deleted, and writing returns as soon as a period is accepted.
- **FR-9:** Subscription money is the operator's, not the building's: it is never posted to the building's ledger (R-0007). It is recorded in the platform's own `Billing` tables, with a receipt the manager can download.

## Acceptance criteria

- **AC-1 (FR-8):** Given a building whose last period ended 8 days ago with the default grace period, when a resident opens their statements, then they see them with the unpaid-subscription banner.
- **AC-2 (FR-8):** In the same case, when the manager records an expense, then the answer is 402 with `billing.subscription_inactive`; registering a subscription claim, opening a ticket and starting an export succeed.
- **AC-2b (FR-1, FR-1b):** Given a price of 100,000 IRR per apartment per month and a free limit of 10 apartments, when a building with 24 active apartments claims a quarter, then the fee is 7,200,000 IRR; a building with 9 apartments needs no subscription.
- **AC-3 (FR-5):** Given an accepted quarterly claim while 10 days of the current period remain, then the new period starts after those 10 days.
- **AC-4 (FR-9):** No `Ledger` row is written by any subscription action.

## Out of scope

- Online payment gateways (out of scope for the project); automatic invoices with tax; prorated refunds.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-14 | Created as draft | Owner's decision | — |
| 2026-12-14 | Owner's answers recorded (price per apartment, free below X apartments, read-only when unpaid); status agreed | Owner's review | Project owner, 2026-12-14 |
| 2026-12-19 | Periods count in Jalali or Gregorian months, chosen once when the installation is set up; reminders (FR-6) sent by a background check until the job runner of step 1.7; the receipt image (FR-4) waits for the upload pipeline of M2, and the receipt (FR-9) is an A4 PDF | Owner's decisions at the start of step T.5 | Project owner, 2026-12-19 |
| 2026-12-19 | Proposed with step T.5, for the owner's review: each period kind's price is per apartment per month (as AC-2b reads), so longer periods can cost less per month; the subscription requirement (FR-2) is off for a new installation until the administrator turns it on; the claim's start (FR-5) is the day it is registered, and the trial counts as the current period; one claim is open at a time; the export exception of FR-8 comes with the export in M6 | Choices made while building step T.5 | — |
| 2026-12-19 | The choices proposed with step T.5 accepted: price per apartment per month for each period kind, requirement off for a new installation, the claim's start on its registration day with the trial counted as the current period, one open claim at a time | Owner's review at the start of step T.6 | Project owner, 2026-12-19 |
| 2026-12-20 | FR-1c added: the operator's deposit account (IBAN and holder) in the billing settings, shown to managers | Owner's approval after the review of step T.6d | Project owner, 2026-12-20 |
| 2026-12-21 | Proposed with step 2.3, for the owner's review: the receipt of a claim (FR-4) may be an image or a PDF, since bank apps give both | Choice made while building step 2.3 | — |
