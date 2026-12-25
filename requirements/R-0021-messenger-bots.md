# R-0021 — Messenger bots (Telegram and Bale)

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0003, R-0004, R-0010, R-0012, R-0013, R-0014, R-0019, ADR 0018

## Problem

Many owners, residents and managers use Telegram or Bale every day but rarely open a web app. Checking a balance, sending a payment receipt or approving a claim takes too many steps on the site, and people without an account cannot do it at all. Source: owner's request, 2026-12-12.

## Goal

Managers and users can do most everyday work through a Telegram bot, a Bale bot, both or neither, with the same permissions and data scopes as the site. More messengers can be added later without changing the use cases.

## Functional requirements

- **FR-1:** The administrator must be able to enable the Telegram bot, the Bale bot, both or neither, each with its own token and settings. With neither enabled, no bot endpoint answers and no bot screen is shown. Release 1.0 offers the Bale bot only; the Telegram bot comes after it.
- **FR-2:** A person's phone number is the identity that links them to a messenger. A user must be able to link a messenger account by sharing their own phone number with the bot (the messenger's contact button); the bot must link it to the user account with that phone number. A contact that belongs to someone other than the sender must be refused.
- **FR-3:** *Superseded by ADR 0021 (revised 2026-12-14):* accounts are created only when a person verifies their own mobile in the bot (R-0023 FR-11); the manager sends the bot link instead of creating accounts or issuing codes. A verified person may use the bot alone, or open the web app with a one-time sign-in link from the bot.
- **FR-4:** Where a messenger cannot share contacts, a user must be able to link with a one-time link code, issued on the site to the signed-in user or by a manager for a person. Codes are single use and expire after 15 minutes.
- **FR-5:** Administrators, managers, incoming managers and auditors must also enter a current TOTP code in the bot to finish linking. Financial actions in the bot must ask again for a TOTP code when the last one is older than the step-up period. The administrator sets the step-up period in the building settings: 0 (ask for every financial action) to 60 minutes, default 15; changes are audited.
- **FR-6:** *Revised by ADR 0021 (2026-12-14):* the manager changes phone numbers only on the building's unlinked records and cannot change a verified person's number. The person changes their verified number by sharing the new contact in the bot; a number shared by another messenger account moves to it (R-0023 FR-12). The manager may revoke a messenger link only by ending the person's membership in the building.
- **FR-7:** A user must see their linked messengers on the site and be able to revoke any of them.
- **FR-8:** Owners and residents must be able, in the bot, to: see balance and open debts per apartment; submit a payment claim with a receipt photo, PDF or text; follow their claims; see active building rules and building totals; get their statement (as an image and PDF once R-0014 is built); and change language and notification choices.
- **FR-9:** The active manager must be able, in the bot, to: list pending claims and approve, approve with a corrected amount or reject them (oldest debts first; custom splits open the site); record expenses with an optional receipt, cash receipts and other income; forward a bank SMS text to be parsed and confirmed (once R-0013 is built); and see fund balances and the unpaid list.
- **FR-10:** Auditors and past managers must be able to use the bot read-only within their data scope (R-0004).
- **FR-11:** The bots must send notifications to linked users who have not turned them off: charges issued, claim approved, corrected or rejected (to the claimant), and new claims (to the active manager). Each user chooses which linked messengers receive them.
- **FR-12:** Setup, chart of accounts, rule editing, user and role management, TOTP enrolment, bank statement file import, historical import, export, handover and fiscal-year close or reopen are done only on the site; the bot links to the page.
- **FR-13:** Operations alerts (R-0019 FR-3) must be able to go to a Telegram or Bale channel through the same bot connection.
- **FR-14:** A verified person must be able to change their own first and last name in the bot (and on the site). When asked to (by the person in the bot, or by the manager or administrator inviting a correction), the bot sends a message to the person's chat; the person answers with the new name and confirms it. The change goes to the verified person (ADR 0021), is audited, and is shown to the linked buildings for 30 days.
- **FR-15:** The verification part of the bot comes first, in milestone M1T (ADR 0021 point 2): one platform bot on Bale (owner's decision, 2026-12-14); contact-share verification (FR-2); listing, accepting and declining building invitations; one-time sign-in links to the web app (15 minutes); password reset links. The other features stay in M4B.
- **FR-16:** When the site needs a second factor, to sign in or to confirm an action, every user must be able to have an approval request sent to their linked chat and approve or reject it there with a button (R-0003 FR-11). The page then continues by itself. The bot sends no codes; the authenticator app remains the other way. The request names the action, the building and the time, and for a sign-in the kind of device. It is valid once, for that sign-in or action of that browser session only, for five minutes, and a new one replaces it. At sign-in the page shows a number that the user picks among three in the chat, so that a request somebody else caused is not approved by habit. A rejection ends the sign-in or action and counts as a failed sign-in (R-0003 AC-4), as does a wrong number. Requests are limited in number, and each request and answer is audited. Linking a chat and financial actions in the bot itself (FR-5) keep the authenticator code, because a tap in the same chat proves nothing there.

## Acceptance criteria

Release 1.0 proves AC-4 with a Bale account, and AC-6 with Bale disabled; both are proven with Telegram when it is added.

- **AC-1 (FR-2):** Given a resident whose account phone is +989121234567, when they share that contact in the Bale bot, then the Bale account is linked and the bot shows their apartments.
- **AC-2 (FR-2, security):** Given a user shares a contact card whose messenger user ID differs from the sender's, then linking is refused with `messaging.contact_not_own`.
- **AC-3 (FR-5, security):** Given a step-up period of 15 minutes and a manager whose last TOTP entry in the bot was 20 minutes ago, when they approve a claim, then the bot asks for a TOTP code before approving.
- **AC-8 (FR-5, security):** Given the administrator sets the step-up period to 0, when a manager approves two claims in a row, then the bot asks for a TOTP code before each one, and the setting change is in the audit log.
- **AC-9 (FR-5, error):** Given the administrator enters 61 minutes, then the setting is refused with `messaging.step_up_period_out_of_range`.
- **AC-4 (FR-6):** Given a linked Telegram account, when the manager changes the person's phone number, then the next message from that account gets a request to share the new number, and no data is shown until it matches.
- **AC-5 (FR-9, idempotency):** Given the manager taps "Approve" twice on the same claim, then exactly one payment and one journal entry are created.
- **AC-6 (FR-1):** Given only Telegram is enabled, when Bale sends an update to the Bale endpoint, then it returns 404 and nothing is processed.
- **AC-7 (FR-4):** Given a link code older than 15 minutes, when it is sent to the bot, then it is refused with `messaging.link_code_expired`.
- **AC-10 (FR-16):** Given a manager with a linked chat who closes a fiscal year on the site, when they approve the request in the bot within five minutes, then the year is closed without a code; when they reject it, then the year stays open and the page says so.
- **AC-11 (FR-16, security):** Given an approved request for a change of the bank account, when its approval is used to close a fiscal year, to sign in, from another session or a second time, then it is refused.
- **AC-12 (FR-16):** Given a user without a linked chat, when the site asks for a second factor, then only the authenticator app is offered.
- **AC-13 (FR-16):** Given an auditor who entered their password on the site, when they pick the number shown on the page in the bot within five minutes, then they are signed in; with another number they are not.
- **AC-14 (FR-16, security):** Given a manager who opened a sign-in link from the bot, when the site asks for the second factor, then only the authenticator app is offered.

## Non-functional requirements

- **NFR-1 (security):** Bot updates are accepted only with the per-provider secret; every bot action goes through the same use cases, authorization and data scopes as the API, and is audited with its channel.
- **NFR-2 (privacy):** Bots answer only in private chats with linked users; messages in groups are ignored except the configured alerts channel. Phone numbers are never shown in chats.
- **NFR-3 (performance):** A bot answers a command within 3 seconds (95th percentile) under the R-0019 NFR-2 load.
- **NFR-4 (extensibility):** Adding a messenger means adding one adapter and its settings; conversation flows and use cases do not change.

## Constraints

- Bots cannot message someone who has not started the bot first, and handles are optional and can be changed by their holder, so handles are never used to identify anyone.
- Telegram may be filtered where the server runs (risk K10); Bale may not be reachable from servers outside Iran. Each provider has an optional proxy, off by default.

## Assumptions

- Bale's bot API follows Telegram's Bot API closely enough that one client serves both; the M4B spike checks this.

## Out of scope

- SMS, paid notifications, group bots, inline mode, payments inside the messenger.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-12 | Created as draft | Owner's request: Telegram and Bale bots, phone as main identity | — |
| 2026-12-12 | FR-5: step-up period set by the administrator (0–60 minutes, default 15); AC-8, AC-9; status agreed | Owner's review | Project owner, 2026-12-12 |
| 2026-12-14 | FR-14: name change by the person in the bot | Owner's decision (parties, ADR 0021) | Project owner, 2026-12-14 |
| 2026-12-14 | FR-3 superseded, FR-6 and FR-14 revised, FR-15 added: verification through one platform bot first, in M1T | Owner's prototype review (ADR 0021 revision); Bale first | Project owner, 2026-12-14 |
| 2026-12-23 | FR-1: Bale only in release 1.0, Telegram after it | Owner: postpone what release 1.0 does not need | Project owner, 2026-12-23 |
| 2026-12-24 | FR-16, AC-10 to AC-14: approve or reject sign-ins and actions in the bot, for every user | Owner's requests | Project owner, 2026-12-24; items marked [Proposed] on review |
| 2026-12-24 | Items marked [Proposed] accepted; marks removed | Merge of PR #44 | Project owner, 2026-12-24 |
| 2026-12-25 | With step 3.5b, choices for the owner's review: (1) at most five requests per user in 15 minutes; (2) an answer given in the last moment can be used for one minute more; (3) an approval is used up when it is checked, so an action refused for another reason afterwards needs a new one; (4) a rejected sign-in starts again from the password, for a code too; (5) after a password reset through the bot, approval at sign-in returns once the app was used; (6) requests are written in Persian, like the bot's other notices; (7) the kind of device is what the browser says of itself, a hint only | Implementation of step 3.5b | Proposed; accepted with the merge of the step's pull request |
