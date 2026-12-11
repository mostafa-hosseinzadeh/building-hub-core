# 0010 — API conventions: GET and POST, RFC 9457 errors, idempotency keys

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0010, R-0019

## Context

Settings allow only GET and POST, long URL style. The project has no existing error contract. Mobile clients retry on flaky networks; a duplicated payment is a financial error.

## Options considered

1. **RFC 9457 Problem Details with a stable `code` and `correlationId`** — Good: standard; tooling support. Bad: none significant.
2. **A custom envelope** — Bad: reinvents the standard.

## Decision

Routes `/api/buildinghub/v1/{area}/{resource}[/{id}][/{action}]` (API-03); GET for reads with query strings, POST for commands named by action; RFC 9457 errors (`api.errorFormat: rfc9457`); `sort` and `dir` (API-05); `Idempotency-Key` on financial POSTs with atomic claim and stored replay (REL-01 to REL-03); OpenAPI only in Development (API-06).

## Consequences

The client maps error codes to localized messages. An architecture test checks route prefix and authorization metadata.
