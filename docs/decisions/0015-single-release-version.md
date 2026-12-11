# 0015 — One release version for the whole application

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0019

## Context

The WebAssembly client is served by the same host and shipped in the same image, so backend and frontend cannot be deployed separately in practice.

## Options considered

1. **One semver from git tags for the image; the frontend build number embedded and shown on the About page** — Good: one thing to release and roll back. Bad: none significant.
2. **Separate versions and deployments** — Bad: needs separate hosting for the client with no benefit.

## Decision

Option 1. Feature flags read from configuration with Microsoft.FeatureManagement.

## Consequences

The settings keep `build-number` for the frontend part, meaning the embedded build number.
