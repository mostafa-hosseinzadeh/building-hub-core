# Testing

Shapes (TEST-02): backend **pyramid**, frontend **trophy**. Requirements: every acceptance criterion maps to at least one test tagged `R-xxxx.AC-n` (REQ-09).

## Layers

| Project | Kind | Tools | Focus |
| --- | --- | --- | --- |
| `BuildingHub.Domain.Tests` | Unit (most tests) | xUnit | Allocation engine (including property tests over random inputs, written with plain xUnit theories and a seeded random generator), ledger posting rules, rule versions, calendar, money formatting |
| `BuildingHub.Application.Tests` | Unit with fakes | xUnit | Use case flows, authorization decisions, error codes (added with the first use case) |
| `BuildingHub.Infrastructure.Tests` | Unit, no Docker | xUnit | Statement rendering (golden images, PDF), bidi line layout, parsers |
| `BuildingHub.Integration.Tests` | API + real PostgreSQL or SQL Server | xUnit, `WebApplicationFactory`, Testcontainers | Endpoints per role, transactions, triggers, idempotency, concurrency, migrations up and down, the ledger's nightly consistency checks after each test (R-0007 NFR-1) |
| `BuildingHub.Architecture.Tests` | Rules | ArchUnitNET | Layer directions, endpoint metadata, route prefix, no `PersianCalendar`, no `DateTime.Now` |
| `BuildingHub.Web.Client.Tests` | Component and integration (most frontend tests) | bUnit | Forms, validation, RTL layout classes, Jalali date picker, number input with Persian digits, screens with a fake API |
| `BuildingHub.E2E.Tests` | End to end (few) | Playwright for .NET, Deque.AxeCore.Playwright | Main journeys in fa and en, axe checks per page, PNG and PDF statement smoke tests |

## Special tests

- **Golden images:** statement PNG and PDF rendered from fixed data compared with committed reference images (pixel tolerance). After an intended layout change, run with `BUILDINGHUB_UPDATE_GOLDEN=1`, review the new images and commit them.
- **Calendar:** see [reference/solar-hijri-calendar.md](../reference/solar-hijri-calendar.md).
- **Import template:** generated template equals the committed file.
- **Consistency:** after every integration test class that starts the app, `AppHost` checks that each fund of each building balances (R-0007 NFR-1); the other checks of the nightly consistency job join with it (step 2.2), and the seal check of every posted entry (step 3.3a). A test that changes the ledger around the application sets `AppHost.LedgerTampered`.
- **Parsers:** each SMS and bank template has tests on anonymised samples in `tests/Fixtures/` (see its README; never commit real bank data).
- **Calendar comparison:** .NET `PersianCalendar` versus the official table, year by year.
- **Performance:** a .NET load script (`tests/perf`) seeds 200 apartments and 5 years and measures the targets in R-0019 before each minor release.

## Database tests

Testcontainers starts PostgreSQL 17 in Docker for integration tests, or SQL Server 2022 when `BUILDINGHUB_TEST_DATABASE=SqlServer` (ADR 0017); each test class gets a fresh database from a migrated template (TEST-26, TEST-27). The S3 file store is tested against a SeaweedFS container, which checks request signatures; each test host keeps its files in its own temporary folder.

## Gates

| Gate | Runs |
| --- | --- |
| pre-push hook | format check, build, every test that needs no Docker |
| `./build/ci.sh` | everything above plus integration (on PostgreSQL, then again on SQL Server), bUnit, E2E, licence and vulnerability scans, DCO check, WebAssembly size budget, migrations against a disposable database |
| `./build/release.sh` | clean checkout of the tag, full ci.sh inside a container, then image build |

Test reports (`docs/test-reports/vX.Y.0.md`) are committed for minor releases only: summary per project, coverage, ASVS checklist result, performance numbers, accessibility manual pass.

## Manual checks per minor release

Keyboard-only pass and a screen reader pass (NVDA or TalkBack) in Persian on the main journeys; printing an A4 statement; sharing a PNG to a messenger app.
