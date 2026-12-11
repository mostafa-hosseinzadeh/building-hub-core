# 0009 — Use the official Solar Hijri table, not PersianCalendar

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0007, R-0018

## Context

Fiscal years end on the last day of Esfand, which is the 29th or 30th depending on the official leap-year rule. Algorithmic calendars can disagree with the official calendar in some years.

## Options considered

1. **Embed the University of Tehran Calendar Center table for 1206–1498 and derive everything from its leap-year markers** — Good: matches the official calendar for past and future years. Bad: dates outside 1206–1498 are unsupported.
2. **System.Globalization.PersianCalendar** — Good: built in; on .NET 10.0.11 it matched the table in all 293 years (checked 2026-12-11). Bad: its algorithm can change with the runtime, and the owner wants the official table as the source.
3. **Arithmetic 33-year cycle** — Bad: known to diverge from the astronomical calendar.

## Decision

Option 1: a `SolarHijriCalendar` helper in the Domain project, backed by the embedded data file `src/BuildingHub.Domain/Calendar/SolarHijriYears.csv` with 293 rows (year, leap marker, 1 Farvardin, equinox date and time).

An independent check of the official table (2026-12-11) found that its date column is the date of the March equinox in Tehran time, not 1 Farvardin. When the equinox is after noon, 1 Farvardin is the next day (144 of 293 rows; for example 1400: equinox 2021-03-20 13:07, 1 Farvardin 2021-03-21). The leap markers were correct in all rows. The owner supplied a corrected table with the real 1 Farvardin, the equinox date and time for every year.

Conversion uses the stored 1 Farvardin. Tests check that year lengths match the leap markers and that each 1 Farvardin follows the noon rule. Dates outside the range are refused.

## Consequences

Tests check the 293 rows, the anchor years 1399–1405, the leap markers, the noon rule, and that .NET's `PersianCalendar` still agrees (comparison kept in `src/BuildingHub.Domain/Calendar/`). The 2820-year arithmetic rule disagrees with the official markers in five pairs of years, including 1403/1404, which confirms the choice. The table must be updated before 1498 (year 2119).
