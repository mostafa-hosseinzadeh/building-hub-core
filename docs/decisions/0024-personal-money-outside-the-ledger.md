# 0024 — Bank accounts: personal money outside the ledger, projects as labels

- **Status:** accepted
- **Date:** 2026-12-23
- **Deciders:** Project owner
- **Requirements:** R-0029, R-0031, R-0012, R-0013

## Context

The account of a building usually belongs to a person who may keep their own money in it, and the bank holds back a reserve that is theirs too. The bank's balance and the ledger then differ although nothing is wrong. Later, projects may have accounts of their own.

## Options considered

1. **Forbid personal use.** Good: bank and ledger are equal. Bad: it does not match how buildings work, and the system cannot enforce it.
2. **Post personal rows to the ledger, on an account of the holder.** Good: one balance. Bad: private money enters the building's books, reports, exports and backups for good, since entries are never deleted.
3. **Keep personal rows beside the ledger, with a running personal balance.** Good: the books hold the building's money only; little personal data is kept; misuse shows as a personal balance below zero. Bad: a second balance to keep right, which depends on complete statements.

For projects: funds per project, or a label on records and lines as for blocks (ADR 0023).

## Decision

Option 3. Building's money = bank balance − reserve − personal balance, and it is compared with the ledger balance of the money account. The system explains a difference and never posts an entry to remove it.

Journal lines of the bank and the cash box carry `MoneyAccountId` from release 1.0, because posted lines cannot be completed later. Personal rows live in `BankImport.BankTransaction` with the status `Personal`.

Projects are labels, not funds. They come after release 1.0 together with several accounts, as a nullable column: every earlier line has no project, so adding it later loses nothing.

## Consequences

The personal balance can be calculated for any past day from stored rows, so the figures for tenures can follow after release 1.0 and still cover earlier years. What is removed when a row is marked is lost, so whether its other party was known to the building is stored at that moment. A handover compares the building's money, not the raw bank balance, with the ledger.
