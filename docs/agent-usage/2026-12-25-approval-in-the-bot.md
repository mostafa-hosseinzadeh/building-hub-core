# Usage: M3 step 3.5b, approval in the bot

Record for the pull request from `feat/R-0021-approval-in-bot` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0021 / M3 step 3.5b, approval in the bot instead of a TOTP code · Type: feature · Size: not planned → L
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: domain, use cases, bot, API, client, migration on both engines, tests, requirements, plan, docs; no subagents
  Size changes: none
  Tokens: input 520,907 (cache writes 520,820) · output 101,926 · cached 7,660,784 · Source: tool (up to the end of the checks, before opening the pull request)
  Cost: unknown · Duration: 2026-12-25 17:11 to 19:06 UTC, waits included
  Rework: review rounds: 0 · Outcome: open
```

- Requests: 44 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
