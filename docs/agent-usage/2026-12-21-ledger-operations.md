# Usage: M2 step 2.2, ledger operations and API

Record for the pull request from `feat/R-0007-ledger-operations` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0007 AC-2, AC-4, NFR-1, NFR-2 / M2 step 2.2, ledger operations and API · Pull request: #34 · Type: feature · Size: not planned → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: domain, services, API, migration on both engines, jobs, tests, docs
  Size changes: the idempotency store came forward from M4
  Tokens: input 543,577 (cache writes 543,493) · output 115,995 · cached 7,519,111 · Source: tool (up to the end of the checks, before pushing)
  Cost: unknown · Duration: 2026-12-21 13:20 to 14:20 UTC, waits included
  Rework: the performance test showed that step 2.1's PostgreSQL balance trigger read the whole journal for every line;
          fixed in this step's migration; review rounds: none yet · Outcome: open
```

- Requests: 40 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
