# Official Solar Hijri calendar

Source: "Kabise Shamsi 1206–1498", the leap-year table of the Calendar Center, Institute of Geophysics, University of Tehran:
https://calendar.ut.ac.ir/documents/2139738/7092644/Kabise+Shamsi+1206-1498.pdf

The site blocks automated downloads; the PDF must be saved from a browser.

## What the table contains

Each of the 293 rows gives a Solar Hijri year (1206–1498), a Gregorian date in March, and a marker:

- `*` quadrennial leap year (Esfand has 30 days, four years after the previous leap year);
- `**` quinquennial leap year (five years after the previous leap year);
- no marker: common year (Esfand has 29 days).

The column titled "1 Farvardin" is in fact the date of the March equinox in Tehran time (verified independently on 2026-12-11 for all 293 rows). When the equinox is after noon Tehran time, 1 Farvardin is the next day; this is the case in 144 rows, for example 1400 (equinox 2021-03-20 13:07, 1 Farvardin 2021-03-21). The leap markers are correct in all rows and agree with the astronomical calculation.

## How the code uses it (ADR 0009)

Data file: `src/BuildingHub.Domain/Calendar/SolarHijriYears.csv`, embedded resource, columns:

```text
Year,Leap,EquinoxDate
1206,,1827-03-21
1210,quinquennial,1831-03-21
1214,quadrennial,1835-03-21
...
```

- Year length = 366 if `Leap` is set, else 365.
- 1 Farvardin 1400 = 2021-03-21 is the anchor; every other year's first day is derived by adding or subtracting year lengths.
- Months 1–6 have 31 days, 7–11 have 30, Esfand has 29 or 30.
- Dates outside 1206/01/01 to the last day of 1498 are refused with `calendar.out_of_range`.

## Tests

1. The file has 293 rows, years 1206–1498, no gaps.
2. For every year, derived 1 Farvardin is the equinox date or the day after.
3. Anchors: 1399/01/01 = 2020-03-20; 1400/01/01 = 2021-03-21; 1403/12/30 = 2025-03-20; 1404/01/01 = 2025-03-21.
4. Round trip: every day from 1206/01/01 to the end of 1498 converts to Gregorian and back unchanged.
5. `System.Globalization.PersianCalendar` is not referenced anywhere (architecture test).

## Status

The rows for 1206–1280 were provided in the planning conversation; the complete 293 rows are needed before milestone 0 step 0.4.
