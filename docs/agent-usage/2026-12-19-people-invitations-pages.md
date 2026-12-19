# Usage: M1T step T.6b, people and invitations pages

Record for the pull request from `feat/R-0023-people-invitations-pages` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #23 up to
the full gate before committing.

```text
Usage:
  Task: R-0023 FR-6, FR-7, AC-5, AC-6, AC-8, AC-9 / M1T step T.6b · Pull request: #24 · Type: feature · Size: not planned (the plan predates AGT-13) → M
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: pages, strings, bUnit tests, headless Chromium check with axe, docs
  Size changes: none
  Tokens: input 150,782 (cache writes 150,618) · output 61,976 · cached 19,777,996 · Source: tool (up to the full gate, before committing)
  Cost: unknown · Duration: 2026-12-19 18:47 to 19:28 UTC, waits included
  Rework: the record fields did not tell the page when the mobile or kind changed, so the lookup never showed (found by
          a bUnit test, then the field's change-on-blur in the browser); a reload after an access change dropped its
          message; axe flagged the disabled fields of a linked record, now shown as facts; the bot link wrapped inside
          the Persian sentence; review rounds: none yet · Outcome: open
```

- Requests: 80 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
