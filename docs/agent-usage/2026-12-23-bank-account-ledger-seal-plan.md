# Usage: plan change for the bank account, the ledger seal and work after release 1.0

Record for the pull request from `docs/R-0012-bank-accounts-and-ledger-seal` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code sessions that did the work.

```text
Usage:
  Task: R-0029, R-0030, R-0031 / plan change: bank account, ledger seal, work after release 1.0 · Type: documentation · Size: not planned → M
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6: discuss the owner's request, record the answers, write requirements, decision records and the plan change
  Size changes: work not needed for release 1.0 postponed by the owner during planning
  Tokens: input 231,726 (cache writes 231,698) · output 38,932 · cached 2,135,104 · Source: tool (up to committing; the first part of the discussion is in the record of PR #40)
  Cost: unknown · Duration: 2026-12-23 05:34 to 08:08 UTC, waits for the owner included
  Rework: none; review rounds: none yet · Outcome: open
```

- Requests: 12 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
