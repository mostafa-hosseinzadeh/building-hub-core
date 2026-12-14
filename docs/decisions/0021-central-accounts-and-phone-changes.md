# 0021 — Central accounts, building memberships and phone-number changes

- **Status:** proposed (2026-12-14)
- **Date:** 2026-12-14
- **Deciders:** Project owner
- **Requirements:** R-0023, R-0003 (FR-2, FR-5, FR-8 to FR-10), R-0004, R-0021
- **Amends:** ADR 0018 (phone as identity), R-0003 FR-9

## Context

The owner decided (2026-12-14) that accounts live in one central table shared by all buildings. A manager cannot search accounts, but may reuse an existing account when adding a person to their building. When a phone number changes hands, the manager records the person's new number, which may create a new account.

The phone number is every account's identity (ADR 0018), and the system sends no SMS, so it cannot prove by itself who holds a number. Letting managers write to a shared identity creates these faults:

| # | Fault | Effect |
| --- | --- | --- |
| 1 | A manager changes a shared account's phone to a number they control, then issues a reset code | Account takeover, including the person's roles in other buildings and possibly the administrator |
| 2 | Building A changes the phone of an account also used in building B | B's view and the person's sign-in change without B's or the person's consent |
| 3 | A recycled number already belongs to an old account; the new holder is "added" by phone | The new holder is linked to the old account and sees the old person's data in every building |
| 4 | Adding by phone answers "found" with a name | Anyone with manager rights can probe which numbers are registered and to whom (enumeration) |
| 5 | The new number already has an account of another person | Two people merged, or a duplicate account created silently |
| 6 | The old account keeps sessions, messenger links and pending reset codes after the number is reassigned | The previous holder, or the new one, keeps access they should not have |
| 7 | Two managers record different numbers for the same person | Last write wins on a shared record |
| 8 | A person removed from a building keeps a session in it | Access after removal |

## Options considered

1. **Managers edit the central account** (R-0003 FR-9 as written) — Bad: faults 1, 2, 3, 6 and 7.
2. **Building records separate from accounts, accounts linked only with the holder's consent, global changes only by the holder or the administrator** — Good: no manager action can change what another building sees or take over an account. Bad: more steps when a number changes; some cases need an administrator ticket.
3. **Verify every number by SMS** — Rejected: SMS is out of scope (paid notifications).

## Decision

Option 2.

1. **Three records.** `Access.UserAccount` is central: phone, password, TOTP, email, display name, owned by the person. `Tenancy.Membership (TenantId, UserId, Status)` links an account to a building: `Pending`, `Active` or `Removed`. `People.Person` is the building's own record, with the name and contact phone the manager keeps; it links to an account only through an active membership. Tenures and debts belong to the `Person`, never to the account (ADR 0005), so history stays when an account link changes.
2. **Managers never write to `UserAccount`.** They edit their `Person` records and their building's memberships and role assignments. R-0003 FR-9 changes accordingly.
3. **Adding by phone is an invitation, not a lookup.** The manager enters a phone number. The answer is the same whether or not an account exists: "invitation created". Nothing from the central account is shown. The person accepts in one of three ways: by signing in (on the web or in a bot) to the account that holds that number, by sharing their own contact in a messenger bot (ADR 0018), or by redeeming the invitation code the manager hands over. Only then is the membership `Active` and the account linked to the `Person`. If no account holds the number, accepting creates one. Unaccepted invitations expire after 14 days. Invitations are rate-limited per manager and audited. This settles faults 3, 4 and 5: a stranger holding a recycled number cannot accept on the old account, because accepting needs that account's password, its messenger link or a code the manager handed to the right person.
4. **"This number no longer belongs to this person"** is a building action. The manager records the new number on the `Person`, the building's membership of the old account is `Removed` (sessions in this building end at once), and an invitation goes to the new number (point 3). The old account is not touched. The manager may raise a **number-release ticket** for the administrator (R-0024).
5. **Global phone changes**:
   - **By the holder.** The person changes their own number after signing in, with their password, and TOTP if privileged. They prove the new number by sharing their contact in a linked bot. Without a bot, they use an administrator ticket.
   - **Number release by the administrator** (ticket from the person or a manager, with evidence). The number is marked released on the old account: its sessions and messenger links end, outstanding reset codes are revoked, and the number is free for a new account. The old account keeps its password and TOTP, so its holder can still sign in and verify a new number. The account loses sign-in by phone until then; sign-in by user name or email still works.
6. **Reset codes.** A manager may issue a reset code only for an account whose only active membership is in that manager's building, and that holds no privileged role anywhere. In every other case only the administrator issues it, through a ticket. This settles fault 1.
7. **Merging duplicates.** The administrator can merge two accounts after the person proves both (signs in to both in one session). Memberships and links move to the survivor, the other account is closed, and the merge is audited in both chains.
8. **Uniqueness.** The phone is unique among accounts whose number is not released (a filtered unique index). Released numbers are kept in the audit log, not in the account.
9. **Notice and audit.** Membership, invitation, release, reset and merge events are audited in the tenant's chain and the platform chain. The person is told on their next sign-in and through linked bots. A manager sees only their own building's side.
10. **Sessions.** Authorization checks the active membership on every request: the tenant context reads it through a short-lived per-request lookup, and a membership change updates the security stamp. Removal therefore takes effect at once, which settles fault 8.

## Consequences

Easy: no manager action can affect another building or take over an account; a recycled number cannot open the old person's data. Harder: a lost number without a linked bot needs an administrator ticket; duplicates are possible and need the merge tool; R-0003 FR-2, FR-5 and FR-9 and ADR 0018 change. Accounts stay optional for owners and residents (R-0003 FR-1): a `Person` without an account works as before.
