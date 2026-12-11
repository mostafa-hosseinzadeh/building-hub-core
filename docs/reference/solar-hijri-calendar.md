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

## Corrected data

The owner provided a corrected table on 2026-12-11. It keeps the official leap markers and adds, for each year, the real 1 Farvardin, the equinox date and the equinox time in Tehran (UTC+3:30), computed astronomically (PyEphem). In every row the source PDF's date equals the equinox date.

Seven years have the equinox within 20 minutes of noon: 1210 (11:56), 1276 (11:46), 1309 (11:59), 1342 (11:49), 1371 (12:17), 1470 (12:11), 1474 (11:44). All agree with the official leap markers. The far-future ones (1470, 1474) are slightly less certain because the Earth's rotation cannot be predicted exactly.

## How the code uses it (ADR 0009)

Data file: [`src/BuildingHub.Domain/Calendar/SolarHijriYears.csv`](../../src/BuildingHub.Domain/Calendar/SolarHijriYears.csv), an embedded resource with 293 rows:

```text
Year,Leap,FirstDay,EquinoxDate,EquinoxTime
1206,,1827-03-22,1827-03-21,12:37
1210,quinquennial,1831-03-21,1831-03-21,11:56
1400,,2021-03-21,2021-03-20,13:07
```

- `FirstDay` (the Gregorian date of 1 Farvardin) is the source for conversion.
- `Leap` is empty, `quadrennial` (`*`) or `quinquennial` (`**`); Esfand has 30 days in leap years, 29 otherwise.
- `EquinoxDate` and `EquinoxTime` are kept for checking only.
- Months 1–6 have 31 days, 7–11 have 30, Esfand has 29 or 30.
- Supported range: 1206/01/01 (1827-03-22) to 1498/12/30 (2120-03-20). Other dates are refused with `calendar.out_of_range`.

## Tests

1. 293 rows, years 1206–1498, no gaps.
2. For every year except 1498: next `FirstDay` − `FirstDay` = 366 if leap, 365 otherwise.
3. For every year: `FirstDay` = `EquinoxDate` if `EquinoxTime` is before 12:00, otherwise the next day.
4. Anchors: 1399/01/01 = 2020-03-20; 1400/01/01 = 2021-03-21; 1403/12/30 = 2025-03-20; 1404/01/01 = 2025-03-21; 1405/01/01 = 2026-03-21.
5. Round trip: every day in the range converts to Gregorian and back unchanged.
6. `System.Globalization.PersianCalendar` is used only by the comparison test and tool (architecture test).
7. Comparison test: for every year, .NET's `PersianCalendar` gives the same 1 Farvardin and leap flag as the table; a failure after a runtime upgrade means the comparison file must be regenerated and the difference reviewed.

## .NET PersianCalendar

On 2026-12-11, .NET 10.0.11's `PersianCalendar` matched the table in all 293 years (1 Farvardin and leap years). The year-by-year result is kept in [`src/BuildingHub.Domain/Calendar/DotNetPersianCalendarComparison.csv`](../../src/BuildingHub.Domain/Calendar/DotNetPersianCalendarComparison.csv), produced by [`build/tools/CompareDotNetPersianCalendar.cs`](../../build/tools/CompareDotNetPersianCalendar.cs). The table stays the source of truth.

Checks 1–4 were run on the data file on 2026-12-11 with no errors. For comparison, the 2820-year arithmetic rule disagrees with the official markers in 1209/1210, 1242/1243, 1403/1404, 1436/1437 and 1469/1470, which is why the code does not use an arithmetic calendar.
