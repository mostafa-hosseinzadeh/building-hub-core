# 0004 — Double-entry ledger with funds, whole rials, immutable entries

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0007, R-0008, R-0010, R-0011, R-0012

## Context

Finance is the top priority. Owner money, resident money and reserves must stay separate, every balance must be explainable, and verification must never disagree with accounting.

## Options considered

1. **Double-entry ledger, every line tagged with a fund, balanced per fund; whole rials as 64-bit integers** — Good: standard reports, per-fund integrity. Bad: more design work than a simple cash book.
2. **Simple income and expense book** — Bad: no balance sheet, weak audit, easy to become inconsistent.
3. **Decimal amounts** — Bad: the rial has no subunit; decimals invite rounding errors.

## Decision

Option 1 with four funds (Owner, Resident operating, Reserve, Shortfall coverage reserve), no loans between funds, all postings through one LedgerPostingService in the same transaction as the business record, immutable posted entries corrected by reversals, gap-free numbering per fiscal year.

## Consequences

Forms must hide debits and credits from users. Database triggers back up the per-fund balance and immutability rules. Moving money between funds requires a decision record.
