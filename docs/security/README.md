# Security

Target: OWASP ASVS 5.0 level 2 (`security.asvsLevel: 2`). Decisions: ADR 0010, 0012, 0013, 0017, 0018. Requirements: R-0003, R-0004, R-0017, R-0019, R-0021, R-0022.

## Authentication

- ASP.NET Core Identity; passwords hashed with Identity's PBKDF2 defaults; minimum 10 characters, checked against a bundled list of common passwords.
- Session cookie: `HttpOnly`, `Secure`, `SameSite=Strict`, 8-hour sliding expiry, 7-day absolute; session invalidated on password or role change.
- Cookies (session, TOTP step, antiforgery) carry the `__Host-` prefix and are always `Secure`. Only in the `Development` environment do they follow the request and drop the prefix, which browsers allow only on Secure cookies, so the local stack works over plain HTTP (owner's approval, 2026-12-14).
- Antiforgery: POSTs require the `X-CSRF` header carrying the antiforgery token from `GET access/session`. The token is bound to the signed-in user, so the client reads the session again after login, TOTP login and logout.
- Installation: the wizard creates the first administrator with no setup code (owner's decision, R-0023 FR-1, risk K29), so whoever reaches a fresh installation first can claim it: the operator finishes it right after deploying, or turns it off (`Setup:WizardEnabled=false`) and runs `--create-admin` on the server, which reads the password from standard input. Once an administrator exists the wizard answers 404 for good (`System.PlatformSettings.InstalledAt`, set by a conditional update so two racing wizards cannot both win). The command also adds administrators later, for instance when the only one is locked out.
- The administrator reads every building's data, read-only: inside a building where they hold no role, every POST is refused with 403 `tenancy.building_read_only` (ADR 0020 revised, R-0004 AC-1). Archived buildings are read-only for their members the same way, and so are suspended ones during their read-only period (default 30 days); after it they answer their members 403 `tenancy.building_suspended`.
- TOTP required for administrator, manager, incoming manager and auditor; until enrolled, such a user's session reaches only the session and enrolment endpoints (403 `access.totp_enrolment_required`). Enrolment shows the key as text, as an `otpauth://` link (opens the authenticator app on the same phone) and as a QR code (for another screen); 10 recovery codes are issued.
- Step-up TOTP for export, fiscal-year close or reopen (step 2.2), forced handover, bank account change: a current code with the request, checked before anything is done; a wrong one counts as a failed sign-in and is audited (`access.totp_failed`).
- Approval in the bot instead of a TOTP code (R-0021 FR-16; ADR 0013; step 3.5b), at sign-in and as step-up:
  - It is bound to the user, the browser session (an id inside the encrypted cookie), the purpose, the building and the record, valid for five minutes and used once; a new request replaces the open one. Only the chat it was sent to can answer, and only while its link is open.
  - It is sent at once and never kept in the outbox; one that is not delivered is taken back. The message names the action, the building and the time, or the kind of device the browser claims to be.
  - At sign-in the user picks the number of the page among three. A rejection or a wrong number ends that sign-in, for a code too, and counts towards the lockout; a locked account neither asks for nor uses approvals.
  - The bot is never both steps of a sign-in: no approval after a sign-in link, nor with a password set by a reset link until the app was used once. Enrolment and linking a chat need the app.
  - At most five requests per user in 15 minutes. Every request, answer, use and refused use is audited (`access.approval_*`), an action's in the chain of its building.
  - It is weaker than the app, because the messenger carries it: whoever holds the bot's token or the user's messenger account, and the password or an open session, can approve.
- Lockout for 15 minutes after 5 failures in 15 minutes (password and TOTP failures and rejected approvals count; failures older than 15 minutes are forgotten); lockouts and failures are audited; rate limiting on login, TOTP, setup and reset endpoints (ASP.NET Core rate limiter).
- Roles in the session are refreshed from the database every minute (security stamp validation), and a role change updates the security stamp.
- Identity: the phone number, in international form (`+98…`), is every account's main identity and a login name; the user name is optional (R-0003 FR-8). A login without letters that reads as a phone number is looked up as one.
- Accounts are created only by verifying a mobile (ADR 0021 point 2): in the platform bot (step T.3b), or by the administrator's manual verification after checking the number outside the system (`POST access/persons/verify`, audited in the platform chain with the number masked and the administrator's reason). It verifies the named account or the unverified account holding the number, or creates one without a password, which the administrator's reset code opens. A verification change renews the account's security stamp. Nobody creates accounts by hand, invitation codes are gone, and managers issue no codes and change no phone numbers (ADR 0021 point 8).
- Memberships and invitations (ADR 0021 points 1, 4 to 6 and 11): every user but the administrator enters a building only with an active `Tenancy.Membership` there, checked on every request together with the roles. A building's unlinked Real record with a mobile and a role is an invitation shown only to the verified holder of that mobile (`GET access/invitations`, 409 `tenancy.verification_required` before verification), never to an account that has not verified, and not from a building the account declined or was removed from until the manager invites again. Accepting links the record and activates the membership; when the recorded and verified names differ after Persian letter normalisation (ی/ي, ک/ك, spaces, half-spaces), access waits for the manager's confirmation, which shows both names (fault 3). "This number no longer belongs to this person" ends the link and the membership at once (faults 1 and 8). The manager's view of a record's invitation never tells whether anyone verified its mobile (fault 4); every answer to an invitation is audited in the platform chain and the building's.
- Building records (ADR 0021): a manager can neither search nor list records outside the building. The one look outside is `POST people/parties/lookup`: for one exact mobile it answers with a verified person's first and last name only (no national code, buildings, roles or contacts), is audited with the mobile masked, and is counted per user per platform day against the administrator's limit (default 60; `tenancy.lookup_limit`, 429), with one conditional update so concurrent lookups cannot pass it. A linked record's kind, name and mobile cannot be changed by the building (`parties.name_change_not_allowed`, `parties.linked_change_not_allowed`).
- Reset codes: 12 characters of Crockford base 32 (60 random bits), issued by the administrator only, shown once, stored as SHA-256 (enough for random codes), single-use, valid 24 hours (R-0003 AC-3); a new code revokes the account's open ones. A wrong login and a wrong code get the same answer (`access.code_invalid`); "expired" is told only to someone holding the code. Setting a password with a code or link unlocks the account and ends its other sessions.
- Reset by email (when `Email__*` and `App__PublicBaseUrl` are configured): `POST access/password/forgot` always answers 202 and only queues the email, so neither the answer nor its timing tells which logins exist. The link carries the user id and an Identity reset token in the URL fragment, which browsers do not send to servers; the token is tied to the security stamp (single use) and lasts 24 hours. The link's address comes from configuration, never from the request's Host header. Without email the session says so (`passwordResetByEmail: false`) and the page points to a manager or administrator (R-0003 AC-2).
- Platform bot (ADR 0018, ADR 0021; step T.3b): updates are accepted only on the webhook with the secret path segment (32 random bytes, compared in constant time; Bale sends no secret header, see `docs/plan/spikes/m1t-3b-bale-bot.md`), or by long polling with `Messaging__Polling`. Each update is handled once (`Messaging.ReceivedUpdate`), only in private chats. The sender is identified by the messenger's user ID, never a handle. A contact verifies a mobile only when the card's `user_id` is the sender's and it is not forwarded (`messaging.contact_not_own`). Bot actions go through the same use cases and are audited with the messenger as the channel. Text sent to Bale has link and instant-view Markdown broken, since a backslash does not escape it there.
- Bot secrets: the token and proxy are set by the administrator, encrypted with ASP.NET Core Data Protection (purpose `BuildingHub.Messaging.BotSecrets.v1`) and never returned by the API. The Data Protection keys are kept in the same database, so the encryption protects against reading the settings row or the API, not against someone holding a full database copy; such a copy must be treated as holding the token. Errors from the messenger are recorded with its code and description only, never the request address, which holds the token.
- One-time links (`Access.OneTimeLink`): 256 random bits, valid 15 minutes, used once (the row's concurrency check stops a second use), stored as SHA-256. Sign-in and reset links travel in the URL fragment and are sent at once, never kept in the outbox; the sign-in page needs a button press, so a link preview cannot use the link up. A sign-in link replaces the password only: an account with TOTP is then asked for its code by the site, as after a password (step T.3c). A connect link (in the bot's `start` parameter) lets the contact shared in that chat verify the signed-in account; an account that never verified may verify only its own number. Issuing a link revokes open links of the same purpose.
- TOTP in the bot (R-0021 FR-5; step T.3c): a chat is linked to an account with TOTP only after a current code typed in the chat, which the bot then deletes from it; a wrong code counts as a failed sign-in (lockout as on the site) and is audited (`access.totp_failed`). An account that must have TOTP and has not enrolled is sent to the site first. The step-up period for financial actions in the bot comes with them (M4B).
- Merges of verified persons (ADR 0021 point 9; step T.3c): the person proves both sides in one session, signed in to the old account on the site with its full second factor (the merge link) and in the bot chat verified as the new person; the administrator then approves or refuses. The merged account is locked for good: no password, no TOTP, unconfirmed phone, lockout without end, refused by reset codes, reset emails and links; its sessions and open links end. The approval moves rows of several buildings in one transaction, visiting each building in turn, and is audited in the platform chain and in each building's chain.
- A number moved to another messenger account (ADR 0021 point 7): the old holder's verified mobile is taken away, their messenger links end, their open links are revoked, their account's phone is no longer confirmed and their sessions end (within a minute; buildings refuse them at once with `tenancy.verification_required`); they are told in their old chat. The move is audited in the platform chain and in the chain of each building the holder belongs to (step T.3c). Phone numbers are unique among accounts that verified them, so the new holder gets an account; only a verification takes a phone from an account that lost it this way.
- Password change needs the current password; it ends the user's other sessions and renews the current one.

## Authorization

- Policies per role (`Authenticated`; `Administration` for the administrator's configuration, account and role endpoints; `AccountSupport` for reset codes and manual verification, administrator; `Management` for the active manager's writes; `ManagementRead` for the manager and the auditor; `ScopedRead` for reads filtered by data scope, manager, auditor, past manager, owner and resident; `LedgerRead` for the ledger's accounts, years and journal, manager, auditor and past manager; the read policies include the administrator; more join with their features); a role policy also names the role recorded as the acting role in audit events. Owner and resident roles come from the tenures of the record linked to the account's verified person, from a tenure's first day on and also after it ends; the auditor role from that record's assignments.
- Role assignment: the administrator assigns and ends administrator roles to accounts (`access/role-assignments`); a building's manager assigns and ends auditor roles to the building's records (`buildings/{route}/access/role-assignments`), which reach the account linked to the record (owner's decision at the start of step T.3a). The manager role is refused with `access.use_handover` (R-0004 AC-4), the others come from terms and tenures. Assignments of one role to one account or record never overlap (exclusion constraint), the last open administrator assignment cannot be ended, and a change updates the holder's security stamp.
- Data scopes, applied in the queries (`DataScope`): active manager and auditor (everything, with contact details); past manager (what overlaps their terms, by the building's dates, names without phone, email or account; journal entries dated within their terms, without balances; R-0004 FR-4); owner and resident (their own tenures, and each tenure's apartment within its dates; contact details of their own person record only; FR-5); incoming manager (handover, M6); administrator (everything, read-only, in every building, ADR 0020 revised). Lists of dated rows (headcounts, vacancies, occupancy) are cut to the visible days. Searching by phone or email is for users who see contact details.
- Every endpoint declares a policy (API-08), checked by an architecture test. There is no fallback policy, because it would also apply to static files and turn unknown API routes into 401 instead of 404. Failures are RFC 9457 problems: 401 `access.unauthenticated`, 403 `access.forbidden_role` or `access.totp_enrolment_required`.
- Objects are always loaded through scoped queries; an object outside the scope returns 404, not 403, to avoid revealing existence.
- Integration tests cover each endpoint for each role (allow and deny).

## Input and output

- Contracts validated at the API boundary; domain re-checks invariants.
- No raw SQL built from strings.
- Blazor encodes output by default; no `MarkupString` from user input.
- Content Security Policy without external sources: `default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self'; img-src 'self' data: blob:; connect-src 'self'; frame-ancestors 'none'`; plus HSTS, `X-Content-Type-Options`, `Referrer-Policy: same-origin` (set in nginx and the app).
- Regular expressions run with a 100 ms timeout.
- A building whose subscription is unpaid past the grace days is read-only for its members in the building scope middleware, before authorization: every POST answers 402 `billing.subscription_inactive` unless its endpoint is marked as allowed when unpaid (the manager's subscription claims and tickets, later the export; R-0026 FR-8). Subscription money is recorded in the `Billing` schema only, never in a building's ledger (FR-9).
- Tickets and feedback (R-0024 NFR-1) are stored as plain text and shown escaped; a feedback page is a path of this site only, never a link elsewhere. Notices to the platform bot and by email carry the ticket number and category, never text a user wrote, so user input cannot steer the bot's formatting. The administrator reads tickets of every building at the ticket desk (`platform/tickets`) and acts on a building only through a typed ticket's action, audited in the building's chain; inside a building the administrator stays read-only.

## Files

- An upload is read up to 5 MB (nginx 6 MB body limit, app 5 MB); a record takes files up to 512 KB, or up to its building's own limit (100 KB to 5 MB, set by the administrator and audited in the building's chain); allow-list by file signature: JPEG, PNG, WebP, PDF.
- Images decoded and re-encoded with SkiaSharp (removes metadata and malformed payloads), one at a time and at most 25 megapixels, checked before decoding, so a small file cannot exhaust the memory; PDFs stored as-is and always served as attachments.
- Random storage keys (256 bits); original names kept only as metadata, without path, control characters or direction marks, and with the real type's extension.
- An upload belongs to its uploader alone until a record takes it, in the record's own transaction; at most 20 such uploads per user, deleted after 24 hours. A record takes only uploads of the user who saves it.
- Served only after checking access to the owning record: `GET buildings/{route}/files/{id}` for a building's records, `GET files/{id}` outside a building (the own upload, the own feedback, everything for the administrator). Anyone else gets the same 404 as for a file that does not exist. `X-Content-Type-Options: nosniff`, `Cache-Control: private, no-store`. The browser never gets an address of the storage itself.
- Decision files (minutes, signature sheets) hold neighbours' names and signatures: the manager, the auditor and the administrator read them; other members get a decision's source and date only (R-0006 FR-1). The audit events of a decision leave its notes out.
- A linked file cannot be deleted: the owner's foreign key refuses it in the database (R-0017 FR-5).
- Uploads are not scanned for viruses in release 1.0 (risk K32, accepted by the owner on 2026-12-23); an optional ClamAV scan follows (R-0017 FR-6).

## Secrets and configuration

Secrets come from environment variables or Docker secrets only (on Windows shared hosting, the panel's environment variables or `appsettings.Production.json`, which in-process hosting never serves): database connection string, SMTP password, bot tokens and webhook secrets, job trigger token, S3 keys. Data protection keys persist in the database. Nothing secret in the repository; ci.sh runs a secret scan.

## Audit

Append-only `Audit.AuditEvent` with one hash chain per building and one for the platform (ADR 0020); records user, role acted as, channel (`Web`, `Telegram`, `Bale`, `System`), action, entity, changes (personal data masked where not needed: phone changes keep the last four digits), correlation ID. The hash covers the channel from the AccountsAndScopes migration on; events stored before it, in development databases only, keep their earlier hashes. Login successes and failures, role changes, exports, closes, reopenings, imports and all financial actions are audited. Audit events are kept for the life of the installation.

## Trust in the operators (ADR 0027)

The people who run the platform's infrastructure reach the database, the files and the backups directly, and they are trusted. Stored data is therefore not encrypted by the application, except the bot's secrets, and posted entries have no signed copies. The controls below protect against users and against mistakes, not against operators.

## Personal rows of the bank account (R-0029; M5)

A bank row marked personal keeps no text and no other party. The auditor sees its date, amount, direction and reason; owners and residents do not see it. Uploaded statement files are not kept.

## Bank identifiers (R-0020, R-0027)

Card numbers, account numbers and IBANs of people and providers are personal financial data. Full values are shown only to the active manager and the auditor, masked to the last four characters elsewhere (the building's own account included), never logged, and masked in audit events.

**Payment details** (R-0027; risk K28). Adding, changing, deleting or making one the default needs a current TOTP code, or an approval in the bot, each time, as does a merge that moves them. The change is audited in the building's chain and shown to the auditor for 30 days; the notice is read from the audit trail, so it cannot be edited or removed. A number that is also the manager's or a member's is marked, for the manager and the auditor. A manager's own details belong to their management term: the next manager does not get them, and a past manager sees their own masked.

**The building's bank account** (R-0029 FR-4). Adding, changing or replacing it needs a current TOTP code or an approval in the bot. The change is audited with masked numbers and the names of the changed fields, never the holders' names, and is shown to the auditor for 30 days in the same way. The numbers an expense or reimbursement was paid to are copies with the same protection, and neither they nor their digits enter the stored answers for idempotency keys.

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
