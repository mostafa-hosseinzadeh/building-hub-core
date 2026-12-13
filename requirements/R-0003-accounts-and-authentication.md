# R-0003 — User accounts and authentication

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0004, R-0019, R-0021, ADR 0013, ADR 0018

## Problem

Owners and residents should be able to see their own data and claim payments, but many will never create an account, and the system must still work for them. Privileged users handle money and need stronger login. Source: planning interview, 2026-12-11.

## Goal

Optional self-service accounts for owners and residents; strong authentication for administrators and managers.

## Functional requirements

- **FR-1:** Accounts must be optional for owners and residents; every financial operation must be possible for people without an account, performed by the manager.
- **FR-2:** The manager or administrator must be able to invite a person to create an account through a one-time invitation code.
- **FR-3:** Users must log in with phone number or username and password.
- **FR-8:** Every account must have a phone number, which is the user's main identity (also used to link messenger bots, R-0021). Email and username are optional.
- **FR-9:** The manager or administrator must be able to change a person's account phone number; the change is audited, and an administrator's or manager's phone can be changed only by an administrator.
- **FR-10:** An account may be bot-only (no password); it gains web access when the person sets a password with an invitation or reset code.
- **FR-4:** Administrator, manager, incoming manager and auditor accounts must use a TOTP authenticator app as a second factor.
- **FR-5:** Users must be able to reset a forgotten password by email when SMTP is configured, or with a one-time reset code issued by a manager or administrator.
- **FR-6:** Users must be able to change their password, display language, currency unit (IRR or IRT), digit style and calendar preference; each display preference may be left to the building default (digit style: R-0018 FR-3, ADR 0019).
- **FR-7:** Sensitive operations (export, fiscal-year close, forced handover) must require re-entering the TOTP code.

## Acceptance criteria

- **AC-1 (FR-4):** Given a user with the manager role and no TOTP set up, when they log in, then they must enrol TOTP before reaching any other page.
- **AC-2 (FR-5):** Given SMTP is not configured, when a user opens "forgot password", then the page explains that a manager or administrator can issue a reset code.
- **AC-3 (FR-5, error):** Given a reset code older than 24 hours, when it is used, then it is refused with `access.reset_code_expired`.
- **AC-4 (FR-3, security):** Given 5 failed logins in 15 minutes for one account, when another attempt is made, then the account is locked for 15 minutes and the event is audited.

## Non-functional requirements

- **NFR-1 (security):** ASVS 5.0 level 2 authentication and session requirements (V6, V7), verified by checklist per release.

## Constraints

- SMS-based login or OTP is out of scope (commercial product).

## Assumptions

- Phone numbers are stored in international form (`+98…`) and are unique per account.

## Out of scope

- Social login, single sign-on, passkeys (may be added later).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-12 | FR-8 to FR-10: phone required as main identity; manager can change it; bot-only accounts | Messenger bots (R-0021) and easy moves between messengers | Project owner, 2026-12-12 |
