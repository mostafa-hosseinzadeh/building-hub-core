# 0025 — A signed copy of every posted entry

- **Status:** accepted
- **Date:** 2026-12-23
- **Deciders:** Project owner
- **Requirements:** R-0030, R-0007, R-0025

## Context

With one database user (ADR 0003), triggers stop mistakes but not someone who holds the database. The owner wants a change to be noticed, the original shown, and a repair.

## Options considered

1. **A hash column on each entry.** Good: small. Bad: it shows that something changed, not what; whoever changes the row can calculate the hash again.
2. **A copy of each entry in the audit log.** Good: exists already as a chain. Bad: that chain has no key, so it can be calculated again too.
3. **A signed copy in a table of its own, chained, with the key outside the database.** Good: shows the original, finds changed, removed and inserted entries, and cannot be forged from the database. Bad: a key to keep safe; the ledger is stored twice.

## Decision

Option 3.

- **[C]** `Ledger.EntrySeal`, one row per entry, written by `LedgerPostingService` in the posting transaction and protected by the same triggers as the entry.
- **[R]** It holds the content as exact text (every field of the entry and its lines, with account and fund codes), a format version, the key's ID, the previous signature and the signature: HMAC-SHA256 over all of these.
- **[R]** The chain runs per building and fiscal year in the order of entry numbers. Posting already locks the year's counter, so the chain needs no lock of its own and two years can be posted at once.
- **[R]** The key comes from configuration (`Ledger__Seal__Keys`). It must not use the Data Protection keys, because those are in the database.
- **[R]** The nightly job records the last number and signature of each year in the application's log file, and the next run compares them. That finds entries removed from the end of a year.
- **[R]** Later columns, such as a project, make a new format version; older copies stay as they are.
- **[C]** Marking changed rows in answers and the repair come after release 1.0. The repair needs a narrow exception in the immutability triggers, designed then.

### As built (step 3.3a)

- The content is JSON with the IDs, account codes and fund codes. The check compares its fields, not the text, so a later JSON writer changes nothing.
- `Ledger__Seal__Keys` is one value with keys separated by commas, the first of which signs. A key's ID is derived from the key itself.
- The last number and signature of each year are logged, and also kept in `ledger-seal-heads.json` beside the log files: log files are deleted after 14 days and are not made to be read back.

## Consequences

Reports sum lines in the database and cannot check each one; they rely on the nightly job. A restore gives rows new IDs (ADR 0022): it verifies the copies in the backup first, then signs new ones, and audits that. Losing the key means earlier entries can no longer be proven, so the key belongs in the operator's backup, apart from the database's. Discarding a historical import (R-0015 FR-9) removes entries with their copies and has to leave an audit event that the check accepts; that is designed in M6.
