# Usage: M2 step 2.1, ledger core

Record for the pull request from `feat/R-0007-ledger-core` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0007 AC-1, AC-3, AC-5 / M2 step 2.1, ledger core · Pull request: #33 · Type: feature · Size: not planned → M
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: domain, posting service, migrations and triggers on both engines, tests, docs
  Size changes: none
  Tokens: input 304,224 (cache writes 304,166) · output 80,087 · cached 6,820,086 · Source: tool (up to the end of the checks, before pushing)
  Cost: unknown · Duration: 2026-12-21 08:19 to 09:29 UTC, waits included
  Rework: the R-0026 AC-4 test expected an empty ledger, which a new building no longer has; the integration suites were
          stopped for low memory when run side by side and were repeated one after the other; review rounds: none yet · Outcome: open
```

- Requests: 30 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
