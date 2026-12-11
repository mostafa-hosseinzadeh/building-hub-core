# Calendar data

| File | Contents |
| --- | --- |
| `SolarHijriYears.csv` | The official Solar Hijri table for 1206–1498: leap markers and corrected 1 Farvardin per year. Source of truth for date conversion (ADR 0009). Do not edit without the owner's approval and a source. |
| `DotNetPersianCalendarComparison.csv` | Result of comparing `System.Globalization.PersianCalendar` with the table, year by year. |

## .NET PersianCalendar comparison

Produced by `build/tools/CompareDotNetPersianCalendar.cs` on 2026-12-11 with .NET 10.0.16 (SDK 10.0.405, Linux x64); unchanged from 10.0.11:

- Years compared: 293 (1206–1498)
- 1 Farvardin mismatches: 0
- Leap-year mismatches: 0

.NET's `PersianCalendar` agrees with the official table over the whole range. The table remains the source of truth, as decided; a unit test re-runs this comparison so a future runtime that changes `PersianCalendar` is noticed. Re-run the tool and commit the new result whenever the .NET runtime version changes:

```sh
dotnet run build/tools/CompareDotNetPersianCalendar.cs -- \
  src/BuildingHub.Domain/Calendar/SolarHijriYears.csv \
  src/BuildingHub.Domain/Calendar/DotNetPersianCalendarComparison.csv
```

For comparison, the 2820-year arithmetic rule disagrees with the official table in 1209/1210, 1242/1243, 1403/1404, 1436/1437 and 1469/1470.
