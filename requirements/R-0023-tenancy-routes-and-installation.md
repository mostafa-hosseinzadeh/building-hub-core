# R-0023 — Buildings as tenants, building routes and the installation wizard

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0001, R-0003, R-0004, R-0024, R-0026, ADR 0020, ADR 0021

## Problem

One installation must serve many buildings from day one, and its users must be shared between buildings, without any building seeing another's data. Source: owner's decision, 2026-12-14.

## Goal

The administrator runs the installation. Users who verify their mobile create their buildings and manage them. Each manager sets up their building, people and tenures under their own route. A person uses one account in every building they belong to.

## Functional requirements

- **FR-1:** When the installation wizard is enabled and no administrator exists, opening the site must show a wizard that creates the first account as administrator. It is enabled by `Setup:WizardEnabled`, `true` by default, and switches itself off for good once an administrator exists. It asks for no setup code (owner's decision, 2026-12-14): the operator finishes it right after deploying, or sets `Setup:WizardEnabled=false` and creates the administrator with the server command `--create-admin` instead.
- **FR-2:** A user who has verified their mobile through the platform bot (FR-11) must be able to create a building (tenant) on the site and becomes its manager; the building starts with the trial of R-0026. A user creates at most as many buildings as the administrator allows: a platform limit (default 3), or the account's own limit. A user who has not verified is asked to verify first. The administrator does not create buildings, so the platform needs at least one bot configured before any building exists (owner's decision, 2026-12-14). The manager then sets the route and enters the building's details, apartments, people and tenures (R-0001, R-0002).
- **FR-3:** Each building must have a unique route (`/{route}/...` in the client). The manager sets it once, when first setting up the building; until then the building has no route and is reached only by its manager's setup.
  - A route is 3 to 40 characters: Latin lower-case letters, digits and hyphens, starting with a letter.
  - Reserved words are refused: `api`, `admin`, `setup`, `login`, `account`, `help`, `docs`, `health`, `_framework`, `assets`.
  - Uniqueness ignores case.
- **FR-4:** Only the administrator may change a route, on a ticket from the building's manager (R-0024). The old route must keep redirecting (HTTP 301 for pages, 308 for API calls) to the new one until the administrator removes the redirect. An old route is never given to another building while it redirects.
- **FR-5:** All data of a building must be visible only to that building's members, within their roles (R-0004), and, read-only, to the administrator, who may read every building but changes nothing in it apart from its route, status and lifecycle (owner's decision, 2026-12-14).
- **FR-6:** People are the building's own records (ADR 0021): a manager records a person with a name and an optional mobile, which is not verified, and edits them freely while the record is unlinked. A verified person exists only after the holder verifies the mobile through the platform bot (FR-11). A manager must not be able to search or list people outside their building. When the entered mobile is held by a verified person, the manager sees that person's name only, and chooses "this person" or "not this person"; each manager may make 60 such lookups a day, a limit the administrator changes. People without a mobile stay records of the building and get no invitation or account.
- **FR-7:** An unlinked record with a mobile and a role in the building is an invitation to whoever verifies that mobile. The manager must be able to get the bot link to send to the person. After verifying, the person accepts or declines each invitation; accepting links the record to the verified person, and when the recorded and verified names differ, access waits for the manager's confirmation. A declined invitation leaves the record unlinked and editable, and the manager may invite again. The manager must be able to record that a number no longer belongs to the person: the link and membership end at once, and the record becomes an invitation for the new number.
- **FR-8:** A user with memberships in several buildings must be able to choose the building after signing in, and to switch between buildings; each building's page shows its name and route.
- **FR-9b:** A person's name is stored in the building's record, and the manager edits it until the record is linked to a verified person. Once linked, the building shows the verified person's name, which only that person (on the site or in the bot) or the administrator on a ticket changes; each change is audited, and the linked buildings see a "name changed" notice for 30 days.
- **FR-9:** The administrator must see a list of all buildings, those without a route yet included, with: route, status (trial, active, overdue, suspended, archived), manager, number of apartments and members, storage used, and last sign-in of the manager.
- **FR-10:** The administrator must be able to suspend, reactivate and archive a building. A suspended building is read-only for its members for a read-only period, 30 days unless the administrator sets another (0 to 365 days, for each building, at suspension or later, counted from the day of suspension); after it the building is closed to its members until it is reactivated. The administrator gives a reason, which the members see in both phases. An archived building is read-only for its members and is deleted only after a retention period that the administrator sets (default 1 year), with export available until then (R-0016).
- **FR-11:** A user must verify their mobile through the platform bot (Bale at the start) by sharing their own contact; verification creates the verified person and account, offers a one-time sign-in link to the web app, and shows the user's invitations. A web account that is not verified must be asked to verify before it sees any building. The administrator must be able to verify a mobile by hand on a ticket, audited (ADR 0021 point 2).
- **FR-12:** When a verified mobile is shared in the bot by a different messenger account, the number must move to the new sharer; the old person's mobile becomes unverified and their sessions, bot links and pending links end, while their links and memberships stay (ADR 0021 point 7).

## Acceptance criteria

- **AC-1 (FR-1):** Given an empty database and `Setup:WizardEnabled` not set, when the site is opened, then the installation wizard is shown; after it finishes, `/setup` answers 404.
- **AC-2 (FR-3):** Given a building with route `sample-tower`, when its manager tries to set the route again, then it is refused with `tenancy.route_fixed`.
- **AC-3 (FR-4):** Given the administrator changed `sample-tower` to `sample-tower-2`, when a user opens `/sample-tower/apartments`, then they are redirected to `/sample-tower-2/apartments`.
- **AC-4 (FR-5, security):** Given users of buildings A and B, when a user of A requests any record of B by its ID, under either route, then the answer is 404 and nothing of B is returned. This is checked for every endpoint by the tenant isolation suite.
- **AC-5 (FR-6, security):** Given a verified person with mobile `+989120000001`, when a manager of another building enters that mobile, then they see the person's name only (no roles, buildings, contacts or national code), the lookup is audited, and with the default limit the 61st lookup of the day is refused with `tenancy.lookup_limit`.
- **AC-6 (FR-7):** Given a linked person whose number no longer belongs to them, when the manager records it, then the person loses access to this building at once, their other memberships are unchanged, and the record keeps its tenures.
- **AC-7 (FR-9b, security):** Given a record linked to a verified person, when the building's manager tries to change the name, then it is refused with `parties.name_change_not_allowed`; given an unlinked record, the manager's change is saved and audited.
- **AC-8 (FR-7, security):** Given a record "Reza Azmayeshi" with mobile `+989120000003`, when someone verifies that mobile as "Nasrin Farzi" and accepts the invitation, then they get no access to the building until its manager confirms the link.
- **AC-9 (FR-7):** Given a person who declined an invitation, when the manager invites them again, then the invitation is shown to them again, and until they accept, the manager can edit the record.
- **AC-10 (FR-11, security):** Given a contact card whose messenger user differs from the sender, when it is shared in the bot, then verification is refused with `messaging.contact_not_own` and no person is created.
- **AC-11 (FR-12, security):** Given a verified person whose number is shared by another messenger account, then the number moves, the old person's sessions end, and the new holder sees no invitation that the old person already accepted.
- **AC-12 (FR-5, security):** Given a building of which the administrator is not a member, when the administrator reads its apartments, then they are returned; when the administrator posts any change to the building's data, then it is refused with 403.
- **AC-13 (FR-2):** Given a user whose mobile is not verified, when they try to create a building, then it is refused with `tenancy.verification_required`.
- **AC-14 (FR-10):** Given a building suspended with the reason "Unpaid hosting" and the default period, when its manager reads its apartments within 30 days, then they are returned, a change is refused with `tenancy.building_read_only`, and the banner shows the reason and the end of the period; when the administrator sets the period to 0 days, then every request of its members is refused with `tenancy.building_suspended`, carrying the reason.

## Non-functional requirements

- **NFR-1 (security):** Tenant isolation is enforced in three places: the server (query filters and membership checks), the database (tenant-scoped keys and foreign keys), and tests (ADR 0020).
- **NFR-2 (performance):** Indexes on tenant-owned tables start with `TenantId`. The R-0019 targets hold with 200 buildings of 50 apartments each.

## Constraints

- Both database engines (ADR 0017); both hosting targets.

## Assumptions

- **[A]** One building per tenant; a "community" of several buildings is one tenant, as before.
- **[A]** The route is ASCII so that it can be typed and shared everywhere; the building's display name can be Persian.

## Out of scope

- Custom domains per building; white-label branding.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-14 | Created as draft | Owner's decision: multi-tenant from day one | — |
| 2026-12-14 | Owner's answers recorded (no setup code in the wizard, people shared as Real parties); status agreed | Owner's review | Project owner, 2026-12-14 |
| 2026-12-14 | FR-9b, AC-7: who may change a person's name | Owner's decision | Project owner, 2026-12-14 |
| 2026-12-14 | FR-2, FR-6, FR-7, FR-9b rewritten, FR-11 and FR-12 added, AC-5 to AC-11: people kept per building and unverified, verification through the platform bot, lookup limit 60 set by the administrator | Owner's prototype review (ADR 0021 revision); Bale first | Project owner, 2026-12-14 |
| 2026-12-14 | FR-2: buildings created by verified users, not by the administrator; FR-3: no route until the manager sets it; FR-5, AC-12: the administrator reads every building, read-only, and support access is dropped; FR-9: buildings without a route listed; AC-13 | Owner's decisions at the start of step T.2 | Project owner, 2026-12-14 |
| 2026-12-18 | FR-2: buildings created on the site, up to a limit per user set by the administrator (default 3, with an override per account) | Owner's decisions at the start of step T.3c | Project owner, 2026-12-18 |
| 2026-12-19 | FR-10, AC-14: a suspended building is read-only for a period (default 30 days, set per building by the administrator), then closed; its members see the reason | Owner's decision after step T.6a | Project owner, 2026-12-19 |
