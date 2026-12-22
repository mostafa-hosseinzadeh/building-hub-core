# R-0002 — People, tenures, headcounts and vacancy

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0001, R-0004, R-0008, R-0011, ADR 0005

## Problem

Owners and residents differ, change over time, and some people own or live in more than one apartment. Debts must stay with the person who incurred them, not move to the next occupant. The system needs only the number of residents for calculations, not every resident's name. Source: planning interview, 2026-12-11.

## Goal

Every debt and credit belongs to exactly one tenure, and charge calculations know the headcount and vacancy of each apartment for any day.

## Functional requirements

- **FR-1:** The manager must be able to record people with a display name and optional phone and email; a person may link to at most one user account.
- **FR-2:** The manager must be able to record ownership tenures (apartment, from, optional to) with one or more co-owners and their share percentages, which must total 100%.
- **FR-3:** The manager must be able to record residency tenures (apartment, from, optional to) with an optional known contact person.
- **FR-4:** An owner-occupied apartment must have both an ownership tenure and a residency tenure.
- **FR-5:** The manager must be able to record headcounts per apartment for a date range.
- **FR-6:** The system must treat an apartment as vacant on any day without an active residency tenure, and the manager must be able to record explicit vacancy periods.
- **FR-7:** When a tenure ends with a non-zero balance, the system must show it in a "tenures to settle" list until the manager settles it (refund, transfer to another tenure, apply to debts, or write off against the shortfall reserve). The debt never passes to anyone by itself; the manager may move it to the owner, or to the new resident if they agree (R-0011 FR-8, FR-9).
- **FR-8:** Tenures of the same kind must not overlap for one apartment; headcount periods must not overlap for one apartment.

## Acceptance criteria

- **AC-1 (FR-2):** Given co-owner shares of 50% and 40%, when saved, then it is refused with `people.coowner_shares_not_100`.
- **AC-2 (FR-8):** Given a residency of apartment 5 from 1403/01/01 with no end, when another residency of apartment 5 from 1404/01/01 is added, then it is refused with `people.tenure_overlap` unless the first is ended on or before 1403/12/29.
- **AC-3 (FR-7):** Given resident A's tenure ends owing 2,000,000 IRR, when resident B's tenure starts, then B's statement shows 0 and A's debt appears in "tenures to settle".
- **AC-4 (FR-3):** Given a residency without a contact person, when the statement is produced, then it is titled "Resident of apartment 5".
- **AC-5 (FR-5, boundary):** Given headcount 0 for a period, when saved, then it is accepted, and the apartment's resident-based share for that period is zero.

## Non-functional requirements

- **NFR-1 (privacy):** Only names and contact details that are needed are stored; there is no list of all residents' names (DES-03).

## Constraints

- None.

## Assumptions

- Co-owners settle their internal split outside the system.

## Out of scope

- Personal documents (ID cards, contracts).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-22 | FR-7: an unpaid debt may be moved by the manager | Owner's decisions on the steps of M3 | Project owner, 2026-12-22 |
