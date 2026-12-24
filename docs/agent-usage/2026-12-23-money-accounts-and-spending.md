# Usage: M3 step 3.3, money accounts and spending

Record for the pull request from `feat/R-0012-money-accounts-and-spending` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work and its one subagent.

```text
Usage:
  Task: R-0012, R-0027 FR-5, FR-6, FR-8, R-0029 FR-1 to FR-6 / M3 step 3.3, money accounts and spending · Type: feature · Size: not planned → L
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: domain, API, migration on both engines, tests, docs; one subagent, claude-haiku-5-5, read the lists of banks
  Size changes: none
  Tokens: input 1,078,350 (cache writes 1,078,249) · output 199,614 · cached 9,167,920 · Source: tool (up to the end of the checks, before committing)
  Cost: unknown · Duration: 2026-12-23 18:24 to 20:06 UTC, waits included
  Rework: two requests dated in different open years could pass the same balance check, found on reading the diff; the encryption job paused between tables, found by the job tests;
          one PostgreSQL group stopped and started again on the final code; review rounds: 0 · Outcome: open
```

- Requests: 51 model responses, the subagent's included.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
