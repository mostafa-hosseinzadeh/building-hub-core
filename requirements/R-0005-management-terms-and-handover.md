# R-0005 — Management terms and handover

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0004, R-0007, R-0010, R-0012

## Problem

When building management changes, the incoming manager needs a trustworthy record of every balance they take over, and the outgoing manager needs proof of what they handed over. Today this is done on paper and disputes are common. Source: planning interview, 2026-12-11.

## Goal

Every change of manager produces an immutable, accepted snapshot of all balances, reconciled with the bank.

## Functional requirements

- **FR-1:** The outgoing manager must be able to start a handover with a cut-off date and an incoming user.
- **FR-2:** The handover must not be submitted while payment claims are pending.
- **FR-3:** On submission the system must take a snapshot of: balance per fund (owner, resident operating, reserve, shortfall reserve), balance per account, balance per tenure (debt and credit separately), open obligations, payable to the outgoing manager, and the ledger bank balance.
- **FR-4:** The outgoing manager must enter the bank statement balance at the cut-off date; the snapshot must show the building's money in it (less the reserve and the personal balance, R-0029), its difference from the ledger, and a personal shortage if there is one.
- **FR-5:** Only the incoming manager must accept or reject the handover, with comments; an auditor, if one exists, may add a note.
- **FR-6:** Acceptance must end the outgoing term, start the incoming term and freeze the snapshot (stored with a SHA-256 hash) in one transaction.
- **FR-7:** The administrator must be able to start a forced handover when the outgoing manager is unreachable: the snapshot is generated automatically, pending claims move to the new manager, any payable to the outgoing manager is carried over as an open liability, a reason is required, and the handover is permanently labelled "forced".
- **FR-8:** The handover report must be exportable as an A4 PDF.
- **FR-9:** The auditor must be able to see handovers from before the building joined the system, entered with its history and marked so (R-0015 FR-15). They have no acceptance and no snapshot of their own.

## Acceptance criteria

- **AC-1 (FR-2):** Given one pending claim, when the outgoing manager submits the handover, then it is refused with `handover.pending_claims` listing the claim.
- **AC-2 (FR-4):** Given a ledger bank balance of 120,000,000 IRR and an entered statement balance of 118,500,000 IRR, when the snapshot is shown, then the difference of 1,500,000 IRR is highlighted.
- **AC-3 (FR-6):** Given an accepted handover, when anyone tries to change it, then it is refused with `handover.immutable`; the stored hash matches the snapshot.
- **AC-4 (FR-7):** Given a forced handover, when the incoming manager accepts it, then the term changes and the handover list shows the "forced" label with the reason.

## Non-functional requirements

- **NFR-1 (integrity):** Snapshot balances equal the ledger balances at the cut-off date, verified by an integration test.

## Constraints

- One active manager at a time (R-0004 FR-2).

## Assumptions

- None.

## Out of scope

- Electronic signatures; a meeting decision can be attached instead (R-0006).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-23 | FR-4: the building's money, not the raw bank balance, is compared; a personal shortage is shown | R-0029, ADR 0024 | Project owner, 2026-12-23 |
| 2026-12-24 | FR-9: handovers entered with the history | Owner's request; R-0015 | Project owner, 2026-12-24 |
