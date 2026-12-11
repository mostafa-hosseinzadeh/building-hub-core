# 0007 — Docker Compose on the host, existing nginx, database and files outside containers

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0017, R-0019

## Context

Production runs on the owner's server, which already runs nginx on ports 80/443 for other apps and a PostgreSQL service. Shared hosting and FTP were dropped.

## Options considered

1. **Docker Compose; the app container listens on 127.0.0.1; existing nginx proxies with TLS; PostgreSQL and files outside containers** — Good: fits the server; no port conflicts. Bad: nginx config is managed by hand.
2. **Caddy in the compose file** — Bad: conflicts with nginx on 80/443.
3. **Kubernetes** — Rejected: unnecessary complexity.

## Decision

Option 1. Deployment strategy `recreate` (single instance): migrate, stop old, start new. Optional ClamAV container off by default. Optional registry and NuGet mirrors. Telegram alerts with an optional proxy, off by default.

## Consequences

Short downtime per release (target under 2 minutes). Rolling deployment is not possible with one instance; the settings say `recreate`.
