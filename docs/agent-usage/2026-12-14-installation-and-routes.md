# Usage: M1T step T.2, installation and routes

Record for the pull request from `feat/R-0023-installation-and-routes` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, up to opening the pull
request; review rounds are added below before merge.

```text
Usage:
  Task: R-0023 / M1T step T.2 · Pull request: feat/R-0023-installation-and-routes · Type: feature · Size: not planned (the plan predates AGT-13) → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: document revisions, implementation, tests, docs,
         and the handbook 0.32.0 change that added per-pull-request usage records (owner's request)
  Size changes: none
  Tokens: input 433,518 (cache writes 433,186) · output 150,323 · cached 36,443,508 · Source: tool (up to opening the pull request)
  Cost: unknown · Duration: 2026-12-14 14:13 to 15:10 UTC, 57 min of session time (waits for the owner and tests included)
  Rework: one full test run with 33 failures fixed before review; review rounds: none yet · Outcome: open
```

- Requests: 161 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
- The session's context was summarized once; the summarizing call is not in the session log and is not counted.
