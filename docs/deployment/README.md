# Deployment

Decisions: ADR 0006, 0007, 0011, 0015. Environments: `development` (local Docker Compose) and `production` (the owner's server).

## Production layout

- Host nginx terminates TLS (existing certbot) and proxies to the app container on `127.0.0.1:<port>`.
- App container: the ASP.NET Core host serving the API, the WebAssembly client and user docs.
- PostgreSQL: the host service, reached from the container through the Docker bridge address (`172.17.0.1`) or `host.docker.internal`.
- Files: a host directory mounted as a volume (`FileStorage:Provider=Local`) or S3-compatible storage (`FileStorage:Provider=S3`).
- Optional `clamav` container (profile `clamav`, off by default).

## Files in `deploy/`

| File | Purpose |
| --- | --- |
| `compose.yaml` | Production services: `app` (and `clamav` under a profile) |
| `compose.dev.yaml` | Development overrides: a local PostgreSQL container, MinIO for S3 testing, Mailpit for email |
| `.env.example` | Every setting, documented |
| `nginx/buildinghub.conf.example` | Server block: proxy, security headers, `client_max_body_size 6m`, long cache for `/_framework/` |
| `migrate.sh` | Runs the app image once with `--migrate` |
| `healthcheck-cron.sh` | Host cron script: calls `/health/ready` every minute; emails and posts to Telegram on failure and recovery |

## Configuration

| Key | Default | Notes |
| --- | --- | --- |
| `ConnectionStrings__BuildingHub` | — | Required, secret |
| `FileStorage__Provider` | `Local` | `Local` or `S3` |
| `FileStorage__LocalPath` | `/data/files` | Mounted volume |
| `FileStorage__S3__*` | — | Endpoint, bucket, keys (secret) |
| `Alerting__Email__*` | — | SMTP host, port, user, password (secret), recipients |
| `Alerting__Telegram__BotToken` | — | Secret; empty disables Telegram |
| `Alerting__Telegram__ChatId` | — | The `ops-alerts` channel |
| `Alerting__Telegram__Proxy` | empty | Optional HTTP or SOCKS5 proxy, off by default |
| `Scanning__ClamAv__Enabled` | `false` | Enables the ClamAV check |
| `Security__BankIdentifiers__EncryptAtRest` | `false` | Encrypts people's bank identifiers (R-0020); needs the two keys below |
| `Security__BankIdentifiers__HmacKey` | — | Secret; required when encryption is on |
| `DataProtection__KeyRingPath` | — | Mounted secret folder for the key ring used by identifier encryption |
| `BankFees__Mellat__*` | per fee type | Fee table used to split transfer fees (R-0013 FR-13) |
| `Logging__File__Path` | empty (compose sets `/data/logs`) | Rolling files, 14 days, 50 MB each; empty writes to the console only |
| `RateLimiting__ApiPermitsPerMinute` | `300` | Per client address, API routes only |
| `RateLimiting__SensitivePermitsPerMinute` | `10` | Per client address, for login, TOTP and setup |
| `Setup__Code` | random per start | One-time code the setup wizard asks for. When unset, the app writes a random code to its log (warning level) while the building is not set up; read it with `docker compose logs app`. |
| `App__TotpIssuer` | `BuildingHub` | Name shown in authenticator apps |
| `Proxy__KnownNetworks__N` | loopback and `172.16.0.0/12` | Proxies whose `X-Forwarded-For` is trusted |
| `App__ErrorTypeBaseUrl` | `https://buildinghub.example/errors` | Base of the `type` URL in error responses |
| `App__PublicBaseUrl` | — | Used for QR links and email links |
| `App__SourceCodeUrl` | repository URL | Footer link with the release tag (AGPL) |
| `FeatureManagement__*` | per flag | Feature flags |
| `Build__RegistryMirror` | empty | Optional mirror for base images (build argument) |
| `Build__NuGetMirror` | empty | Optional NuGet source (build argument) |

## Release

1. `./build/release.sh 1.3.0`: clean checkout of tag `v1.3.0`, full ci.sh in a container, image `buildinghub:1.3.0` built; for minor releases the test report is written to `docs/test-reports/`.
2. `./deploy/migrate.sh 1.3.0` applies migrations (expand-only changes are compatible with the running version, DBC-03).
3. `docker compose up -d` with the new tag (strategy `recreate`; target downtime under 2 minutes).
4. Check `/health/ready` and the About page version.

Rollback: start the previous image tag; migrations are backward compatible by the expand-then-contract rule, so the old version runs on the new schema.

The image can also be exported with `docker save` for servers that cannot reach a registry.

## Backup and restore runbook (operator)

Backups are the operator's responsibility (ADR 0011).

- **Database:** nightly `pg_dump --format=custom` of the BuildingHub database, kept 30 daily and 12 monthly copies on a different disk or machine.
- **Files:** nightly copy of the file storage directory (rsync with hard-link snapshots) or S3 bucket versioning.
- **Restore test, at least monthly:** restore the latest dump into a scratch database, start the app against it with a copy of the files, open a statement and the trial balance, then record the date in the admin screen "Backup verification". The dashboard warns when the last verification is older than 30 days.

## Development

`docker compose --env-file deploy/dev.env -f deploy/compose.yaml -f deploy/compose.dev.yaml up --build` builds the image and starts the app (http://127.0.0.1:8085), PostgreSQL (127.0.0.1:5442) and Mailpit (http://127.0.0.1:8025); MinIO joins when file storage arrives. `deploy/dev.env` holds the development values that `compose.yaml` requires; it contains no secrets. `dotnet watch` on `BuildingHub.Api` is also supported with the same dev services.
