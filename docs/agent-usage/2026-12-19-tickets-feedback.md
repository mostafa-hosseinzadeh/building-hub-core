# Usage: M1T step T.4, tickets and feedback

Record for the pull request from `feat/R-0024-tickets-feedback` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #19 up to
opening the pull request.

```text
Usage:
  Task: R-0024 FR-1 to FR-5, FR-7, AC-1, AC-3 / M1T step T.4 · Pull request: not yet opened · Type: feature · Size: not planned (the plan predates AGT-13) → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: four questions to the owner (number release or manual
         verification, deferrals, notices, schema and pages), implementation, migrations on both engines, tests, docs
  Size changes: none
  Tokens: input 357,376 (cache writes 357,142) · output 116,899 · cached 23,631,096 · Source: tool (up to opening the pull request)
  Cost: unknown · Duration: 2026-12-19 08:58 to 09:35 UTC of work by the tool; the measured span starts 2026-12-18 18:47
          and includes the night's wait before the owner's "continue"
  Rework: new tests fixed (timestamp precision on PostgreSQL, a session that expires over 15 days, the test account's
          display name); the full gate's migration test caught the new schema missing from the app's schema list;
          review rounds: none yet · Outcome: open
```

- Requests: 114 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
- The session's context was summarized once at the start of the step; the summarizing call is not in the session log and
  is not counted.
