# 0021 — Building people, verified persons, building memberships and phone-number changes

- **Status:** accepted (2026-12-14), revised and accepted 2026-12-14 after the M1T prototype review
- **Date:** 2026-12-14
- **Deciders:** Project owner
- **Requirements:** R-0023, R-0027, R-0002, R-0003 (FR-2, FR-5, FR-8 to FR-10), R-0004, R-0020, R-0021
- **Amends:** ADR 0018 (phone as identity, bot-only accounts), R-0003 FR-2 and FR-9

## Context

The first version of this decision (2026-12-14) made every natural person a central record identified by mobile number, shared by all buildings. Any manager could create or edit it. That needed rules for who may change a shared name or number, and administrator tickets for numbers that changed hands, because the system sends no SMS and could not tell who holds a number.

At the prototype review (2026-12-14), the owner changed the model:

- a person a manager adds is kept **in that building**, with a mobile number that is **not verified**; the manager edits the name and number freely;
- a person becomes a **central (verified) person** only by verifying their own mobile through the platform's **messenger bot**. On first sign-in, a user is asked to connect to the bot to verify;
- the platform starts with **one bot**. Verification gives the user access to the bot and the web app, and shows them their buildings;
- the manager gets **bot links** to send to people;
- people **without a mobile** stay as tenure holders in the building, with no account and no central person;
- names are stored in the building, and the manager may edit them **until the person is linked** through verification;
- a user may **decline** a building; the manager may invite them again. Until the person accepts, the apartment owner is an unverified person of the building, which the manager edits;
- when a manager enters a mobile that a verified person holds, the manager sees that person's name (as in the first version), with a lookup limit of **60 a day**, which the administrator may change.

The messenger itself verifies the number: a contact shared through the bot's contact button belongs to the messenger account that sends it (ADR 0018). This is the proof of holding the number that the first version lacked.

Faults to guard against:

| # | Fault | Effect |
| --- | --- | --- |
| 1 | A manager changes a person's mobile to a number they control and gains access to that person's account | Account takeover, including roles in other buildings |
| 2 | Building A edits a person also known to building B | B's records change without B's or the person's consent |
| 3 | A recycled number: the new holder verifies it and is shown an invitation meant for the old holder | The new holder reaches the old holder's data in that building |
| 4 | Entering a mobile shows the name of the verified person who holds it | Anyone with manager rights can learn the name behind a number (limited enumeration) |
| 5 | A verified person's number moves to someone else in the messenger | The old holder's account follows the number to a stranger |
| 6 | The old holder keeps sessions and bot links after the number moved | The previous holder keeps access they should not have, or the new one gains it |
| 7 | Two managers record different details for the same person | Last write wins on a shared record |
| 8 | A person removed from a building keeps a session in it | Access after removal |
| 9 | The messenger cannot be reached from the server, or a person has no messenger account | Nobody new can get access |

## Options considered

1. **Shared central people that managers create and edit** (the first version) — Bad: needed edit rights on shared records (faults 1, 2, 7), name disclosure for every reuse, and administrator tickets for every number that changed hands.
2. **Building-owned people; a central person only through the holder's own verification in the bot; a building links to it only when the person accepts** — Good: managers never touch a shared record; proof of the number comes from the messenger; a moved number is detected by the messenger account that shares it. Bad: access depends on the bot (fault 9), and a person's details are typed again in each building until they accept.
3. **Verify every number by SMS** — Rejected: SMS is out of scope (paid notifications).

## Decision

Option 2.

1. **Records.**
   - `People.BuildingParty` (tenant-owned) is a building's own record of a person or company, with a kind:
     - **Real** (a natural person, حقیقی): first name, last name, optional mobile (not verified), optional national code (validated; not unique across the building's records, but a duplicate is warned about).
     - **Legal** (a company or organisation, حقوقی): name, optional national ID; duplicates accepted.

     It also carries the building's notes, contact details, bank identifiers (R-0020), payment details (R-0027) and service categories (R-0027). Tenures, co-owners, headcounts and expenses all point to it, so history stays with the building whatever happens to a person. A Real record may be **linked** to one verified person (`PersonId`); the link is set only when that person accepts (point 4).
   - `Identity.Person` (central, no `TenantId`) is a **verified person**: verified mobile (unique), first and last name, optional national code (unique when given), and the messenger account that verified the mobile. It exists only through verification (point 2).
   - `Access.UserAccount` holds credentials: password, TOTP, optional email and user name. It belongs to one verified person, whose name and mobile are the account's person data. The administrator created by the installation wizard (R-0023 FR-1) or `--create-admin` gets an account with an unverified mobile, and verifies it like everyone else once the bot is set up.
   - `Tenancy.Membership (TenantId, UserId, Status)` gives an account access to a building: `Invited`, `Active`, `Declined` or `Removed`. Roles in the building come from the linked record's tenures and from role assignments (ADR 0020).
2. **Verification through the platform bot.**
   - The platform has one bot at the start, on **Bale** (owner's decision, 2026-12-14); Telegram may follow in M4B. It is set up by the administrator (token, user name, webhook); the full bot features remain in M4B (R-0021).
   - A person opens the bot from a link (sent by the manager, shown on the site, or found by name) and shares their own contact with the contact button. A contact that is not the sender's own is refused (R-0021 AC-2).
   - If no verified person holds the number, a verified person and an account are created. The bot asks for the first and last name, prefilled from the building records that hold the number, when there is exactly one such name. The bot then offers a one-time sign-in link for the web app (valid 15 minutes), where the person may set a password and, if they wish, an email.
   - A web account that is not verified yet (the first administrator; accounts from M1) is asked at sign-in to verify through the bot before it sees any building. Privileged roles also enter a TOTP code in the bot (ADR 0018).
   - **Fallback (fault 9):** the administrator may verify a person's mobile by hand, on a ticket, after checking it outside the system (for example in person or by a call to that number). This is audited as a manual verification.
3. **Adding a person in a building.** The manager enters the name, and the mobile if known.
   - **If a verified person holds that mobile**, the manager sees that person's name, not the national code, buildings, roles or contacts (fault 4, accepted). Lookups are by exact number only, never by name; each one is audited; each manager may make 60 a day, a limit the administrator changes in the platform settings (`tenancy.lookup_limit`). The manager chooses "this person", which prefills the name, or "not this person", which records the person without the mobile and tells the manager to check the number.
   - **Otherwise** the record is created with the number unverified.
   - **People without a mobile** stay records of the building: they hold tenures but get no invitation, account or verified person.
4. **Invitations and linking.**
   - An unlinked Real record with a mobile and a role in the building (owner, resident, manager, auditor; or a manager named by the administrator) is an **invitation** to whoever verifies that mobile. The manager sends the person the bot link; the link carries only the building's route as a greeting hint, never anything that identifies or authorizes.
   - After verifying, the person sees their invitations in the bot and on the site, each with the building, the role and **the name the building recorded**, and accepts or declines each one.
   - **Accepting** links the record to the verified person and makes the membership `Active`. If the recorded name and the verified name differ after Persian letter normalisation (ی/ي, ک/ك, spaces and half-spaces), access waits for the manager's confirmation, and the manager sees both names (fault 3).
   - **Declining** keeps the record unlinked and editable by the manager. The membership becomes `Declined`, and the manager may invite again, which shows the invitation once more.
   - Invitations stay open until accepted, declined or withdrawn; they are not shown to anyone who has not verified the number.
5. **Who may change what.**
   - **Unlinked records:** the building's manager changes the name, mobile and national code freely; it is the building's own data (faults 2 and 7 cannot occur).
   - **Linked records:** the building shows the verified person's name and mobile, and the manager cannot change them. The verified person changes their own name on the site or in the bot (R-0021 FR-14), and their mobile only by verifying the new number in the bot; the administrator may correct a name on a ticket. Each change is audited and shown to the linked buildings for 30 days as a "name changed" notice (fault 1 cannot occur: no manager edits a verified record).
   - The building keeps its own last copy of the name, so the record still reads correctly if it is unlinked later.
6. **"This number no longer belongs to this person"** is a building action on a linked or unlinked record:
   - a link and the membership are removed at once (fault 8); the record keeps its history and tenures;
   - the manager enters the new number, and the record becomes an invitation for that number.
7. **A number that moved in the messenger** (faults 5 and 6). When a contact with a verified number is shared by a messenger account other than the one that verified it, the messenger has given the number to someone else:
   - the number moves to the new sharer, who becomes a new verified person with no links;
   - the old person keeps their account, links and memberships, but their mobile becomes unverified, their sessions and bot links end, and their pending sign-in and reset links are revoked; they sign in with password or email and verify their new number;
   - the old person's buildings see "mobile no longer verified" on the link;
   - invitations already accepted by the old person are not offered to the new holder.

   A change of number inside the same messenger account (the messenger's own "change number") updates the verified mobile.
8. **Password reset** is done in the bot (a one-time link sent to the verified person's chat), or by email if the account has one. Managers no longer issue invitation codes or reset codes, and no longer create accounts (R-0003 FR-2, R-0021 FR-3 superseded). The administrator resets privileged accounts on a ticket.
9. **Merging duplicates.**
   - A manager merges duplicate records of their own building, Real or Legal; tenures and links move to the survivor, audited.
   - The administrator merges two verified persons (for example after a move to a new messenger account) after the person proves both in one session; links and memberships move to the survivor, audited in every chain involved.
10. **Notice and audit.** Every lookup, invitation, acceptance, decline, confirmation, verification, number move, identity edit, reset and merge is audited in the tenant's chain and in the platform chain. The person is told in the bot and at the next sign-in. A manager sees only their own building's side.
11. **Sessions.** Authorization checks the active membership on every request, and a membership or verification change updates the security stamp, so removal takes effect at once.

## Consequences

Easy:

- no manager action can change a verified person, take over an account or change another building's records;
- each building keeps complete, editable records of everyone, with or without a mobile, and of past owners;
- proof of holding a number comes from the messenger, and a number that moved is detected without a ticket;
- no codes are passed on by hand.

Harder:

- the bot is needed for anyone to get access: its basic part (contact-share verification, invitations, sign-in and reset links) moves from M4B into M1T, with the spike for the chosen messenger (risk K31);
- a person's details are typed again in every building until they accept;
- entering a mobile shows the verified name behind it (accepted, limited and audited);
- the M1 `People.Person` model is replaced in step T.3 without converting its data (nothing is deployed before 1.0, owner's decision 2026-12-14); M1 accounts verify on their next sign-in;
- R-0002, R-0003 FR-2, FR-5 and FR-9, R-0020, R-0021 FR-3 and FR-4, and ADR 0018 change wording accordingly.

Accounts stay optional (R-0003 FR-1): a building record without an account works as before.

## Revision history

| Date | Change | Agreed by |
| --- | --- | --- |
| 2026-12-14 | Accepted: shared Real parties keyed by mobile | Project owner |
| 2026-12-14 | Names on the shared party, editable by the administrator, the creating building's manager and the person in the bot | Project owner |
| 2026-12-14 | Revised after the prototype review: people kept per building and unverified; central verified persons only through the platform bot; linking on acceptance; lookup limit 60, set by the administrator | Owner's decisions |
| 2026-12-14 | Bale for the platform bot; name-mismatch confirmation, number move in the messenger, manual verification, no manager codes and the single bot link accepted | Project owner |
| 2026-12-14 | No conversion of M1 people (no data migration before 1.0); the merge of verified persons comes with the bot (T.3b) | Owner's decisions at the start of step T.3 |
| 2026-12-15 | Until the bot exists, the administrator's manual verification creates the verified person and an account without a password, opened with the administrator's reset code; auditors are assigned to a building's records and reach whoever accepts; every user but the administrator needs an active membership; the administrator's account phone change is removed. An acceptance under another name is kept on the record (`PendingPersonId`) until the manager confirms it or releases the number | Owner's decisions at the start of step T.3a |
| 2026-12-18 | The merge of verified persons and TOTP in the bot move to step T.3c; the bot's token and proxy are stored encrypted in the platform settings. With the bot (T.3b): after a number move the old account keeps its phone unverified and phone numbers are unique among verified accounts; a signed-in unverified account opens the bot with a one-time connect link and may verify only its own number unless its number moved | Owner's decisions at the start of step T.3b; implementation |
| 2026-12-18 | Point 9: the merge starts with the old account signed in on the site, whose merge link opens the bot in the chat verified as the new person; the person confirms there and the administrator approves or refuses; the old account survives with its credentials and roles and takes the new mobile, the new person's records, memberships and messenger links move to it, and the new person and account are kept, locked; a record of a building where the old person is linked already is unlinked for the manager to merge. Point 10: the number move and the merge are audited in each building's chain too | Owner's decisions at the start of step T.3c; implementation |
