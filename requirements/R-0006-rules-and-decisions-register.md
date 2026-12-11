# R-0006 — Building rules and decisions register

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0008, R-0017

## Problem

How costs are split, how vacant apartments pay and how shared areas may be used are decided in building meetings or by the manager. These decisions change over time, are often disputed, and residents rarely know the current rules. Source: planning interview, 2026-12-11.

## Goal

Every rule in force is visible to users, and every financial calculation can point to the decision that authorised it.

## Functional requirements

- **FR-1:** The manager must be able to record decisions with date, source (building meeting or manager), title, notes and attached files (minutes, signature sheets).
- **FR-2:** The manager must be able to create rules and rule versions with an effective date range, a category (financial or non-financial), Persian and English text, and for financial rules structured settings (split method, vacancy treatment, day-based or period-end proration, rounding unit, buffer percentage).
- **FR-3:** Each rule version must reference the decision that enacted it.
- **FR-4:** Versions of one rule must not overlap in time.
- **FR-5:** A rule version used by an issued charge must not be edited; a new decision and version must replace it.
- **FR-6:** All users must see an "active rules" page listing rules in force today, with history of superseded versions.
- **FR-7:** Each charge line must record the rule version it followed, and the statement must name it.

## Acceptance criteria

- **AC-1 (FR-5):** Given rule version V1 used by an issued batch, when the manager edits V1, then it is refused with `rules.version_in_use`.
- **AC-2 (FR-6):** Given a quiet-hours rule effective from 1404/01/01, when a resident opens active rules on 1404/02/01, then the rule is listed in their language.
- **AC-3 (FR-4):** Given V1 from 1403/01/01 with no end, when V2 from 1404/01/01 is created, then V1's end is set to 1403/12/29 (or 30 in a leap year) automatically.

## Non-functional requirements

- No change from R-0019.

## Constraints

- None.

## Assumptions

- None.

## Out of scope

- Voting and meeting scheduling.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
