# Decision records

One record per significant decision (ARCH-01). Accepted records are never edited; a later record supersedes them.

| # | Decision | Status |
| --- | --- | --- |
| [0001](0001-single-tenant-layered-monolith.md) | Single-tenant layered monolith, grouped by feature | accepted; single-tenant part superseded by 0020 |
| [0002](0002-blazor-webassembly-fluent-ui.md) | Blazor WebAssembly client with Fluent UI, calling a JSON API | accepted |
| [0003](0003-postgresql-pascalcase-one-user.md) | PostgreSQL first, PascalCase names, one database user | accepted; engines amended by 0017 |
| [0004](0004-double-entry-ledger-funds-whole-rials.md) | Double-entry ledger with funds, whole rials, immutable entries | accepted |
| [0005](0005-debts-attach-to-tenures.md) | Debts and credit attach to tenures | accepted |
| [0006](0006-trunk-based-local-release-gate.md) | Trunk-based on main with a local release gate, no hosted CI | accepted |
| [0007](0007-docker-compose-host-nginx.md) | Docker Compose on the host, existing nginx, database and files outside containers | accepted; second target added by 0017 |
| [0008](0008-skiasharp-statement-rendering.md) | Render statements with SkiaSharp and HarfBuzzSharp | accepted |
| [0009](0009-official-solar-hijri-table.md) | Use the official Solar Hijri table, not PersianCalendar | accepted |
| [0010](0010-api-conventions.md) | API conventions: GET and POST, RFC 9457 errors, idempotency keys | accepted |
| [0011](0011-backups-by-host-export-only.md) | Backups by the host; the app only exports | accepted; in-app backup exclusion superseded by 0022 |
| [0012](0012-agpl-dco-trademark.md) | AGPL-3.0-only, DCO and a trademark policy | accepted |
| [0013](0013-identity-cookie-totp.md) | ASP.NET Core Identity with same-site cookies and TOTP for privileged roles | accepted |
| [0014](0014-historical-import-by-manager.md) | Historical import by the manager, before go-live | accepted; "before go-live" replaced by 0026 |
| [0015](0015-single-release-version.md) | One release version for the whole application | accepted |
| [0016](0016-dependency-choices.md) | Approved dependencies and excluded libraries | accepted |
| [0017](0017-windows-shared-hosting-sql-server.md) | Windows shared hosting as a second target, with SQL Server and job modes | accepted |
| [0018](0018-messenger-bots-phone-identity.md) | Messenger bots through provider adapters, with the phone number as identity | accepted |
| [0019](0019-digit-style-by-font.md) | Persian digits as a font choice, building default with a per-user override, text always Western | accepted |
| [0020](0020-multi-tenant-from-day-one.md) | Multi-tenant from day one, one building per tenant | accepted |
| [0021](0021-central-accounts-and-phone-changes.md) | Parties, central accounts, building memberships and phone-number changes | accepted |
| [0022](0022-building-backup-and-restore.md) | Building backups made and restored by the manager | accepted |
| [0023](0023-blocks-as-a-label.md) | Blocks as a label on records, with shared funds | accepted |
| [0024](0024-personal-money-outside-the-ledger.md) | Bank accounts: personal money outside the ledger, projects as labels | accepted |
| [0025](0025-ledger-seal.md) | A signed copy of every posted entry | superseded by 0027 |
| [0026](0026-start-of-the-books-and-history.md) | Books start with opening balances; history may follow | accepted |
| [0027](0027-trusted-operators-no-encryption.md) | The platform's operators are trusted: no encryption of stored data, no ledger seal | accepted |
