# 0020 — Multi-tenant from day one, one building per tenant

- **Status:** accepted (2026-12-14)
- **Date:** 2026-12-14
- **Deciders:** Project owner
- **Requirements:** R-0023, R-0024, R-0025, R-0026, R-0001, R-0003, R-0004
- **Supersedes:** ADR 0001 in part (its "single-tenant" and "no tenant identifiers"; the layered monolith stays)

## Context

ADR 0001 made one installation serve one building. On 2026-12-14 the owner decided that one installation serves many buildings from day one: the administrator runs the installation and defines managers; each manager sets up their own building, people and tenures. Users are shared across buildings, buildings are reached by their own route, and the administrator can charge each building a subscription fee. Steps 1.1 to 1.4 are merged single-tenant; step 1.6 (SQL Server, PR #10) is not merged.

## Options considered

1. **Shared tables with a `TenantId` column** (owner's choice) — Good: one schema, one migration set for both engines, cross-building administration and shared users are simple. Bad: every query and every unique rule must carry the tenant; one missed filter leaks data between buildings.
2. **Schema per tenant** — Bad: migrations per tenant, not workable on Windows shared hosting; shared users cross schemas.
3. **Database per tenant** — Bad: shared hosting gives one database; shared users need a central database anyway.

## Decision

Option 1, with defence in depth:

- **[C]** A tenant is one building. `Tenancy.Tenant` holds the route, status, trial and subscription state; `Building.Building` becomes one row per tenant (`IX_Building_Single` becomes unique on `TenantId`).
- **[C]** Every table that holds building data has a non-null `TenantId`. Central tables have none: `Access.UserAccount` and its Identity tables, shared Real parties in `Parties.Party` (ADR 0021; Legal parties and unshared Real parties carry a `TenantId`), `Tenancy.*` apart from memberships, platform tickets, feedback and subscription tables, `System.*`.
- **[R]** The tenant comes from the route (R-0023), never from the request body. A scoped `ITenantContext` resolves it once per request and checks the caller's membership; EF Core global query filters add `"TenantId" = @tenant` to every tenant-owned entity; the save pipeline stamps `TenantId` on new rows and refuses a row of another tenant.
- **[R]** The database stops cross-tenant references by itself: tenant-owned tables have a unique key `("TenantId", "Id")`, and foreign keys between tenant-owned tables include `TenantId`. Unique rules become per tenant (apartment number, fiscal-year entry numbers, open management term, single active bank account). Exclusion constraints and the T-SQL overlap triggers add `TenantId` to their keys.
- **[R]** The audit hash chain is per tenant (lock per tenant), plus one platform chain for events with no tenant, so a building backup carries a chain that verifies on its own (ADR 0022).
- **[R]** The administrator is a platform role, held without a tenant. Manager, incoming and past manager, auditor, owner and resident are held per tenant (`RoleAssignment."TenantId"`). R-0004's "one active manager" holds per tenant. The administrator reads every building's data, read-only, and changes only a building's route, status and lifecycle (revised 2026-12-14, see below; support access is dropped).
- **[R]** Tests: an integration suite with two tenants calls every endpoint as a user of building A against building B's data and expects 404; an architecture test lists every entity as tenant-owned or central, so a new entity cannot be forgotten.
- **[R]** The work is done before M2 as milestone M1T, because the ledger, charges and claims would otherwise be built twice. Step 1.6 (PR #10) merges as it is; M1T adds one `Tenancy` migration to both engines that adds the columns, keys and filters. No installation has been released, so the migration does not need to assign existing rows beyond the one building a development database may hold, which becomes the first tenant.

## Consequences

Easy: one installation can host many small buildings; shared hosting becomes more useful. Harder: every feature carries a tenant; isolation bugs are the highest risk in the system and need their own tests; the administrator holds platform-wide power, so their actions on a building are shown to its manager. Revisit if one building needs isolation the shared tables cannot give (then a dedicated installation, which stays possible).

## Revision (2026-12-14)

At the start of step T.2 the owner decided that the administrator reads every building's data, read-only, without a grant from the manager, and that buildings are created by users who have verified their mobile in the platform bot, who become their managers, instead of by the administrator. The isolation between buildings is unchanged for every other user. The administrator's reads are not audited; every change the administrator makes to a building (route, status, archive) is audited in that building's chain. R-0023 FR-2, FR-5, R-0004 FR-3 and R-0024 FR-6 are revised accordingly.
