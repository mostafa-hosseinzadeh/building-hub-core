# R-0004 — Roles and data access scopes

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0002, R-0003, R-0005, R-0014

## Problem

Different people may see and do different things, and their access depends on time: past managers see only their term, people who moved out see only the time they lived there. The administrator runs the platform and may read every building's data but not change it; each building's manager runs their building. Source: planning interview, 2026-12-11.

## Goal

Every read and every action is limited to what the user's roles and time scopes allow.

## Functional requirements

- **FR-1:** The system must support the platform role administrator, held without a building, and the building roles manager, incoming manager, past manager, auditor, owner and resident, held per building (ADR 0020); one user may hold several, in several buildings.
- **FR-2:** Exactly one manager must be active in each building at any time.
- **FR-3:** The administrator must manage buildings, administrators and platform settings, and may read every building's data but must not change it, apart from the building's route, status and lifecycle (R-0023 FR-4, FR-10; owner's decision, 2026-12-14). The building's active manager must manage the building's settings, apartments, chart of accounts and fiscal-year closing, and assign and end the building's auditors, besides the financial operations (owner's decision, 2026-12-14). Auditors are assigned to the building's records; the role reaches the account of the verified person who accepts the record's invitation (ADR 0021; owner's decision, 2026-12-15).
- **FR-4:** A past manager must have read-only access to financial data dated within their term, plus calculation inputs (headcounts, known owner or resident names), without contact details.
- **FR-5:** Owner and resident access must come only from tenures, limited to each tenure's dates, including after the person moved out while their account is active.
- **FR-6:** The auditor must have read-only access to everything and may add notes to handovers and import batches.
- **FR-7:** Every audit event must record which role the user acted as.
- **FR-8:** The dashboard must show a notice when one user holds the administrator role and a manager role in a building.
- **FR-9:** Every user but the administrator must hold an active membership of a building to use any of their roles there (ADR 0021; owner's decision, 2026-12-15).
- **FR-10:** An owner must see the debt status of every residency of their apartment that overlaps their ownership, ended ones included; a resident must see the debt status of the ownership of their apartment while their residency runs. The status is the amount owed, the part overdue and the oldest due date, without payments, claims or contact details; deactivated debts (R-0011 FR-10) are not counted.

## Acceptance criteria

- **AC-1 (FR-3, security):** Given a user with only the administrator role, when they read any endpoint under `/buildings/{route}/`, then the building's data is returned as the auditor would see it; when they post to any endpoint there, then the answer is 403 and nothing changes.
- **AC-2 (FR-4):** Given a past manager whose term ended 1404/06/31, when they open the ledger, then entries dated after 1404/06/31 are not returned and phone numbers are hidden.
- **AC-3 (FR-5):** Given a resident who lived in apartment 5 until 1403/12/29 and then in apartment 8, when they open their statements, then they see apartment 5 up to 1403/12/29 and apartment 8 from 1404/01/01.
- **AC-4 (FR-2):** Given an active manager, when anyone tries to assign the manager role to someone else directly, then it is refused with `access.use_handover`.
- **AC-5 (FR-10):** Given a resident who left apartment 5 owing 2,000,000 IRR, when its owner opens the apartment, then the amount owed and overdue is shown, and none of the resident's payments or contact details; the next resident does not see it.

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
| 2026-12-14 | FR-1 to FR-3, FR-8, AC-1, AC-4: administrator as a platform role; building configuration and auditors by the building's manager | Multi-tenancy (ADR 0020), M1T step T.1 | Project owner, 2026-12-14 |
| 2026-12-14 | FR-3, AC-1: the administrator reads every building, read-only; support access dropped | Owner's decision at the start of step T.2 | Project owner, 2026-12-14 |
| 2026-12-15 | FR-3: auditors assigned to records; FR-9: active membership needed for every role but the administrator | Owner's decisions at the start of step T.3a (ADR 0021) | Project owner, 2026-12-15 |
| 2026-12-22 | FR-10, AC-5: owner and resident of an apartment see each other's debt status | Owner's decisions on the steps of M3 | Project owner, 2026-12-22 |
