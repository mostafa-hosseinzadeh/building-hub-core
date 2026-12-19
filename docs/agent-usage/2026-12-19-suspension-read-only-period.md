# Usage: read-only period of a suspended building

Record for the pull request from `feat/R-0023-suspension-read-only-period` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the owner's request up
to the commit before opening the pull request.

```text
Usage:
  Task: R-0023 FR-10, AC-14 / owner's decision after M1T step T.6a · Pull request: (opening) · Type: feature · Size: not planned (owner's request between plan steps) → S
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: domain, migrations for both engines, API, client pages,
         strings, tests, headless Chromium check with axe, docs
  Size changes: none
  Tokens: input 137,545 (cache writes 137,443) · output 35,519 · cached 5,465,112 · Source: tool (up to the commit)
  Cost: unknown · Duration: 2026-12-19 17:41 to 18:04 UTC, waits included
  Rework: an integration test that moved the clock past the period also ended the session, so it closes the building
          with a 0-day period instead (the domain tests cover the time boundary); the browser flow's typing helper
          appended to the field; review rounds: none yet · Outcome: open
```

- Requests: 49 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
