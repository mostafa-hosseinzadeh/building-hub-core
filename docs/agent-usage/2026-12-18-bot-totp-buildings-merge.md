# Usage: M1T step T.3c, TOTP in the bot, building creation and merges

Record for the pull request from `feat/R-0023-bot-totp-buildings-merge` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #18 up to
opening the pull request.

```text
Usage:
  Task: R-0021 FR-5, R-0023 FR-2 and AC-13, ADR 0021 point 9 / M1T step T.3c · Pull request: (to be added) · Type: feature · Size: not planned (the plan predates AGT-13) → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: five questions to the owner (building creation, TOTP in the bot,
         merge proof, survivor, schema), implementation, migrations on both engines, tests, docs
  Size changes: none
  Tokens: input 308,045 (cache writes 307,791) · output 135,164 · cached 30,430,660 · Source: tool (up to opening the pull request)
  Cost: unknown · Duration: 2026-12-18 16:49 to 17:57 UTC by the tool, 1 h 8 min of session time
  Rework: two existing tests updated for intended changes (the menu's merges link, the TOTP code in the connect-link
          flow); new merge tests fixed (a resident role is not assignable directly; a number move needs a holder);
          review rounds: none yet · Outcome: open
```

- Requests: 126 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
- The session's context was summarized twice; the summarizing calls are not in the session log and are not counted.
