# 0009 — Use the official Solar Hijri table, not PersianCalendar

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0007, R-0018

## Context

Fiscal years end on the last day of Esfand, which is the 29th or 30th depending on the official leap-year rule. Algorithmic calendars can disagree with the official calendar in some years.

## Options considered

1. **Embed the University of Tehran Calendar Center table for 1206–1498 and derive everything from its leap-year markers** — Good: matches the official calendar for past and future years. Bad: dates outside 1206–1498 are unsupported.
2. **System.Globalization.PersianCalendar** — Bad: may not match the official calendar in all years.
3. **Arithmetic 33-year cycle** — Bad: known to diverge from the astronomical calendar.

## Decision

Option 1: a `SolarHijriCalendar` helper in the Domain project, backed by an embedded data file of 293 rows (year, leap marker, equinox date).

An independent check of the table (2026-12-11) found that its date column is the date of the March equinox in Tehran time, not 1 Farvardin. When the equinox is after noon, 1 Farvardin is the next day. This happens in 144 of 293 rows, for example 1400: the equinox was 20 March 2021 and 1 Farvardin was 21 March 2021. The leap markers (* and **) were correct in all rows.

Therefore:
- Year lengths come only from the leap markers: 366 days for marked years, 365 otherwise.
- 1 Farvardin is derived from the anchor 1 Farvardin 1400 = 2021-03-21 by adding year lengths forward and backward.
- The equinox date is kept only as a consistency check: each derived 1 Farvardin must be the equinox date or the day after.

Dates outside the range are refused.

## Consequences

The data file must be completed from the official PDF (open question in R-0018). Tests check the 293 rows, the anchor years 1399–1405, and the equinox consistency rule. The table must be updated before 1498 (year 2119).
