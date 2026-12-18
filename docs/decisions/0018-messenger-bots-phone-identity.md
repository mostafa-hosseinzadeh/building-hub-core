# 0018 — Messenger bots through provider adapters, with the phone number as identity

- **Status:** accepted
- **Date:** 2026-12-12
- **Deciders:** Project owner
- **Requirements:** R-0021, R-0003, R-0019
- **Confirmed by:** the M1T step T.3b spike (2026-12-18, `docs/plan/spikes/m1t-3b-bale-bot.md`): Bale's Bot API is Telegram-shaped; it documents no webhook secret header, so Bale's webhook secret is the path segment; shared numbers arrive without `+`; Bale reads all text as Markdown that a backslash does not escape.
- **Amended by:** ADR 0021 (revised 2026-12-14): one platform bot on Bale at the start, Telegram later; accounts are created only by verifying one's own contact in the bot, not by the manager; managers no longer change verified numbers or create bot-only accounts; a verified number shared by another messenger account moves to it.

## Context

The owner wants Telegram and Bale bots, either, both or neither, that can do most of what the site does, and wants more messengers possible later. People must be identified safely in a chat. Handles (`@name`) are optional, chosen and changed by their holder, and a bot cannot message anyone who has not started it. A phone number is what every messenger in Iran verifies, and what the owner chose as the user's main identity, so that moving to another messenger needs no work from the manager.

## Options considered

Identity:

1. **Handles entered by the manager** — Rejected: not verified, changeable, often missing.
2. **One-time link codes from the site only** — Good: strong. Bad: people without a web account cannot link.
3. **Phone number shared through the messenger's contact button, matched to the account phone; link codes as fallback** — Good: verified by the messenger, works for people without a web account, works the same in any messenger. Bad: only as strong as the messenger's SIM check, so privileged roles add TOTP.

Client:

1. **A Telegram library** — Bad: a new dependency that does not promise Bale support.
2. **Own thin client over `HttpClient` for the Telegram Bot API shape, used for Telegram and Bale with different base URLs** — Good: no dependency, one code path. Bad: we maintain the few methods we use.

Update delivery: webhooks (work on shared hosting, wake the application) or long polling (needs an always-running process; useful in development or when inbound requests cannot reach the server).

## Decision

- **Identity (owner's choice):** the account phone number, in international form, is the main identity and is required for every account. The manager creates bot-only accounts (no password, no email) from a phone number. Linking is by the messenger's own-contact share matched to the account phone; a link code is the fallback for messengers without contact sharing. Privileged roles also enter a TOTP code to link, and again for financial actions when the last code is older than the step-up period, which the administrator sets (0–60 minutes, default 15; owner's choice). A link remembers the phone it was verified with; when the manager changes the phone, links with the old number are suspended until the user shares the new one. Handles are kept only as hints the manager can edit and as a snapshot from the messenger; they never identify anyone.
- **Provider-neutral core:** a `Messaging` feature in Application holds conversation flows (commands, menus, step-by-step forms with state in the database), notification preferences and the outbox. Flows call the same use cases as the API, with the same authorization, data scopes and idempotency (keys from the provider's update or button-press ID). Text comes from the resource files.
- **Adapters:** a port `IMessengerChannel` (receive and parse updates, send text, buttons, contact requests, photos and documents, download files, set the webhook) with declared capabilities, so flows fall back (for example, numbered replies when buttons are missing). Infrastructure has one Telegram-shaped Bot API client registered twice, as `Telegram` and `Bale`, each with its own token, base URL, proxy and quirks. A future messenger is a new adapter and settings section.
- **Delivery:** webhook by default at `POST /api/buildinghub/v1/messengers/{provider}/updates`, checked by a per-provider secret (header where the provider supports it, otherwise a secret path segment); long polling allowed only for the container profile. Updates are de-duplicated by provider and update ID. Answers are sent within the request when quick; slow work goes to jobs. Outgoing notifications go through `Messaging.OutboundMessage`, sent after commit and retried by a job, within each provider's rate limits.
- **Alerts:** the operations alerts channel uses the same adapters, so it can be Telegram or Bale.
- **Audit:** audit events record the channel (`Web`, `Telegram`, `Bale`, later others); the column is added in M1 step 1.4, before any production data, and is part of the hash.

## Consequences

People without a web account get full self-service through a bot. A SIM swap or a recycled number would give access to an owner's or resident's data, so the manager must keep phone numbers current, privileged roles need TOTP, and every link and unlink is audited and shown to the user on the site. Personal financial data appears in chats held by the messenger operator; bots answer only in private chats, never show phone numbers, and each user chooses which messengers get notifications. The Bale details (webhook secret header, deep links, contact sharing, file limits) are checked in the M4B spike before the client is written.
