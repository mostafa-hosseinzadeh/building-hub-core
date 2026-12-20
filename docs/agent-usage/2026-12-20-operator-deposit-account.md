# Usage: R-0026 FR-1c, the operator's deposit account

Record for the pull request from `feat/R-0026-operator-bank-account` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #26 up to
the full gate before committing.

```text
Usage:
  Task: R-0026 FR-1c / after M1T step T.6d · Pull request: (pending) · Type: feature · Size: not planned (follow-up approved by the owner) → S
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: domain, contracts, migrations on both engines, client fields, tests, headless Chromium check with axe, docs
  Size changes: none
  Tokens: input 61,526 (cache writes 61,449) · output 24,309 · cached 5,796,507 · Source: tool (up to the full gate, before committing)
  Cost: unknown · Duration: 2026-12-20 07:02 to 08:04 UTC, waits included
  Rework: the first check constraint compared two IS NULL tests, which SQL Server does not accept, so it spells out both
          cases; review rounds: none yet · Outcome: open
```

- Requests: 39 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
