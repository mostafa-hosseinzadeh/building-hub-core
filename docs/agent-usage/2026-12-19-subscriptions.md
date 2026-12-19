# Usage: M1T step T.5, subscriptions

Record for the pull request from `feat/R-0026-subscriptions` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #20 up to
opening the pull request.

```text
Usage:
  Task: R-0026 FR-1 to FR-9, AC-1 to AC-4 / M1T step T.5 · Pull request: not yet opened · Type: feature · Size: not planned (the plan predates AGT-13) → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: four questions to the owner (schema and API, reminders,
         receipts, period months), implementation, migrations on both engines, tests, docs
  Size changes: none
  Tokens: input 297,005 (cache writes 296,801) · output 123,443 · cached 21,812,516 · Source: tool (up to the commit, before opening the pull request)
  Cost: unknown · Duration: 2026-12-19 09:47 to 10:28 UTC, waits included
  Rework: the integration test caught a period accepted during the trial shown as active (the trial now comes first);
          tests adjusted for a trial started at building creation and for sessions that expire over a day;
          review rounds: none yet · Outcome: open
```

- Requests: 101 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
