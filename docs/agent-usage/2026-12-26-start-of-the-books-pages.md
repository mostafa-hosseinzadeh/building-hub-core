# Usage: M3 step 3.7b, client pages for the start of the books

Record for the pull request from `feat/R-0032-start-of-the-books-pages` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0032 / M3 step 3.7b, client pages for the start of the books and own opening debts · Type: feature · Size: not planned → L
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: read-only API, client pages, tests, browser checks, requirements, plan, docs; no subagents
  Size changes: none
  Tokens: input 622,408 (cache writes 622,287) · output 113,700 · cached 14,126,282 · Source: tool (up to the end of the checks, before opening the pull request)
  Cost: unknown · Duration: 2026-12-26 16:03 to 18:31 UTC as the tool reports it, waits included
  Rework: review rounds: 0 · Outcome: open
```

- Requests: 63 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
