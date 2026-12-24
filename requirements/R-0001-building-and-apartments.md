# R-0001 — Building and apartments

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0002, R-0008, R-0018, ADR 0001

## Problem

A building manager needs one place that describes the building and its apartments, because every charge calculation depends on apartment attributes such as area. Source: planning interview, 2026-12-11.

## Goal

The installation holds exactly one building with its apartments and the attributes that charge rules use.

## Functional requirements

- **FR-1:** The system must hold exactly one building record with name, address, time zone (default `Asia/Tehran`), fiscal-year start (default 1 Farvardin), go-live date, default display currency unit (IRR or IRT) and default digit style.
- **FR-2:** The administrator must be able to create, edit and deactivate apartments with number, floor, area in square metres, parking spaces, storage units, a custom ratio for costs split by it (R-0008 FR-3; more than 0, 1 to start with) and a free-text note. Each apartment belongs to one block, and its number is unique in it (R-0028).
- **FR-3:** The system must keep a history of changes to apartment attributes with the date each value took effect, so that a charge for a past period uses the value valid in that period.
- **FR-4:** The setup wizard must create the building, the first administrator, the fixed chart of accounts and the default funds in one step.

## Acceptance criteria

- **AC-1 (FR-1):** Given an installed system, when anyone tries to create a second building, then the request is refused with `building.already_exists`.
- **AC-2 (FR-2):** Given apartment "5" exists, when another apartment numbered "5" is created in the same block, then it is refused with `building.apartment_number_taken`.
- **AC-3 (FR-2, boundary):** Given an apartment form, when the area is 0 or negative, then it is refused with a field error on `area`.
- **AC-4 (FR-3):** Given apartment 5 had 80 m² until 1404/06/31 and 95 m² from 1404/07/01, when a charge by area is calculated for Mehr 1404, then 95 m² is used; for Shahrivar 1404, 80 m².
- **AC-5 (FR-4):** Given a fresh database, when the setup wizard completes, then the trial balance has every fixed account with zero balance and four funds exist.

## Non-functional requirements

- **NFR-1 (usability):** Setup completes in under 10 minutes for a 20-apartment building (manual check).
- Other qualities: as R-0019.

## Constraints

- Single-tenant: no tenant identifier anywhere (ADR 0001).

## Assumptions

- Floors are a number on the apartment, not a separate entity.

## Out of scope

- Multiple buildings per installation; separate books, managers or bank accounts per block (blocks themselves: R-0028).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-22 | FR-2, AC-2, out of scope: blocks | R-0028 | Project owner, 2026-12-22 |
| 2026-12-24 | FR-2: custom ratio, dated like the area | R-0008 FR-3, step 3.4; shown in the accepted prototypes of M3 | Project owner, 2026-12-22 (merge of PR #39) |
