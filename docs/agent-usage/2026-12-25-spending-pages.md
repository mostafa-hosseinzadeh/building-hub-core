# Usage: M3 step 3.6, client pages for providers and spending

Record for the pull request from `feat/R-0012-spending-pages` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0012 / M3 step 3.6, client pages for providers and spending · Type: feature · Size: not planned → L
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: client pages, tests, browser checks, requirements, plan, docs; no subagents
  Size changes: none
  Tokens: input 1,102,008 (cache writes 1,101,858) · output 189,242 · cached 18,010,142 · Source: tool (up to the end of the checks, before opening the pull request)
  Cost: unknown · Duration: 2026-12-25 19:19 to 20:36 UTC as the tool reports it, the last test runs not included
  Rework: review rounds: 0 · Outcome: open
```

- Requests: 82 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
- The same session also freed disk space on the development machine, which the figures include.
