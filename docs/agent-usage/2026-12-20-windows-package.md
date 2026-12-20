# Usage: M1 step 1.7b, the Windows package

Record for the pull request from `feat/R-0022-windows-package` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #28 up to
the full gate before committing.

```text
Usage:
  Task: R-0022 FR-1, FR-7, FR-8 / M1 step 1.7b · Pull request: (pending) · Type: feature · Size: not planned (the plan predates AGT-13) → M
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: package script, release step, IIS config, migration batches, tests, scripts applied to SQL Server and PostgreSQL by hand, guide
  Size changes: none (step 1.7 was split in PR #28)
  Tokens: input 343,882 (cache writes 343,809) · output 34,683 · cached 11,701,605 · Source: tool (up to the full gate, before committing)
  Cost: unknown · Duration: 2026-12-20 10:22 to 13:05 UTC, waits included
  Rework: the idempotent SQL Server script failed on CREATE TRIGGER inside IF blocks, so raw migration SQL runs through
          EXEC; a bulk rename made that helper call itself, found when the tests ran out of memory; native debug
          symbols made the package 113 MB, now stripped (77 MB); review rounds: none yet · Outcome: open
```

- Requests: 36 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
