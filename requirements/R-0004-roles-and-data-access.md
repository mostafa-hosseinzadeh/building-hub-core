# R-0004 — Roles and data access scopes

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0002, R-0003, R-0005, R-0014

## Problem

Different people may see and do different things, and their access depends on time: past managers see only their term, people who moved out see only the time they lived there. The administrator configures the system but must not handle money. Source: planning interview, 2026-12-11.

## Goal

Every read and every action is limited to what the user's roles and time scopes allow.

## Functional requirements

- **FR-1:** The system must support the roles administrator, manager, incoming manager, past manager, auditor, owner and resident; one user may hold several.
- **FR-2:** Exactly one manager must be active at any time.
- **FR-3:** The administrator must manage users, role assignments, settings, the chart of accounts and fiscal-year closing, and must not perform financial operations (charges, payments, expenses, debts, claims) unless also assigned the manager role.
- **FR-4:** A past manager must have read-only access to financial data dated within their term, plus calculation inputs (headcounts, known owner or resident names), without contact details.
- **FR-5:** Owner and resident access must come only from tenures, limited to each tenure's dates, including after the person moved out while their account is active.
- **FR-6:** The auditor must have read-only access to everything and may add notes to handovers and import batches.
- **FR-7:** Every audit event must record which role the user acted as.
- **FR-8:** The dashboard must show a notice when one user holds both administrator and manager roles.

## Acceptance criteria

- **AC-1 (FR-3):** Given a user with only the administrator role, when they call `POST .../charges/batches/{id}/issue`, then the response is 403 with `access.forbidden_role`.
- **AC-2 (FR-4):** Given a past manager whose term ended 1404/06/31, when they open the ledger, then entries dated after 1404/06/31 are not returned and phone numbers are hidden.
- **AC-3 (FR-5):** Given a resident who lived in apartment 5 until 1403/12/29 and then in apartment 8, when they open their statements, then they see apartment 5 up to 1403/12/29 and apartment 8 from 1404/01/01.
- **AC-4 (FR-2):** Given an active manager, when the administrator tries to assign the manager role to someone else directly, then it is refused with `access.use_handover`.

## Non-functional requirements

- **NFR-1 (security):** Authorization is enforced on the server for every endpoint (API-08) and tested per role (R-0019).

## Constraints

- None.

## Assumptions

- None.

## Out of scope

- Custom roles defined by users.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
