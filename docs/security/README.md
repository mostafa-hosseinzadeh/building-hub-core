# Security

Target: OWASP ASVS 5.0 level 2 (`security.asvsLevel: 2`). Decisions: ADR 0010, 0012, 0013, 0017, 0018. Requirements: R-0003, R-0004, R-0017, R-0019, R-0021, R-0022.

## Authentication

- ASP.NET Core Identity; passwords hashed with Identity's PBKDF2 defaults; minimum 10 characters, checked against a bundled list of common passwords.
- Session cookie: `HttpOnly`, `Secure`, `SameSite=Strict`, 8-hour sliding expiry, 7-day absolute; session invalidated on password or role change.
- Antiforgery: POSTs require the `X-CSRF` header carrying the antiforgery token from `GET access/session`. The token is bound to the signed-in user, so the client reads the session again after login, TOTP login and logout.
- Setup: the setup wizard needs a one-time setup code (`Setup:Code`, or a random code written to the log at start-up while the building is not set up), so reaching a fresh installation first is not enough to claim it.
- TOTP required for administrator, manager, incoming manager and auditor; until enrolled, such a user's session reaches only the session and enrolment endpoints (403 `access.totp_enrolment_required`). Enrolment shows the key as text, as an `otpauth://` link (opens the authenticator app on the same phone) and as a QR code (for another screen); 10 recovery codes are issued.
- Step-up TOTP for export, fiscal-year close or reopen, forced handover, bank account change.
- Lockout for 15 minutes after 5 failures in 15 minutes (password and TOTP failures count; failures older than 15 minutes are forgotten); lockouts and failures are audited; rate limiting on login, TOTP, setup, reset and invitation endpoints (ASP.NET Core rate limiter).
- Roles in the session are refreshed from the database every minute (security stamp validation), and a role change updates the security stamp.
- Reset by email link (when SMTP is configured) or one-time code issued by a manager or admin; codes single-use, 24-hour expiry, stored hashed.

## Authorization

- Policies per role (`Authenticated`; `Administration` for the administrator's configuration endpoints; `Management` for the active manager's writes and `ManagementRead` for the manager and the auditor; more join with their features); a role policy also names the role recorded as the acting role in audit events. Owner and resident roles come from the tenures of the person linked to the account, from a tenure's first day on and also after it ends. Data scopes applied in queries: active manager (all current), past manager (term dates, no contact details), incoming manager (handover), auditor (all, read-only), admin (configuration only), owner and resident (own tenures within their dates).
- Every endpoint declares a policy (API-08), checked by an architecture test. There is no fallback policy, because it would also apply to static files and turn unknown API routes into 401 instead of 404. Failures are RFC 9457 problems: 401 `access.unauthenticated`, 403 `access.forbidden_role` or `access.totp_enrolment_required`.
- Objects are always loaded through scoped queries; an object outside the scope returns 404, not 403, to avoid revealing existence.
- Integration tests cover each endpoint for each role (allow and deny).

## Input and output

- Contracts validated at the API boundary; domain re-checks invariants.
- No raw SQL built from strings.
- Blazor encodes output by default; no `MarkupString` from user input.
- Content Security Policy without external sources: `default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self'; img-src 'self' data: blob:; connect-src 'self'; frame-ancestors 'none'`; plus HSTS, `X-Content-Type-Options`, `Referrer-Policy: same-origin` (set in nginx and the app).
- Regular expressions run with a 100 ms timeout.

## Files

- 5 MB limit (nginx 6 MB body limit, app 5 MB); allow-list by file signature: JPEG, PNG, WebP, PDF.
- Images decoded and re-encoded with SkiaSharp (removes metadata and malformed payloads); PDFs stored as-is and always served as attachments.
- Random storage keys; original names kept only as metadata.
- Served only through `GET files/{id}` after checking access to the owning record; `X-Content-Type-Options: nosniff`.
- Optional ClamAV scan (off by default) before a file becomes visible.

## Secrets and configuration

Secrets come from environment variables or Docker secrets only (on Windows shared hosting, the panel's environment variables or `appsettings.Production.json`, which in-process hosting never serves): database connection string, SMTP password, bot tokens and webhook secrets, job trigger token, S3 keys, data protection key location. Data protection keys persist in the database. Nothing secret in the repository; ci.sh runs a secret scan.

## Audit

Append-only `Audit.AuditEvent` with hash chain; records user, role acted as, action, entity, changes (personal data masked where not needed), correlation ID. Login successes and failures, role changes, exports, closes, reopenings, imports and all financial actions are audited. Audit events are kept for the life of the installation.

## Bank identifiers (R-0020)

Card numbers, account numbers and IBANs of people are personal financial data. Full values are shown only to the active manager and the auditor, masked to the last four characters elsewhere, never logged, and masked in audit events. Encryption at rest is optional (`Security:BankIdentifiers:EncryptAtRest`, default `false`): when on, values are encrypted with ASP.NET Data Protection using a key ring on a separate mounted secret and looked up by HMAC-SHA256 of the normalised value.

## Privacy

Only needed personal data is stored (DES-03): residents are counted, not listed; contact details hidden from past managers; no analytics or third-party calls from the client; images stripped of location data.

## Dependencies

ci.sh runs `dotnet list package --vulnerable --include-transitive` and fails on high or critical; licence check fails on non-allow-listed licences.

## Verification

An ASVS 5.0 level 2 checklist in this folder is walked through for each minor release and its result stored in the release's test report.

## Messenger bots (R-0021, ADR 0018)

- Identity is the account phone number. Linking needs the messenger's own-contact share (the contact's user ID must equal the sender's) matching the account phone, or a single-use link code (15 minutes, stored hashed). Handles are never used to identify anyone.
- Administrator, manager, incoming manager and auditor links also need a TOTP code; bot financial actions ask again when the last TOTP is older than the step-up period, set by the administrator in the building settings (0 = every action, at most 60 minutes, default 15; changes audited). The bot deletes the message with the code where the provider allows it. TOTP enrolment stays on the site.
- A phone number change suspends links verified with the old number. Links and unlinks are audited and listed for the user on the site, where they can revoke them.
- Webhook updates are accepted only with the provider's secret; unknown or disabled providers return 404; updates are de-duplicated and rate limited per chat.
- Bots answer only in private chats with linked accounts; group messages are ignored except the alerts channel. Phone numbers and full bank identifiers are never sent to chats.
- Every bot action uses the API's use cases, policies, data scopes and idempotency; audit events record the channel.

## Shared hosting (R-0022, ADR 0017)

- The job trigger endpoint needs a bearer token compared in constant time and is rate limited.
- `App_Data` holds files and logs and is never served.
- The maintenance page during migrate-at-start shows no details.
