# Usage: M3 step 3.4, allocation engine

Record for the pull request from `feat/R-0008-allocation-engine` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0008 / M3 step 3.4, allocation engine and custom ratio · Type: feature · Size: not planned → M
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: engine, migration on both engines, client pages, tests, requirements, plan, docs; no subagents
  Size changes: none
  Tokens: input 264,251 (cache writes 264,184) · output 60,326 · cached 7,124,196 · Source: tool (up to the end of the checks, before opening the pull request)
  Cost: unknown · Duration: 2026-12-24 16:43 to 18:08 UTC, waits included
  Rework: review rounds: 0 · Outcome: open
```

- Requests: 35 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
