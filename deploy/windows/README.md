# BuildingHub on Windows shared hosting

Requirement R-0022, ADR 0017. One IIS site runs the whole application (API and WebAssembly client) against a SQL Server database, with no Docker, no shell and no installed .NET runtime. What the profile turns off or makes manual is listed in [docs/deployment](../../docs/deployment/README.md#capabilities-by-profile).

## What you need

- An IIS 10 site with the ASP.NET Core Module (the .NET hosting bundle) installed by the host; the package carries its own .NET runtime.
- SQL Server 2019 or later (Express is enough): one empty database and one login that owns it.
- HTTPS for the site, and at least 512 MB of memory for its application pool.
- The package of a release, `buildinghub-<version>-win-x64.zip`, made by `./build/release.sh <version>` (or `./build/package-windows.sh <version>` from a checkout).
- The FTPS account of the site (explicit TLS; almost every Windows host offers it), and the deploy tool for your computer: `buildinghub-deploy-<version>-linux-x64` or `buildinghub-deploy-<version>-win-x64.exe`, built by `release.sh` next to the package (or `./build/package-deploy-tool.sh <version>`).

## What the package holds

| Path | What it is |
| --- | --- |
| `BuildingHub.package.json` | The package's version, which the deploy tool waits for the site to report |
| `BuildingHub.Api.exe` and the `.dll` files | The application, self-contained for 64-bit Windows, with the Windows SkiaSharp and HarfBuzzSharp libraries for statement images |
| `wwwroot/` | The WebAssembly client |
| `web.config` | IIS settings: in-process hosting, request bodies up to 6 MB, the shared-hosting profile (`Hosting__Profile=SharedHosting`) |
| `appsettings.json` | Defaults; do not edit, it is replaced on every upgrade |
| `appsettings.Production.json.example` | The settings you fill in, as `appsettings.Production.json` |
| `migrations-sqlserver.sql`, `migrations-postgresql.sql` | Idempotent scripts that bring a database up to this version; safe to run again |
| `App_Data/files/` | Uploaded files (`FileStorage:Provider` `Local`); part of every backup |
| `App_Data/logs/` | Log files (14 days); IIS never serves `App_Data` |
| `LICENSE`, `NOTICE`, `THIRD-PARTY-NOTICES.md` | Licences (AGPL-3.0 and the libraries') |

## Install

1. In the host panel, create the site (HTTPS on) and the SQL Server database with its login.
2. Put the files on the site with the deploy tool (see [Deploy and upgrade](#deploy-and-upgrade)); it uploads every file the first time. Without the tool, upload the contents of the zip to the site's root folder by hand, keeping the folders.
3. Copy `appsettings.Production.json.example` to `appsettings.Production.json` and fill it in:
   - `ConnectionStrings:BuildingHub`: the database's connection string from the panel.
   - `App:PublicBaseUrl`: the site's address with `https://`.
   - `Ledger:Seal:Keys`: required; a long random text of at least 32 characters without commas, which signs the posted entries of the ledger (R-0030). The application does not start without it. Keep a copy apart from the database and its backups: without the key, earlier entries can no longer be proven. To replace it later, put the new key first and keep the old one after a comma.
   - `Database:MigrateOnStartup`: `true` lets the application create and upgrade its tables itself; set `false` and run `migrations-sqlserver.sql` in the panel's database tool instead, if you prefer.
   - Email (`Email:From`, `Email:Smtp:*`): optional, for password reset links and notices.

   If the panel can set environment variables, use them instead for the connection string and passwords (`ConnectionStrings__BuildingHub`, `Ledger__Seal__Keys`, `Email__Smtp__Password`). Make the file readable only by the site's own account if the panel allows it.
4. Open the site. While the tables are created you see a short "Updating" page; then the installation wizard opens. Finish it at once: whoever completes it becomes the administrator (risk K29). To create the administrator without the wizard, set `Setup:WizardEnabled` to `false` and run `BuildingHub.Api.exe --create-admin --phone <mobile> --name "<full name>"` if the host gives you a console.
5. Jobs (reminders, clean-ups) run when someone visits the site, at most once a minute, and from "Run now". For regular runs, set `Jobs:Mode` to `Triggered`, choose a long random `Jobs:TriggerToken`, and add a scheduled task in the panel, or an external scheduler, that calls every 15 minutes:

   ```text
   POST https://<your-site>/api/buildinghub/v1/system/jobs/run-due
   Authorization: Bearer <Jobs:TriggerToken>
   ```

6. Add an external uptime monitor on `https://<your-site>/health/ready`: shared hosting has no host cron for the "app is down" alert.

## Deploy and upgrade

The deploy tool (R-0022 FR-9) runs on your computer, Linux or Windows, and talks to the host over FTPS only; plain FTP is refused before any user name or password is sent.

1. Copy [site.json.example](site.json.example) to a folder of your own (not the repository) as `site.json` and fill it in: the FTPS host, user and folder, and the site's address. If the host's certificate is self-signed, add its SHA-256 fingerprint; otherwise the certificate must be valid.
2. Give the password through the environment, or let the tool ask for it; it is never a command-line argument and never printed:

   ```sh
   export BUILDINGHUB_DEPLOY_PASSWORD='...'   # or leave it unset to be asked
   ./buildinghub-deploy-1.3.0-linux-x64 deploy --package buildinghub-1.3.0-win-x64.zip --site ~/sites/building/site.json --dry-run
   ./buildinghub-deploy-1.3.0-linux-x64 deploy --package buildinghub-1.3.0-win-x64.zip --site ~/sites/building/site.json
   ```

   `--dry-run` connects and lists the files to add (`+`), replace (`~`) and delete (`-`) without changing anything.
3. The tool compares the package with the manifest of the last deployment, `App_Data/deploy/manifest.json` (SHA-256 per file), and sends only what changed:
   1. changed files go up under temporary names (`*.deploying`) while the site still runs;
   2. `app_offline.htm` goes up, IIS stops the application and shows an "Updating" page;
   3. the temporary files replace the old ones, files the new package no longer has are deleted, and the manifest is written;
   4. `app_offline.htm` is removed, and the tool waits until `/health/ready` passes and `GET /api/buildinghub/v1/system/info` reports the new version (with `Database:MigrateOnStartup` the migrations run now, behind the "Updating" page; otherwise run the new `migrations-sqlserver.sql` before step 4).

   It never writes or deletes `App_Data` or `appsettings.Production.json`. Exit code 0 means the new version runs; 1 means it failed, with the reason; 2 means wrong arguments or site file.
4. If the tool stops halfway (lost connection, wrong permissions, a site that does not come up), the site stays behind the "Updating" page. Fix the cause and run the same command again: it continues where it stopped. `--all` uploads every file, for example after files were changed by hand on the host.

A first deployment over a site whose files were copied by hand has no manifest: the tool uploads every file and deletes none, so delete leftovers of older versions by hand once.

Rollback: deploy the previous package with the same command. Migrations only add to the schema until a later release removes what is no longer used (expand, then contract), so the previous version runs on the newer database.

### By hand, without the tool

1. Upload `app_offline.htm` (any small HTML page with that name) to the site root; IIS stops the application and shows that page.
2. Upload the new package's files over the old ones. Never overwrite `appsettings.Production.json` or `App_Data`, and delete files the new package no longer has. Afterwards delete `App_Data/deploy/manifest.json`, if it exists, so the tool's next run uploads every file.
3. Delete `app_offline.htm`. With `Database:MigrateOnStartup` the first request applies the new migrations behind the "Updating" page; otherwise run the new `migrations-sqlserver.sql` first.
4. Check `/health/ready` and the version in `/api/buildinghub/v1/system/info`.

## Backups

Use the host panel's database backups and file backups (ADR 0011); `App_Data/files` holds the uploaded files unless they are in S3 storage, so back it up together with the database; `App_Data/logs` holds the logs and `ledger-seal-heads.json`, which the nightly check of the ledger compares with (docs/deployment, jobs runbook). Restore into a scratch database now and then, and check that the site opens on it.

## Troubleshooting

- **HTTP 500.30 or 500.31 at start-up:** the application did not start. Read the newest file in `App_Data/logs`; for errors before logging starts, set `stdoutLogEnabled="true"` in `web.config` for one start, then back to `false`.
- **"Ledger:Seal:Keys is required" in the log:** the key of the ledger's seal is missing or shorter than 32 characters; see Install, step 3.
- **"Updating" page that does not go away:** the migration failed; the log says why. Fix the cause (often the login's permissions) and recycle the application pool.
- **Jobs overdue:** call the trigger URL by hand, or press "Run now"; check that the scheduled task sends the token.

## Smoke test of a package

Before a minor release, install its package on an IIS site with an empty SQL Server database and record the result in [docs/deployment/windows-smoke-test.md](../../docs/deployment/windows-smoke-test.md) (R-0022 AC-1; up to sign-in until the claim and statement features exist).
