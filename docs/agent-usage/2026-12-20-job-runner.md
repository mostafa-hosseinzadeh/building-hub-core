# Usage: M1 step 1.7a, hosting profile and job runner

Record for the pull request from `feat/R-0022-job-runner` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #27 up to
the full gate before committing.

```text
Usage:
  Task: R-0022 FR-3 to FR-5, FR-7, AC-2, AC-3 / M1 step 1.7a · Pull request: (pending) · Type: feature · Size: not planned (the plan predates AGT-13) → M
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: job runner, hosting profile, migrate-at-start, migrations on both engines, tests, live runs against a throwaway database, docs
  Size changes: step 1.7 split into 1.7a (this) and 1.7b (Windows package, guide, IIS smoke test)
  Tokens: input 287,347 (cache writes 287,213) · output 68,989 · cached 16,638,387 · Source: tool (up to the full gate, before committing)
  Cost: unknown · Duration: 2026-12-20 09:27 to 09:55 UTC, waits included
  Rework: the job options first lived in Application, which has no configuration reference, and moved to
          Infrastructure; the tests compared times finer than PostgreSQL keeps; the live run showed the job enums as
          numbers, so they carry the string converter like the other contracts; review rounds: none yet · Outcome: open
```

- Requests: 68 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
