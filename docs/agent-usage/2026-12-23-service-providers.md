# Usage: M3 step 3.2, service providers

Record for the pull request from `feat/R-0027-service-providers` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work.

```text
Usage:
  Task: R-0027 AC-1 to AC-3 / M3 step 3.2, service providers · Type: feature · Size: not planned → L
  Planned with: claude-opus-5-6, effort not recorded
  Steps: one session, claude-opus-5-6, for all of it: domain, API, encryption, migration on both engines, merge dialog, tests, browser check, docs
  Size changes: none
  Tokens: input 476,575 (cache writes 476,509) · output 104,375 · cached 6,080,548 · Source: tool (up to the end of the checks, before committing)
  Cost: unknown · Duration: 2026-12-23 08:47 to 09:33 UTC, waits included
  Rework: contact people left on a company's record changed to a person, found on reading the diff; two test expectations and one test label;
          review rounds: 1 (Persian text and digits stored and searched one way); its tokens: input 204,719 · output 17,649 · cached 2,929,399 · Outcome: open
```

- Requests: 33 model responses, and 16 in the review round (up to its checks, before committing).
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
