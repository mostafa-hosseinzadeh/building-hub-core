# Usage: M1T step T.6c, tickets and feedback pages

Record for the pull request from `feat/R-0024-tickets-feedback-pages` (handbook AGT-15, `agents.accounting`).
Measured with `build/tools/TokenUsage.cs` over the Claude Code session that did the work, from the merge of #24 up to
the full gate before committing.

```text
Usage:
  Task: R-0024 FR-1 to FR-5, FR-7, AC-1, AC-3 / M1T step T.6c · Pull request: (number added when opened) · Type: feature · Size: not planned (the plan predates AGT-13) → M
  Planned with: claude-opus-5-5, effort not recorded
  Steps: one session, claude-opus-5-5, for all of it: pages, strings, bUnit tests, headless Chromium check with axe, docs
  Size changes: none
  Tokens: input 258,783 (cache writes 258,613) · output 91,771 · cached 16,701,196 · Source: tool (up to the full gate, before committing)
  Cost: unknown · Duration: 2026-12-20 04:10 to 04:45 UTC, waits included
  Rework: the manager's list hid a ticket resolved by a decision while the menu counted it, so it now lists every
          ticket by default; Fluent's text area ignored its width; English text in Persian pages had its punctuation
          reordered (messages, subjects and the feedback page's address are now isolated); all found in the headless
          run; review rounds: none yet · Outcome: open
```

- Requests: 91 model responses.
- "input" is input the model processed anew (uncached input and prompt-cache writes); "cached" is prompt-cache reads.
