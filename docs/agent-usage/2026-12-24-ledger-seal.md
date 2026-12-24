# Usage: M3 step 3.3a, ledger seal

Record for the pull request from `feat/R-0030-ledger-seal` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0030 FR-1 to FR-4 / M3 step 3.3a, ledger seal · Type: feature · Size: not planned → M
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: domain, posting, job, migration on both engines, tests, docs; no subagents
  Size changes: none
  Tokens: input 268,195 (cache writes 268,145) · output 59,154 · cached 5,258,041 · Source: tool (up to the end of the checks, before committing)
  Cost: unknown · Duration: 2026-12-24 09:50 to 11:50 UTC, waits included
  Rework: the architecture tests' own host lacked the new required key; three integration groups were too large for the 10-minute command limit and were run again in smaller ones;
          review rounds: 0 · Outcome: open
```

- Requests: 25 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
