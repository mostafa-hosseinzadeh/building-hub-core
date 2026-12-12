# Spike M0 step 0.5: Fluent UI Blazor in right-to-left Persian

- **Date:** 2026-12-11
- **Question:** Can the client use Fluent UI Blazor right-to-left in Persian, with a Solar Hijri date picker and Persian-digit number input, within the 5 MB download budget and without external resources? (ADR 0002)
- **Result:** Yes, with the conditions below. ADR 0002 stands.

## What was built

- `Microsoft.FluentUI.AspNetCore.Components` **5.1.0** (MIT). Version 4 now lives on an `archive-v4` branch upstream, so the project starts on 5.x.
- `JalaliDatePicker`: text entry (Persian, Arabic-Indic or Western digits; `/` or `-`) plus a month grid starting on Saturday. It binds a Gregorian `DateOnly` and converts only through the official table.
- `MoneyInput`: whole rials; accepts any digits and common separators; shows `۱٬۲۵۰٬۰۰۰` in Persian and `1,250,000` in English.
- Vazirmatn variable font (OFL-1.1, 109 KiB) served from `wwwroot/fonts/vazirmatn/` and set as Fluent's `--fontFamilyBase`.
- `fa` and `en` resource files for all texts (FE-19); the page is `dir="rtl" lang="fa"`.

## Measurements

| Item | Result |
| --- | --- |
| Client download, everything in `wwwroot`, Brotli where available | 2,678 KiB (budget 5,120 KiB), checked by `ci.sh` |
| Largest files | `dotnet.native.wasm` 954 KiB, `System.Private.CoreLib` 511 KiB, Fluent UI 100 KiB |
| bUnit tests | 26 passing (digits, separators, invalid input, month lengths from the table, Saturday-first grid, selection) |

## Findings and decisions

1. **Fluent UI 5 loads two optional libraries from a CDN.** Its JavaScript fetches SortableJS (sortable lists, drag and drop) and IMask (`MaskPattern` on text inputs) from `unpkg.com` the first time those features are used, unless the library is already on `window`. The content security policy (`script-src 'self'`) blocks the request, so nothing leaves the site, but the feature would fail. **Rule: do not use sortable lists, drag and drop, or `MaskPattern`.** If one becomes necessary, ship the library locally (both are MIT; a new dependency needs approval).
2. **Invariant globalization in the client.** All number and date display is our own code, so the client sets `InvariantGlobalization=true` with `PredefinedCulturesOnly=false`. This removes ICU data (about 200 KiB smaller) and gives the same output in every browser. Culture names still select resource files.
3. **The calendar is shared by compiling the same source files.** The client may reference only Contracts (architecture rules), so `BuildingHub.Web.Client.csproj` compiles `src/BuildingHub.Domain/Calendar/*.cs` and embeds the same CSV. One implementation, no new project, no layer violation. The layer architecture test now checks compiled assembly references only (ArchUnit cannot tell apart the two copies of the same type names).
4. **Not checked here:** the visual result in a real browser. Headless Chromium on the build server lacks system libraries (`libnss3`). The owner should open the spike page once (see below); Playwright E2E with axe checks arrive with the first screens (M1).

## How to look at it

```sh
docker compose --env-file deploy/dev.env -f deploy/compose.yaml -f deploy/compose.dev.yaml up --build
# open http://127.0.0.1:8085/
```

## Owner check, 2026-12-12

The owner ran the page and found the date picker did nothing and the page too simple. Fixed:

- With no value, the picker's first render did not set the month to show, and the grid crashed. Regression tests added.
- Persian digits never appeared in the browser: with invariant globalization `TwoLetterISOLanguageName` is not "fa". All language checks now go through `UiLanguage`, which uses the culture name. The bUnit tests now run with invariant globalization, as the browser does, so this kind of bug fails a test.
- The scoped stylesheet link pointed to the client's bundle name; in the hosted app the bundle is `BuildingHub.Api.styles.css`.
- The calendar button used an emoji, which depends on system fonts; it is now an inline SVG inside the input.
- The page is now a realistic screen: a payment form (unit, date, amount, description, validation) and a payment list with a total, with a fa/en switch (`?lang=en`, reloads the page) to check both directions.
- The dev command needs `--env-file deploy/dev.env`: `compose.yaml` requires production variables even when the dev overlay replaces them. The PostgreSQL health check now names the database.

Checked in headless Chromium against the dev compose stack: choosing a unit, picking a day from the grid, typing an amount, adding the payment, and switching language all work, with no console errors.
