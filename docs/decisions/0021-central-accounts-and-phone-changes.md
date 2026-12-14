# 0021 — Parties, central accounts, building memberships and phone-number changes

- **Status:** accepted (2026-12-14)
- **Date:** 2026-12-14
- **Deciders:** Project owner
- **Requirements:** R-0023, R-0027, R-0002, R-0003 (FR-2, FR-5, FR-8 to FR-10), R-0004, R-0020, R-0021
- **Amends:** ADR 0018 (phone as identity), R-0003 FR-9

## Context

The owner decided (2026-12-14) that:

- user accounts live in one central table shared by all buildings;
- a person is identified by their mobile number; the national code is part of their identity but is not required;
- individuals are shared between buildings, as resident, owner, manager, auditor or service provider, with the same person data as users have;
- companies are kept per building, and managers find them by name;
- a manager cannot search people across buildings, but when adding someone whose mobile number is known, the existing record is reused;
- when a number changes hands, the manager records the person's new number, which may create a new person and account.

The system sends no SMS, so it cannot prove by itself who holds a number. Shared records written by managers of different buildings can fail in these ways:

| # | Fault | Effect |
| --- | --- | --- |
| 1 | A manager changes a shared person's mobile to a number they control, then issues a reset code | Account takeover, including the person's roles in other buildings and possibly the administrator |
| 2 | Building A edits the name, mobile or national code of a person also known in building B | B's records and the person's sign-in change without B's or the person's consent |
| 3 | A recycled number already belongs to an old person; the new holder is "added" by that number | The new holder is merged with the old person and could reach the old person's data |
| 4 | Adding by mobile shows the existing record | Anyone with manager rights can learn the name behind a number (limited enumeration) |
| 5 | The new number already belongs to another person | Two people merged, or a duplicate created silently |
| 6 | The old account keeps sessions, messenger links and reset codes after the number is reassigned | The previous holder, or the new one, keeps access they should not have |
| 7 | Two managers record different details for the same person | Last write wins on a shared record |
| 8 | A person removed from a building keeps a session in it | Access after removal |

## Options considered

1. **Managers edit shared records freely** (R-0003 FR-9 as written) — Bad: faults 1, 2, 3, 6 and 7.
2. **Shared identity, building-owned links, access only with the holder's consent, changes to shared identity only by the holder, by the only building that uses it, or by the administrator** — Good: no manager action can take over an account or change another building's records unseen. Bad: a number that changed hands sometimes needs an administrator ticket.
3. **Verify every number by SMS** — Rejected: SMS is out of scope (paid notifications).

## Decision

Option 2.

1. **Records.**
   - `Parties.Party` holds identity, with a kind:
     - **Real** (a natural person, حقیقی). Central, with no `TenantId`, identified by mobile number. It holds the first name, last name, mobile and an optional national code (validated, unique when given). The name is the user's person data: accounts show it and do not keep their own copy.
     - **Legal** (a company or organisation, حقوقی). Kept per building, with a `TenantId`. It holds the name and an optional national ID. Duplicates are accepted.
   - `Access.UserAccount` holds credentials: password, TOTP, optional email and user name. It links to one Real party, whose name and mobile are the account's person data.
   - `People.BuildingParty (TenantId, PartyId)` is the building's own link to a party. It carries the building's notes, contact details, bank identifiers (R-0020), payment details (R-0027) and service categories (R-0027). Tenures, co-owners, headcounts and expenses all point to it. History therefore stays with the building whatever happens to the shared record.
   - `Tenancy.Membership (TenantId, UserId, Status)` gives an account access to a building: `Pending`, `Active` or `Removed`. Roles per building attach to it (ADR 0020).
2. **Real parties without a mobile number.** Past owners in an import (R-0015) or people whose number is unknown can be recorded as Real parties kept in one building (`TenantId` set). When a mobile is added, the manager either links to the existing shared party with that number or makes this one shared.
3. **Adding a person by mobile reuses the existing record.** The manager enters the mobile number.
   - **If a Real party has that number**, the building links to it, and the manager sees its name and whether a national code is recorded (not the code itself). Nothing about other buildings, roles, accounts or contact details is shown. This disclosure is accepted to allow reuse (fault 4). It is limited: lookups are by exact number only, never by name; there are at most 30 a day per manager; and each one is audited.
   - **If the name the manager expected differs**, they choose "not this person" (point 6) instead of linking.
   - **If no party has the number**, a new one is created.
   - **Access is separate from linking.** Giving the person access (membership, roles) is an invitation that the account holder accepts: by signing in, by sharing their own contact in a messenger bot (ADR 0018), or with a code the manager hands over. If the person has no account, accepting creates one. Unaccepted invitations expire after 14 days.
4. **Who may change shared identity** of a Real party:
   - **First and last name** (owner's decision, 2026-12-14). Three people may change it:
     - the administrator;
     - the creator manager: the active manager of the building that first recorded the party, even when other buildings link to it;
     - the person themself, through a messenger bot linked to that mobile number. The bot sends a message to the messenger account linked to the number (linked by sharing their own contact, ADR 0018), and the person answers in that chat with the new name and confirms it. Only the holder of the number can answer there.

     Every name change is audited, with the old and new name. Other buildings linked to the party see a "name changed" notice on it for 30 days, and the person is told through their linked bots. Fault 2 is accepted for names only, limited to one building's manager, and visible to everyone affected.
   - **Mobile and national code**:
     - the holder of the linked account, after signing in (a new mobile is proven by sharing their contact in a linked bot, or through an administrator ticket);
     - the manager of a building, only while the party has no account and is linked to no other building;
     - otherwise the administrator, on a ticket.

   This settles faults 1 and 7 and keeps fault 2 to names. When a building cannot edit the shared record, it keeps its own contact details on its `BuildingParty`.
5. **Reset codes.** A manager may issue a reset code only for an account whose only active membership is in that manager's building and that holds no privileged role anywhere. Otherwise only the administrator issues it, through a ticket (fault 1).
6. **"This number no longer belongs to this person"** is a building action:
   - the building's membership of the old account is removed, with immediate effect (fault 8);
   - the building keeps its `BuildingParty`, history and tenures, marked "number lost";
   - the manager records the new number: it links to the party that holds it, or creates one (point 3), and the building's `BuildingParty` is moved to that party, with the move audited;
   - the shared record of the old number is not changed by the manager.

   If someone else now holds the old number, the manager raises a **number-release ticket**. The administrator then marks the number released on the old party and account:
   - its sessions and messenger links end, and outstanding reset codes are revoked (fault 6);
   - the number is free for a new party (faults 3 and 5);
   - the old account keeps its password and TOTP, so its holder can still sign in by user name or email and verify a new number.
7. **Merging duplicates.**
   - **Real parties:** the administrator merges two Real parties or accounts after the person proves both, or after both buildings' managers agree. Links and memberships move to the survivor, and the merge is audited in every chain involved.
   - **Legal parties:** the building's manager merges its own duplicate companies.
8. **Uniqueness.** The mobile is unique among Real parties whose number is not released (a filtered unique index). The national code is unique when given. Released numbers are kept in the audit log.
9. **Notice and audit.** Each event (linking, invitation, identity edit, release, reset, merge) is audited in the tenant's chain and in the platform chain. The person is told on their next sign-in and through linked bots. A manager sees only their own building's side.
10. **Sessions.** Authorization checks the active membership on every request, and a membership change updates the security stamp, so removal takes effect at once.

## Consequences

Easy:

- one person is one record across buildings, whether owner, resident, manager, auditor or provider;
- no manager action can take over an account or silently change another building's records;
- a recycled number is caught by the name shown on linking.

Harder:

- linking shows the name behind a mobile number (accepted, limited and audited);
- a lost number may need an administrator ticket;
- the M1 `People.Person` records become parties with building links in step T.3;
- R-0002, R-0003 FR-2, FR-5 and FR-9, R-0020 and ADR 0018 change wording accordingly.

Accounts stay optional (R-0003 FR-1): a party without an account works as before.
