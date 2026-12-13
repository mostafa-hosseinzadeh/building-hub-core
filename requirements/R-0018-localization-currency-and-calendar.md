# R-0018 — Localization, currency display and calendar

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0007, R-0014, ADR 0009, ADR 0019

## Problem

Users are mostly Persian speakers who think in tomans and Jalali dates, while banks use rials. Wrong leap-year handling would break financial year boundaries. Source: planning interview, 2026-12-11.

## Goal

Persian-first, right-to-left interface with English available, correct official Jalali dates, and amounts shown the way each user prefers.

## Functional requirements

- **FR-1:** The interface must be available in Persian (default, right-to-left) and English (left-to-right), chosen per user.
- **FR-2:** Amounts must be stored in rials; each user must choose to see rials or tomans; amounts are shown with thousands separators.
- **FR-3:** Digits must be stored and written as Western digits. The administrator chooses the building default, Western or Persian shapes, and each user may override it; Persian shapes are drawn by a font feature, not by changing the characters (ADR 0019). Input must accept Western, Persian and Arabic digits.
- **FR-4:** Dates must be shown in Jalali by default, with Gregorian as a per-user option; business dates are stored as Gregorian dates.
- **FR-5:** Jalali conversion must use the embedded table for years 1206–1498: the official leap markers of the University of Tehran Calendar Center and the corrected 1 Farvardin for each year (the official PDF's date column is the equinox date). Dates outside 1206/01/01–1498/12/30 must be refused.
- **FR-6:** Statements and reports must follow the user's (or, for shared images, the building's default) language, currency unit and calendar.
- **FR-7:** User documentation must be available in Persian and English inside the app.

## Acceptance criteria

- **AC-1 (FR-5):** Given the official table, when converting 1403/12/30, then the result is 2025-03-20; and 1404/01/01 is 2025-03-21.
- **AC-2 (FR-5):** Given every year in the table, when the year length is computed, then it is 366 exactly for the years the table marks as leap, and 365 otherwise.
- **AC-5 (FR-5):** Given every year in the table, when 1 Farvardin is checked, then it equals the equinox date if the equinox is before 12:00 Tehran time, otherwise the day after.
- **AC-6 (FR-5):** Given year 1400, when 1 Farvardin is converted, then it is 2021-03-21 (the table's date column says 2021-03-20, the equinox).
- **AC-3 (FR-2):** Given 12,500,000 IRR and IRT display, when shown, then it reads "1,250,000" with the unit "toman".
- **AC-4 (FR-3):** Given the input "۱۲۵۰۰۰۰", when parsed, then it is 1,250,000.
- **AC-7 (FR-3):** Given the building digit style is Western and a user's preference is Persian, when an amount is shown to that user, then the page text holds Western digits and the page uses the font feature that draws them with Persian shapes; a user without a preference sees Western shapes.

## Non-functional requirements

- **NFR-1 (accessibility):** Language and direction are set on the `html` element (`lang`, `dir`) for screen readers (FE-21).

## Constraints

- No external fonts; Vazirmatn (SIL OFL 1.1) is served by the app.

## Assumptions

- Toman display divides by 10 and never stores tomans.

## Out of scope

- Other currencies and conversion between them.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | FR-5: use leap markers and derive 1 Farvardin; the date column is the equinox | Independent validation of the official table | Project owner |
| 2026-12-11 | FR-5: corrected table with 1 Farvardin per year embedded; open question closed | Owner supplied the corrected table | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
