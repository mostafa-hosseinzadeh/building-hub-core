# Usage: M1T step T.3, building records

Record for the pull request from `feat/R-0023-building-parties` (handbook AGT-15, `agents.accounting`). Measured with
`build/tools/TokenUsage.cs --since 2026-12-14T15:24:25Z` over the Claude Code session that did the work, up to opening
the pull request; review rounds are added before merge.

```text
Usage:
  Task: R-0023 / M1T step T.3 · Pull request: feat/R-0023-building-parties · Type: feature · Size: not planned (the plan predates AGT-13) → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5: plan revisions with the owner's decisions, building records,
         verified persons and links, lookup with its daily limit, merge, client form, migrations, tests, docs
  Size changes: none
  Tokens: input 398,116 (cache writes 397,908) · output 92,232 · cached 21,854,754 · Source: tool (up to opening the pull request)
  Cost: unknown · Duration: 2026-12-14 15:24 to 16:57 UTC, 1 h 32 min of session time (waits for the owner and tests included)
  Rework: one full test run with 4 failures fixed before review; review rounds: none yet · Outcome: open
```

- Requests: 100 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
