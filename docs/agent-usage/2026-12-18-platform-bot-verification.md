# Usage: M1T step T.3b, platform bot verification

Record for the pull request from `feat/R-0023-platform-bot-verification` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, up to opening the pull
request.

```text
Usage:
  Task: R-0021 FR-15, R-0023 / M1T step T.3b · Pull request: see the branch · Type: feature · Size: not planned (the plan predates AGT-13) → L
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: four questions to the owner (spike, split, token store, schema),
         live spike with the owner on a Bale test bot, implementation, migrations on both engines, tests, docs
  Size changes: the step was split by the owner; TOTP in the bot, building creation and the merge moved to T.3c
  Tokens: input 440,038 (cache writes 439,766) · output 173,332 · cached 28,015,127 · Source: tool (up to opening the pull request)
  Cost: unknown · Duration: 2026-12-18 14:41 to 16:29 UTC by the tool, 1 h 47 min of session time (waits for the owner's live checks and tests included)
  Rework: test run with 3 failures (a classification test, a phone-conflict rule narrowed, worker logs in test hosts),
          then 4 failing new bot tests fixed (malformed webhook bodies gave 500; a moved number's old account was
          picked again as the target; de-duplication logged a key error); review rounds: none yet · Outcome: open
```

- Requests: 132 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
- The session's context was summarized once; the summarizing call is not in the session log and is not counted.
