# Usage: M1T step T.3a, verified persons and memberships

Record for the pull request from `feat/R-0023-verified-persons-memberships` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, up to opening the pull
request.

```text
Usage:
  Task: R-0023 / M1T step T.3a · Pull request: #17 · Type: feature · Size: not planned (the plan predates AGT-13) → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: four questions to the owner, implementation, migrations on both
         engines, tests, docs, browser check of the Users and User pages
  Size changes: none
  Tokens: input 522,381 (cache writes 521,990) · output 170,486 · cached 38,515,070 · Source: tool (up to opening the pull request)
  Cost: unknown · Duration: 2026-12-15 03:28 to 04:19 UTC by the tool, 50 min of session time (waits for the owner and tests included)
  Rework: two integration runs with 8 and then 2 failures fixed before review (one was a real bug: the role-assignment
          audit event was lost for a record without an account); review rounds: none yet · Outcome: open
```

- Requests: 195 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
- The session's context was summarized once; the summarizing call is not in the session log and is not counted.
