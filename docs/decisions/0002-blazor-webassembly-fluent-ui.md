# 0002 — Blazor WebAssembly client with Fluent UI, calling a JSON API

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0018, R-0019

## Context

The maintainer knows Razor Pages and Microsoft tools and relies on agents. Residents use phones on unreliable mobile networks. The interface must be right-to-left, accessible and installable.

## Options considered

1. **Blazor WebAssembly + JSON API, same host** — Good: works over flaky networks (stateless requests), real API boundary with tests, PWA template, one language. Bad: first download of a few MB.
2. **Blazor Interactive Server** — Bad: a dropped SignalR connection loses screen state; no API boundary; server memory per user.
3. **Blazor Auto / mixed render modes** — Bad: every component in several modes; more ways to go wrong for agents.
4. **React, Angular or Vue (TypeScript)** — Good: larger ecosystems. Bad: second language and toolchain for a maintainer who prefers .NET.

## Decision

Option 1, with Microsoft Fluent UI Blazor components wrapped in our own shared components (FE-03), installable as a PWA without offline data entry, and no external network resources.

## Consequences

Milestone 0 spike must confirm Fluent UI RTL support and .NET 10 compatibility, build a Jalali date picker, and measure the download size (budget 5 MB compressed). Revisit if the spike fails any of these.
