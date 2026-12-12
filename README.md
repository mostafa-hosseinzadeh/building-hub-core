# BuildingHub Core

BuildingHub Core is open-source software for running a residential building or community: managers collect contributions from owners and residents, record common expenses and reserve funds, and publish clear financial reports. Every amount is kept in a double-entry ledger, so the books always balance and every change can be traced.

> **Status: planning.** There is no application code yet. The accepted plan is in [docs/plan/implementation-plan.md](docs/plan/implementation-plan.md).

## What it does

- **Building and people:** apartments, owners and residents with full history; residents are counted per period rather than listed by name.
- **Charges:** monthly or custom periods, split equally, by area, by resident count, by custom ratio or as fixed amounts, with vacancy and exemption rules backed by recorded building decisions.
- **Payments:** owners and residents claim payments with a receipt; the manager approves, corrects or rejects them; overpayments become credit.
- **Accounting:** a standard chart of accounts, a double-entry general ledger with funds (owner, resident operating, reserve, shortfall coverage), financial years on the Solar Hijri calendar, and reports for any period.
- **Bank data:** import one building bank account's statements; paste bank SMS messages to create expenses and payments.
- **Statements:** each apartment's debts as a messenger-friendly image, an A4 PDF, text or CSV.
- **Handover:** a signed-off snapshot of every balance when management changes.
- **Persian first:** right-to-left Persian and English interface, Jalali and Gregorian dates, rial or toman display.

One installation serves one building or one independently managed community.

## Technology

ASP.NET Core 10 and EF Core 10 on PostgreSQL; a Blazor WebAssembly client with Fluent UI; Docker Compose for development and production. See [docs/architecture](docs/architecture/README.md).

## Getting started

The project is in milestone 0: the foundation runs, features start in milestone 1.

Requirements: .NET SDK 10.0.405 or later in the 10.0 band, and Docker for integration tests.

```sh
git config core.hooksPath build/hooks        # pre-push runs ./build/ci.sh --fast
dotnet build BuildingHub.slnx
dotnet test BuildingHub.slnx                 # integration tests start PostgreSQL in Docker
./build/ci.sh                                # every check, as the release gate runs it
docker compose --env-file deploy/dev.env -f deploy/compose.yaml -f deploy/compose.dev.yaml up --build   # http://127.0.0.1:8085
```

Production deployment and releases: [docs/deployment](docs/deployment/README.md).

## Documentation

| Topic | Where |
| --- | --- |
| Implementation plan | [docs/plan](docs/plan/implementation-plan.md) |
| Requirements | [requirements](requirements/README.md) |
| Architecture, domain, database, API, security, testing, deployment | [docs](docs/README.md) |
| Decision records | [docs/decisions](docs/decisions/README.md) |
| User guide (Persian and English) | `user-docs/` (served in the app) |

## Contributing

Read [CONTRIBUTING.md](CONTRIBUTING.md) and [AGENTS.md](AGENTS.md). Contributions are accepted under the Developer Certificate of Origin: sign off every commit with `git commit -s`.

## License

BuildingHub Core is licensed under the [GNU Affero General Public License v3.0 only](LICENSE) (AGPL-3.0-only). If you run a modified version as a network service, you must offer its source code to its users. See [NOTICE](NOTICE) for third-party notices.

"BuildingHub" is a trademark of the project maintainer; the license does not grant rights to it. See [TRADEMARKS.md](TRADEMARKS.md).
