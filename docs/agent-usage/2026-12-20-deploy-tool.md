# Usage: M1 step 1.8, the deploy tool

Record for the pull request from `feat/R-0022-deploy-tool` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #29 up to
the full gate before committing.

```text
Usage:
  Task: R-0022 FR-9, AC-6, AC-7 / M1 step 1.8 · Pull request: (pending) · Type: feature · Size: not planned (the plan predates AGT-13) → M
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: deploy tool, tests with an FTPS server, binaries in the release, real-package run over FTPS, guide
  Size changes: none
  Tokens: input 165,485 (cache writes 165,413) · output 70,634 · cached 6,013,433 · Source: tool (up to the full gate, before committing)
  Cost: unknown · Duration: 2026-12-20 14:14 to 14:42 UTC, waits included
  Rework: the FTPS test server refused its home folder (temporary folders start as 0700); a login refused for another
          reason was reported as a wrong password, now neutral; review rounds: none yet · Outcome: open
```

- Requests: 37 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
