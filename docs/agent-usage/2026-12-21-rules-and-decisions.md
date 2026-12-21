# Usage: M2 step 2.4, rules and decisions

Record for the pull request from `feat/R-0006-rules-decisions` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0006 AC-1, AC-2, AC-3 / M2 step 2.4, rules and decisions · Pull request: #36 · Type: feature · Size: not planned → M
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: domain, API, migration on both engines, tests, docs
  Size changes: none
  Tokens: input 301,373 (cache writes 301,314) · output 71,014 · cached 7,056,350 · Source: tool (up to the end of the checks, before pushing)
  Cost: unknown · Duration: 2026-12-21 18:23 to 19:51 UTC, waits included
  Rework: the SQL Server suite found that the trigger broke the idempotent migration script; fixed;
          one SQL Server run was stopped for low memory and repeated in groups;
          review rounds: none yet · Outcome: open
```

- Requests: 30 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
