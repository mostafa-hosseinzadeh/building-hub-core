# API

Status: accepted in planning, 2026-12-11. Decision: ADR 0010.

## Routes

`/api/buildinghub/v1/{area}/{resource}[/{id}][/{action}]` (API-03). Long URL style: reads use query strings (API-01); no personal data or secrets in URLs.

Areas: `building`, `people`, `access`, `rules`, `ledger`, `charges`, `payments`, `treasury`, `bankimport`, `handover`, `reports`, `files`, `importing`, `exports`, `system`.

The data of one building is under its route (ADR 0020): `/api/buildinghub/v1/buildings/{route}/{area}/...`, for example `GET buildings/sample-tower/people/parties`. The building is resolved before authorization; a building that does not exist or that the caller holds no role in answers 404 `tenancy.building_not_found`, so routes cannot be probed. The administrator enters every building read-only; a suspended building answers its members 403 `tenancy.building_suspended`; in an archived building, and for the administrator without a role there, every POST answers 403 `tenancy.building_read_only`. An old route answers 308 to the same path under the building's current route until the administrator removes the redirect (pages answer 301; R-0023 FR-4). `GET buildings/{route}/access/session` gives the caller's roles there. Sign-in, the own account, the session (which lists the caller's buildings, those without a route included, by id), the installation wizard (`POST setup`), the manager's first route (`POST access/buildings/{id}/route`) and the platform's administration (`access/users`, `access/role-assignments`, `platform/buildings`, `platform/settings`) stay outside any building.

## Methods

Only GET and POST (API-02). GET reads; POST commands, named by action:

| Example | Purpose |
| --- | --- |
| `GET payments/claims?status=submitted&sort=createdAt&dir=desc&page=1&pageSize=50` | List claims |
| `POST payments/claims` | Submit a claim |
| `POST payments/claims/{id}/approve` | Approve (body: approvedAmount, reason, allocations) |
| `POST payments/claims/{id}/reject` | Reject (body: reason) |
| `POST charges/batches/{id}/preview` | Calculate shares (no posting) |
| `POST charges/batches/{id}/issue` | Issue |
| `POST charges/batches/{id}/reverse` | Reverse (body: reason) |
| `GET reports/statements/{tenureId}?format=png` | Statement as PNG, PDF, text or CSV |
| `POST importing/batches/{id}/validate` | Validate an import |
| `POST handover/handovers/{id}/accept` | Accept a handover |

## Session

The client reads `GET access/session` first: it says whether the user is signed in, their roles, whether TOTP enrolment is pending, whether setup is still needed, and gives the antiforgery token for the `X-CSRF` header of every POST. Login is `POST access/session/login` (user name or phone number and password), answered with `SignedIn`, `TotpRequired` (then `POST access/session/totp` with a code or a recovery code) or `TotpEnrolmentRequired` (then `POST access/account/totp/setup` and `.../enable`). The token changes with the identity, so the client reads the session again after each of these and after `POST access/session/logout`. A fresh installation is set up with `POST building/setup`. The session also carries the user's display preferences (null values follow the building) and whether "forgot password" can send email.

## Accounts

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET`/`POST access/account/preferences` | signed in | Language, currency unit, digits, calendar (R-0003 FR-6) |
| `POST access/account/password` | signed in | Change the password with the current one |
| `POST access/password/forgot` | anyone | Email a reset link; always 202, 409 `access.email_reset_unavailable` without email |
| `POST access/password/reset` | anyone | New password with the emailed link's user id and token |
| `POST access/password/redeem` | anyone | New password with an invitation or reset code |
| `GET access/users`, `GET access/users/{id}`, `POST access/users` | administrator | Accounts; a new account gets an invitation code |
| `POST access/users/{id}/invitation`, `.../reset-code`, `.../phone` | administrator; manager for accounts without a privileged role (until step T.3a) | Codes and phone changes (R-0003 FR-9) |
| `GET`/`POST access/role-assignments`, `POST access/role-assignments/{id}/end` | administrator | Administrator and auditor roles (R-0004 FR-3) |

Codes are returned once, in `IssuedCodeResponse`; they never appear in URLs.

## Building records

A building's people and companies (ADR 0021), under `buildings/{route}/people/parties`:

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET parties`, `GET parties/{id}` | members, by data scope | Records; contact details only for the manager, the auditor and one's own record |
| `POST parties`, `POST parties/{id}/update` | manager | Real (first and last name) or Legal (legal name); the answer lists other records with the same national code as a warning |
| `POST parties/{id}/merge` | manager | Merges a duplicate into `intoId`: tenures and link move, the duplicate is deleted |
| `POST parties/lookup` | manager | Whether a verified person holds one exact mobile, with their name only; daily limit, 429 `tenancy.lookup_limit` |

## Errors

RFC 9457 Problem Details (`application/problem+json`) for every error, including 404, 405, model binding and unhandled exceptions (ERR-03, API-04):

```json
{
  "type": "https://buildinghub.example/errors/payments.claim_already_reviewed",
  "title": "The claim has already been reviewed.",
  "status": 409,
  "detail": "Claim 1842 was approved at 2026-05-01T10:12:00Z.",
  "instance": "/api/buildinghub/v1/payments/claims/1842/approve",
  "code": "payments.claim_already_reviewed",
  "correlationId": "0HN8...",
  "errors": [ { "field": "approvedAmount", "code": "validation.must_be_positive" } ]
}
```

The `type` base URL is configurable. Codes are stable; the client shows localized text by code. Retryable errors use 429 or 503 with `Retry-After` (ERR-04).

## Idempotency

Financial POSTs (claims, approvals, payments, expenses, transfers, batch issue and reverse, handover accept, import commit) require `Idempotency-Key` (a UUID created by the client before the first attempt). The server claims the key atomically in `System.IdempotencyRecord`, stores the final status and body, and replays it for 24 hours; the same key with a different body returns 422 `idempotency.key_reused` (REL-01 to REL-03).

## Lists

`sort` and `dir` (`asc`, `desc`, `dsc`) (API-05); `page` (from 1) and `pageSize` (default 50, max 200); default order newest change first (DATA-02). Responses: `{ "items": [...], "page": 1, "pageSize": 50, "total": 123 }`.

## Documentation

OpenAPI document and UI only in Development (API-06). Every endpoint declares authorization policy and response types (API-08), checked by an architecture test.
