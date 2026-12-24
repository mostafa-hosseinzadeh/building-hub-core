# Usage: M3 step 3.3a, encryption and ledger seal removed

Record for the pull request from `refactor/R-0020-remove-encryption` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the owner's request on.

```text
Usage:
  Task: ADR 0027 / M3 step 3.3a, encryption and ledger seal removed · Type: refactor · Size: not planned → M
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: code, migration on both engines, tests, requirements, plan, docs; no subagents
  Size changes: none
  Tokens: input 466,538 (cache writes 466,506) · output 21,158 · cached 2,747,534 · Source: tool (up to the end of the checks, before committing)
  Cost: unknown · Duration: 2026-12-24 14:49 to 16:04 UTC, waits included
  Rework: replaces the closed PR #45 (ledger seal), whose usage is recorded there only; review rounds: 0 · Outcome: open
```

- Requests: 14 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
