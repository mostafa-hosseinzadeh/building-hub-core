# R-0003 — User accounts and authentication

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0004, R-0019, ADR 0013

## Problem

Owners and residents should be able to see their own data and claim payments, but many will never create an account, and the system must still work for them. Privileged users handle money and need stronger login. Source: planning interview, 2026-12-11.

## Goal

Optional self-service accounts for owners and residents; strong authentication for administrators and managers.

## Functional requirements

- **FR-1:** Accounts must be optional for owners and residents; every financial operation must be possible for people without an account, performed by the manager.
- **FR-2:** The manager or administrator must be able to invite a person to create an account through a one-time invitation code.
- **FR-3:** Users must log in with phone number or username and password.
- **FR-4:** Administrator, manager, incoming manager and auditor accounts must use a TOTP authenticator app as a second factor.
- **FR-5:** Users must be able to reset a forgotten password by email when SMTP is configured, or with a one-time reset code issued by a manager or administrator.
- **FR-6:** Users must be able to change their password, display language, currency unit (IRR or IRT), digit style and calendar preference.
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

- Phone numbers are unique per account when used as login.

## Out of scope

- Social login, single sign-on, passkeys (may be added later).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
