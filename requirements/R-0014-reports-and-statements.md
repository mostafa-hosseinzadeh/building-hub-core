# R-0014 — Reports and shareable statements

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0004, R-0007, R-0008, ADR 0008

## Problem

Owners and residents want to know what they owe now and where the building's money went; managers share this through messenger apps and on paper. Accountants need standard ledger reports per financial period. Source: planning interview, 2026-12-11.

## Goal

Clear statements anyone can read on a phone, and standard reports for any period.

## Functional requirements

- **FR-1:** The system must produce a statement per tenure showing obligations due now (due date on or before today and not fully paid), upcoming obligations, credit, and recent payments.
- **FR-2:** Statements must be downloadable as a 1080-pixel-wide PNG for messenger apps, an A4 PDF for printing, plain text, and CSV, each with a QR code or short link to the live version.
- **FR-3:** The system must provide: building summary (income and expense by category, fund balances, bills paid not yet recovered, shortfall reserve collected and used), general ledger, trial balance per fund, income statement and balance sheet per fund, account ledger, tenure ledger, unpaid obligations list, bank reconciliation (R-0029 FR-10), handover report and active rules. With more than one block, reports can be filtered by block, and a block summary shows what each block was charged, paid, spent and has left (R-0028).
- **FR-4:** Every report must accept a period: month, season, fiscal year, gap-filler period or custom dates, shown in Jalali or Gregorian.
- **FR-5:** All owners and residents must see building-level reports; owners and residents must see only their own tenures; manager and auditor see all. Two exceptions: other blocks' reports are shown to owners and residents as summaries unless the manager opens them (R-0028 FR-10), and the owner and resident of an apartment see each other's debt status (R-0004 FR-10).
- **FR-6:** The unpaid list must be hidden from owners and residents unless an active rule allows it, and then show apartment numbers only.
- **FR-7:** The manager must be able to produce statements for all tenures at once (one PNG per tenure and one combined PDF).

## Acceptance criteria

- **AC-1 (FR-1):** Given obligations due 1404/02/10 (unpaid) and 1404/03/10, when the statement is produced on 1404/02/20, then the first is under "due now" and the second under "upcoming".
- **AC-2 (FR-2):** Given a statement with Persian names and IRT display, when exported as PNG, then the image is 1080 px wide, Persian text is correctly joined and ordered, and amounts use thousands separators (golden-image test).
- **AC-3 (FR-6):** Given no rule allows the unpaid list, when a resident requests it, then the response is 403.
- **AC-4 (FR-2):** Given a forwarded statement image, when its QR code is opened by a logged-in user with access, then the live statement is shown; without access, a login page.

## Non-functional requirements

- **NFR-1 (performance):** A single PNG or PDF statement renders in under 2 seconds; a batch of 100 in under 2 minutes as a background job.

## Constraints

- Rendering uses SkiaSharp and HarfBuzzSharp (ADR 0008).

## Assumptions

- None.

## Out of scope

- Custom report designer.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-22 | FR-3, FR-5: blocks, and the debt status between owner and resident | Owner's decisions on the steps of M3 | Project owner, 2026-12-22 |
| 2026-12-23 | FR-3: the bank reconciliation follows R-0029 | R-0029 | Project owner, 2026-12-23 |
