# R-0010 — Payment claims and verification

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0011, R-0013, R-0017, ADR 0010

## Problem

Residents and owners pay by bank transfer or cash and tell the manager through messenger apps; the manager has to check each payment against bank SMS messages and remember what it was for. Mistakes and lost messages cause disputes. Source: planning interview, 2026-12-11.

## Goal

Every payment claim is reviewed once, with a recorded outcome, and an approved claim is in the ledger in the same step.

## Functional requirements

- **FR-1:** A user linked to a tenure must be able to submit a payment claim with amount, payment date, method (bank transfer, card, cash), optional reference, and either a receipt image or pasted receipt text, optionally pointing at specific obligations.
- **FR-2:** The manager must be able to record a claim on behalf of a person without an account.
- **FR-3:** The manager must be able to approve a claim, approve it with a corrected amount (reason required), or reject it (reason required).
- **FR-4:** On approval the manager must be able to split the payment across several obligations, each fully or partly; by default the oldest obligations are settled first; any remainder becomes credit on the tenure.
- **FR-5:** Approval, payment creation, allocation and ledger posting must happen in one transaction.
- **FR-6:** Every review action must be kept in the claim's history; claims are never deleted.
- **FR-7:** The submitter must be able to withdraw a claim while it is pending.
- **FR-8:** An approved payment must only be cancelled by a reversing entry with a reason, which reopens the settled obligations.
- **FR-9:** Pasted receipt text must be parsed with the bank templates (R-0013) to prefill amount, date and reference, which the user confirms.

## Acceptance criteria

- **AC-1 (FR-3):** Given a claim of 5,000,000 IRR, when the manager approves 4,800,000 with reason "bank shows 4.8M", then the payment is 4,800,000 and the history shows both amounts.
- **AC-2 (FR-4):** Given obligations of 3,000,000 (Farvardin) and 3,000,000 (Ordibehesht) and a payment of 4,000,000 with no allocation chosen, when approved, then Farvardin is settled and Ordibehesht has 1,000,000 paid.
- **AC-3 (FR-4):** Given obligations totalling 3,000,000 and a payment of 3,500,000, when approved, then the tenure has 500,000 credit.
- **AC-4 (FR-5, error):** Given two managers' sessions approving the same claim at the same time, when both submit, then exactly one succeeds and the other gets `payments.claim_already_reviewed`.
- **AC-5 (idempotency):** Given an approval request retried with the same `Idempotency-Key`, when it arrives again, then the stored response is replayed and no second payment exists.

## Non-functional requirements

- **NFR-1 (usability):** Submitting a claim from a phone takes at most 3 screens.

## Constraints

- Payment gateways are out of scope (commercial product).

## Assumptions

- A claim without receipt image or text is allowed; a warning is shown if the admin enabled it (R-0017).

## Out of scope

- OCR of receipt images.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
