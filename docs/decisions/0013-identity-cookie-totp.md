# 0013 — ASP.NET Core Identity with same-site cookies and TOTP for privileged roles

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0003, R-0004

## Context

The WebAssembly client and API share one origin. SMS is out of scope. ASVS level 2 expects multi-factor authentication for privileged users.

## Options considered

1. **Identity with an HttpOnly, Secure, SameSite=Strict cookie, antiforgery header, TOTP required for admin, manager, incoming manager and auditor** — Good: no tokens in the browser; built-in. Bad: the API is tied to the browser origin.
2. **JWT bearer tokens in the client** — Bad: tokens stored in browser storage.
3. **External identity provider** — Bad: more infrastructure.

## Decision

Option 1. Password reset by email when SMTP is configured, or by a one-time code issued by a manager or admin.

## Consequences

Owners and residents may use passwords only; privileged users cannot skip TOTP enrolment.

Added 2026-12-24, on the owner's request: a signed-in manager may confirm an action with a one-time code from their linked chat instead of the authenticator app (R-0021 FR-16). The session was opened with the authenticator app, and so was the link of the chat. Signing in never takes a code from the bot, because the bot can already replace the password there: whoever holds the phone's chat would then need nothing else.
