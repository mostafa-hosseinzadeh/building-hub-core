# R-0023 — Buildings as tenants, building routes and the installation wizard

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0001, R-0003, R-0004, R-0024, R-0026, ADR 0020, ADR 0021

## Problem

One installation must serve many buildings from day one, and its users must be shared between buildings, without any building seeing another's data. Source: owner's decision, 2026-12-14.

## Goal

The administrator runs the installation and defines a manager for each building. Each manager sets up their building, people and tenures under their own route. A person uses one account in every building they belong to.

## Functional requirements

- **FR-1:** When the installation wizard is enabled and no administrator exists, opening the site must show a wizard that creates the first account as administrator. It is enabled by `Setup:WizardEnabled`, `true` by default, and switches itself off for good once an administrator exists. It asks for no setup code (owner's decision, 2026-12-14): the operator finishes it right after deploying, or sets `Setup:WizardEnabled=false` and creates the administrator with the server command `--create-admin` instead.
- **FR-2:** The administrator must be able to create a building (tenant) and define its manager by phone number, as an invitation (ADR 0021). The manager then enters the building's details, apartments, people and tenures (R-0001, R-0002).
- **FR-3:** Each building must have a unique route (`/{route}/...` in the client). The manager sets it once, when first setting up the building.
  - A route is 3 to 40 characters: Latin lower-case letters, digits and hyphens, starting with a letter.
  - Reserved words are refused: `api`, `admin`, `setup`, `login`, `account`, `help`, `docs`, `health`, `_framework`, `assets`.
  - Uniqueness ignores case.
- **FR-4:** Only the administrator may change a route, on a ticket from the building's manager (R-0024). The old route must keep redirecting (HTTP 301 for pages, 308 for API calls) to the new one until the administrator removes the redirect. An old route is never given to another building while it redirects.
- **FR-5:** All data of a building must be visible only to that building's members, within their roles (R-0004), and to the administrator through support access (R-0024 FR-6).
- **FR-6:** People are Real parties shared by all buildings and identified by mobile number, with an optional national code; accounts are central and link to one Real party (ADR 0021). A manager must not be able to search or list people outside their building. Adding a person by mobile must reuse the existing party when one holds that number, showing only its name; access to the building (membership, roles) is an invitation the account holder accepts.
- **FR-7:** A manager must be able to record that a person's phone number changed hands: the building's link to the old account ends, and an invitation goes to the new number, which may create a new account (ADR 0021). Changes to the central account are made only by its holder or by the administrator.
- **FR-8:** A user with memberships in several buildings must be able to choose the building after signing in, and to switch between buildings; each building's page shows its name and route.
- **FR-9b:** A Real party's first and last name are kept on the shared party, which is the user's person data. They may be changed by the administrator; by the active manager of the building that first recorded the party; or by the person through a messenger bot linked to that mobile number, which asks in that chat for the new name and a confirmation (R-0021 FR-14, ADR 0021). Each change is audited, and the other buildings linked to the party see a notice for 30 days.
- **FR-9:** The administrator must see a list of buildings with: route, status (trial, active, overdue, suspended, archived), manager, number of apartments and members, storage used, and last sign-in of the manager.
- **FR-10:** The administrator must be able to suspend, reactivate and archive a building. An archived building is read-only for its members and is deleted only after a retention period that the administrator sets (default 1 year), with export available until then (R-0016).

## Acceptance criteria

- **AC-1 (FR-1):** Given an empty database and `Setup:WizardEnabled` not set, when the site is opened, then the installation wizard is shown; after it finishes, `/setup` answers 404.
- **AC-2 (FR-3):** Given a building with route `sample-tower`, when its manager tries to set the route again, then it is refused with `tenancy.route_fixed`.
- **AC-3 (FR-4):** Given the administrator changed `sample-tower` to `sample-tower-2`, when a user opens `/sample-tower/apartments`, then they are redirected to `/sample-tower-2/apartments`.
- **AC-4 (FR-5, security):** Given users of buildings A and B, when a user of A requests any record of B by its ID, under either route, then the answer is 404 and nothing of B is returned. This is checked for every endpoint by the tenant isolation suite.
- **AC-5 (FR-6, security):** Given a Real party with mobile `+989120000001` known in another building, when a manager adds that mobile, then they see the party's name only (no roles, buildings, contacts or national code), the lookup is audited, and the 31st lookup of the day is refused with `tenancy.lookup_limit`.
- **AC-6 (FR-7):** Given a person whose number changed hands, when the manager records the new number, then the old account loses access to this building at once, and the old account's other memberships are unchanged.

## Non-functional requirements

- **NFR-1 (security):** Tenant isolation is enforced in three places: the server (query filters and membership checks), the database (tenant-scoped keys and foreign keys), and tests (ADR 0020).
- **NFR-2 (performance):** Indexes on tenant-owned tables start with `TenantId`. The R-0019 targets hold with 200 buildings of 50 apartments each.

## Constraints

- Both database engines (ADR 0017); both hosting targets.

## Assumptions

- **[A]** One building per tenant; a "community" of several buildings is one tenant, as before.
- **[A]** The route is ASCII so that it can be typed and shared everywhere; the building's display name can be Persian.

- **AC-7 (FR-9b, security):** Given a party first recorded by building A and also linked to building B, when B's manager tries to change the name, then it is refused with `parties.name_change_not_allowed`; when A's manager changes it, then B sees the new name with a "name changed" notice.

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
