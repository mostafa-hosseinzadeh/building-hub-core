# Deployment

Decisions: ADR 0006, 0007, 0011, 0015, 0017, 0018. Environments: `development` (local Docker Compose) and `production`. Production targets: the owner's server with Docker Compose, or a single Windows shared hosting site ([below](#windows-shared-hosting)).

## Production layout

- Host nginx terminates TLS (existing certbot) and proxies to the app container on `127.0.0.1:<port>`.
- App container: the ASP.NET Core host serving the API, the WebAssembly client and user docs.
- PostgreSQL: the host service, reached from the container through the Docker bridge address (`172.17.0.1`) or `host.docker.internal`. The app's database user owns the BuildingHub database: the migrations create the trusted `btree_gist` extension, which needs the `CREATE` privilege on the database but no superuser rights.
- Files: a host directory mounted as a volume (`FileStorage:Provider=Local`) or S3-compatible storage (`FileStorage:Provider=S3`).
- Optional `clamav` container (profile `clamav`, off by default): not used by release 1.0, scanning comes after it (R-0017 FR-6).

## Files in `deploy/`

| File | Purpose |
| --- | --- |
| `compose.yaml` | Production services: `app` (and `clamav` under a profile) |
| `compose.dev.yaml` | Development overrides: a local PostgreSQL container, SeaweedFS for S3 testing (profile `s3`), Mailpit for email |
| `.env.example` | Every setting, documented |
| `nginx/buildinghub.conf.example` | Server block: proxy, security headers, `client_max_body_size 6m`, long cache for `/_framework/` |
| `migrate.sh` | Runs the app image once with `--migrate` |
| `healthcheck-cron.sh` | Host cron script: calls `/health/ready` every minute; emails and posts to Telegram on failure and recovery |
| `windows/` | The Windows package's `web.config`, settings example, deploy tool site file example and install guide (R-0022) |

## Configuration

| Key | Default | Notes |
| --- | --- | --- |
| `ConnectionStrings__BuildingHub` | — | Required, secret |
| `Database__Provider` | `PostgreSql` | `PostgreSql` or `SqlServer` (ADR 0017) |
| `Database__MigrateOnStartup` | `false` | Shared hosting only: apply migrations at start-up behind a maintenance page |
| `Hosting__Profile` | `Container` | `Container` or `SharedHosting`; sets the defaults below |
| `Jobs__Mode` | `InProcess` (`Manual` on shared hosting) | `InProcess`, `Triggered` or `Manual` |
| `Jobs__TriggerToken` | — | Secret; required for `Triggered`. Without it the trigger URL refuses every call |
| `Jobs__TickSeconds` | `15` | How often the in-process timer looks for due jobs |
| `Jobs__CatchUpSeconds` | `60` | Least time between two catch-up checks after requests; `0` turns the check off |
| `Jobs__ChunkSeconds`, `Jobs__LeaseSeconds` | `25`, `120` | Longest chunk of a job, and how long a lease outlives an instance that stopped |
| `Jobs__RunsRetentionDays` | `30` | Job run history kept for the job list |
| `Jobs__<Name>__Enabled`, `Jobs__<Name>__PeriodMinutes` | `true`, per job | Pause or retune one job; names in the jobs runbook below |
| `FileStorage__Provider` | `Local` | `Local` or `S3` |
| `FileStorage__LocalPath` | `/data/files` (`App_Data/files` on shared hosting) | Mounted volume; a relative path is under the application's folder |
| `FileStorage__S3__ServiceUrl` | — | Address of the S3-compatible storage; empty for Amazon S3 |
| `FileStorage__S3__Region` | `us-east-1` | Region used in signatures |
| `FileStorage__S3__Bucket` | — | Required for `S3`; an existing, private bucket |
| `FileStorage__S3__AccessKey`, `FileStorage__S3__SecretKey` | — | Required for `S3`; secrets. The key needs to read, write and delete objects of the bucket |
| `FileStorage__S3__ForcePathStyle` | `true` with a `ServiceUrl` | Bucket in the path instead of the host name |
| `Email__From` | — | Sender address; email (password reset links, alerts) is off until this and `Email__Smtp__Host` are set |
| `Email__Smtp__Host`, `Email__Smtp__Port` | —, `587` | SMTP server |
| `Email__Smtp__Security` | `StartTls` | `StartTls`, `SslOnConnect` (port 465) or `None` (local relay only) |
| `Email__Smtp__UserName`, `Email__Smtp__Password` | — | SMTP login; the password is a secret |
| `Alerting__Email__To__*` | — | Alert recipients |
| `Alerting__Messenger__Provider` | empty | `Telegram` or `Bale`: which bot posts operations alerts; empty disables messenger alerts |
| `Alerting__Messenger__ChatId` | — | The `ops-alerts` channel |
| `Messengers__Telegram__Enabled`, `Messengers__Bale__Enabled` | `false` | Each bot on or off (R-0021 FR-1); Telegram after release 1.0 |
| `Messengers__<Provider>__BotToken` | — | Secret |
| `Messengers__<Provider>__BotUsername` | — | For deep links and the site's "open the bot" button |
| `Messengers__<Provider>__ApiBaseUrl` | provider's | `https://api.telegram.org`, `https://tapi.bale.ai` |
| `Messengers__<Provider>__Delivery` | `Webhook` | `Webhook` or `Polling` (container profile only) |
| `Messengers__<Provider>__WebhookSecret` | — | Secret; checked on every update |
| `Messengers__<Provider>__Proxy` | empty | Optional HTTP or SOCKS5 proxy, off by default |
| `Scanning__ClamAv__Enabled` | `false` | Enables the ClamAV check (after release 1.0) |
| `Ledger__Seal__Keys` | — | Required, secret; without it the application does not start (R-0030). The keys that sign posted entries, each at least 32 characters (`openssl rand -base64 32`), separated by commas: the first signs, the others only verify what they signed. To replace the key, put the new one first and keep the old one. Keep them in a backup apart from the database's |
| `Security__BankIdentifiers__EncryptAtRest` | `false` | Encrypts the bank numbers of people, providers and the building's own account (R-0020, R-0027, R-0029); needs the two keys below. To turn it off again, keep both keys set until the `BankIdentifierEncryption` job has converted the numbers back |
| `Security__BankIdentifiers__HmacKey` | — | Secret, at least 32 characters (`openssl rand -base64 32`); required when encryption is on. To change it, turn encryption off, let the job run, then turn it on with the new key |
| `DataProtection__KeyRingPath` | — | Mounted folder for the key ring used by identifier encryption; it must exist and be writable at the first start with encryption. Back it up apart from the database: without it the numbers are lost |
| `BankFees__Mellat__*` | per fee type | Fee table used to split transfer fees (R-0013 FR-13) |
| `Logging__File__Path` | empty (compose sets `/data/logs`; `App_Data/logs` on shared hosting) | Rolling files, 14 days, 50 MB each; empty writes to the console only |
| `RateLimiting__ApiPermitsPerMinute` | `300` | Per client address, API routes only |
| `RateLimiting__SensitivePermitsPerMinute` | `10` | Per client address, for login, TOTP and setup |
| `Setup__WizardEnabled` | `true` | The installation wizard at `/setup`, which creates the first administrator without any code (R-0023 FR-1). Finish it right after deploying; set `false` on an installation others could reach before it was installed, and create the administrator with `--create-admin` instead (risk K29). |
| `App__TotpIssuer` | `BuildingHub` | Name shown in authenticator apps |
| `Proxy__KnownNetworks__N` | loopback and `172.16.0.0/12` | Proxies whose `X-Forwarded-For` is trusted |
| `App__ErrorTypeBaseUrl` | `https://buildinghub.example/errors` | Base of the `type` URL in error responses |
| `App__PublicBaseUrl` | — | Used for QR links, email links and the bot's sign-in and reset links; password reset by email needs it (R-0003 FR-5), and the bot's webhook needs it with HTTPS |
| `Messaging__Polling` | `false` | The platform bot polls the messenger instead of receiving a webhook: for the container profile and development, where the messenger cannot reach the server (ADR 0018) |
| `Messaging__OutboxIntervalSeconds` | `5` | How often the bot's outbox is sent; `0` turns the worker off |
| `App__SourceCodeUrl` | repository URL | Footer link with the release tag (AGPL) |
| `FeatureManagement__*` | per flag | Feature flags |
| `Build__RegistryMirror` | empty | Optional mirror for base images (build argument) |
| `Build__NuGetMirror` | empty | Optional NuGet source (build argument) |

## Release

1. `./build/release.sh 1.3.0`: clean checkout of tag `v1.3.0`, full ci.sh in a container, then the Windows package `artifacts/buildinghub-1.3.0-win-x64.zip`, the deploy tool `artifacts/buildinghub-deploy-1.3.0-{linux-x64,win-x64.exe}` and the image `buildinghub:1.3.0`; for minor releases the test report is written to `docs/test-reports/`.
2. `./deploy/migrate.sh 1.3.0` applies migrations (expand-only changes are compatible with the running version, DBC-03).
3. `docker compose up -d` with the new tag (strategy `recreate`; target downtime under 2 minutes).
4. Check `/health/ready` and the About page version.

Rollback: start the previous image tag; migrations are backward compatible by the expand-then-contract rule, so the old version runs on the new schema.

The image can also be exported with `docker save` for servers that cannot reach a registry.

## Jobs runbook (operator)

Scheduled jobs run in the mode of `Jobs__Mode` (ADR 0017): an in-process timer, the trigger URL, or by hand; in every mode a check after requests starts jobs that are due, at most once a minute. Each run is listed in `GET /api/buildinghub/v1/system/jobs` and its history (30 days) in `system/jobs/runs`, both for the administrator, and logged with its outcome and counts. `POST system/jobs/{name}/run` runs one now ("Run now"; the System page shows these from milestone M7). A job that stops halfway continues from its checkpoint on the next run; a job late by more than its period shows as overdue.

| Job | Every | What it does | If it does not run | Recovery |
| --- | --- | --- | --- | --- |
| `SubscriptionCheck` | hour | Starts the trial of buildings that reached the free limit; sends the 14-, 7- and 1-day subscription reminders, each once (R-0026) | Reminders come late; a building past its end still turns read-only on time, because the state is computed on each request | Run it; it is safe to repeat |
| `LedgerConsistency` | day | Checks every building's ledger (R-0007 NFR-1): each entry has lines and balances in each fund, lies in its year, numbers have no gap, years follow each other, closed years hold no income or expenses, lines of the bank and the cash box name their account, a replaced bank account is empty | Tampering or a defect stays unnoticed | Run it. A run with failed items, or an error "The ledger of building … breaks the rule …" in the log, is an incident: keep the log and a backup, change nothing by hand, and report it |
| `LedgerSeal` | day | Compares every posted entry with its signed copy and checks the signatures, their chain and the numbers (R-0030 FR-3). Keeps the last number and signature of each fiscal year in `ledger-seal-heads.json` in the log folder, and compares the next run with it | A change made around the application stays unnoticed | See "When the seal check finds something" below |
| `BankIdentifierEncryption` | hour | Converts stored bank numbers to what `Security__BankIdentifiers__EncryptAtRest` says, after it changed (R-0020 NFR-2) | Numbers stay as they were stored; everything keeps working | Run it. Failed items are numbers whose keys are missing: put the key ring back and run it again |
| `IdempotencyCleanup` | day | Forgets the answers of financial requests older than 24 hours | The table grows | Run it |
| `UnusedFilesCleanup` | hour | Deletes uploads that no record took within 24 hours, with their content; never a file of a record (R-0017 FR-5) | Storage fills with abandoned uploads, and a user with 20 of them cannot upload more | Run it; after a storage error the file stays for the next run |
| `ReceivedUpdatesCleanup` | day | Forgets bot updates handled more than 7 days ago | The de-duplication table grows | Run it |
| `JobRunsCleanup` | day | Deletes job runs older than `Jobs__RunsRetentionDays`, 1,000 at a time | The run history grows | Run it; a large backlog continues on the next run |

### When the seal check finds something

Each finding is an error in the log that names the building, the fiscal year and the entry number, such as "Entry 12 of fiscal year 1405 of building 3 (sample-tower) fails the seal check: entry_changed." Except for `key_missing`, it is an incident: keep the log, `ledger-seal-heads.json` and a backup of the database, change nothing by hand, and report it. After 50 findings in one run the rest are only counted.

| Rule | Meaning |
| --- | --- |
| `entry_changed` | The entry or a line differs from its signed copy, which shows the original (`Ledger.EntrySeal`, `Content`) |
| `entry_missing`, `seal_missing` | The entry, or its copy, was deleted |
| `number_gap` | This number, and perhaps ones after it, are gone with their copies |
| `signature_broken` | The copy itself was changed, or written without the key |
| `chain_broken` | The copy does not follow the one before it |
| `end_removed`, `year_removed` | What the last check saw at the end of the year, or the whole year, is no longer there |
| `key_missing` | The copy was signed with a key that is not configured: put the earlier key back after the current one in `Ledger__Seal__Keys` |

After restoring an older backup of the database, `end_removed` is expected and comes back every night: delete `ledger-seal-heads.json`, and the next run records the restored state. Without a log folder (`Logging__File__Path`) entries removed from the end of a year cannot be noticed; the log then holds a warning.

The bot's outbox (`Messaging__OutboxIntervalSeconds`) and email are queues, not scheduled jobs: they are sent while the application runs, in every mode.

## Backup and restore runbook (operator)

Backups are the operator's responsibility (ADR 0011).

- **Database:** nightly `pg_dump --format=custom` of the BuildingHub database, kept 30 daily and 12 monthly copies on a different disk or machine.
- **Files:** nightly copy of the file storage directory (rsync with hard-link snapshots) or S3 bucket versioning.
- **Keys:** a copy of `Ledger__Seal__Keys`, and of the bank identifier keys when they are used, kept apart from the database's backup. Losing the seal's key means that earlier entries can no longer be proven.
- **Restore test, at least monthly:** restore the latest dump into a scratch database, start the app against it with a copy of the files, open a statement and the trial balance, then record the date in the admin screen "Backup verification". The dashboard warns when the last verification is older than 30 days.

## Development

`docker compose --env-file deploy/dev.env -f deploy/compose.yaml -f deploy/compose.dev.yaml up --build` builds the image and starts the app (http://127.0.0.1:8085), PostgreSQL (127.0.0.1:5442) and Mailpit (http://127.0.0.1:8025); Files go to a volume; to try S3 storage, add `--profile s3` and set `FILE_STORAGE_PROVIDER=S3`, which uses a SeaweedFS container. `deploy/dev.env` holds the development values that `compose.yaml` requires; it contains no secrets. `dotnet watch` on `BuildingHub.Api` is also supported with the same dev services.

## Windows shared hosting

Requirement R-0022, ADR 0017. One IIS site runs the whole application (API, WebAssembly client, user documentation) against SQL Server.

### Host requirements

- IIS 10 with the ASP.NET Core Module (the .NET hosting bundle) installed; the package is self-contained, so no particular .NET runtime is needed.
- SQL Server 2019 or later (Express is enough), one database and one login.
- HTTPS for the site (needed for cookies and bot webhooks), at least 512 MB of memory for the application pool.

### Capabilities by profile

| Capability | Container | Shared hosting |
| --- | --- | --- |
| Database | PostgreSQL (or SQL Server) | SQL Server |
| Jobs | In-process timers | Triggered by the host panel's scheduled task or an external scheduler, or manual from the System page; overdue jobs also start on wake-up |
| Migrations | `migrate.sh` | At start-up behind a maintenance page, or the idempotent SQL script |
| Files | Volume or S3 | `App_Data/files` or S3 |
| Logs | Console and files | Files in `App_Data/logs` |
| ClamAV (after release 1.0) | Optional | Off |
| Bot updates | Webhook or polling | Webhook only |
| Messenger proxy | Optional | Only if the host allows outbound proxies |
| "App is down" alert | Host cron script | External uptime monitor |
| Backups | Host (ADR 0011) | Host panel's database and file backups |

### Install, upgrade and smoke test

The step-by-step guide is [deploy/windows/README.md](../../deploy/windows/README.md): what the package holds, the settings file, migrate-at-start or the idempotent script, scheduling jobs with the trigger URL, deploying and upgrading with the deploy tool (`tools/BuildingHub.Deploy`, FTPS) or by hand, rollback, backups and troubleshooting. Each minor release's package is tried on a real IIS site and recorded in [windows-smoke-test.md](windows-smoke-test.md).

