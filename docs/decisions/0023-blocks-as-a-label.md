# 0023 — Blocks as a label on records, with shared funds

- **Status:** accepted
- **Date:** 2026-12-22
- **Deciders:** Project owner
- **Requirements:** R-0028, R-0001, R-0006, R-0008, R-0012, R-0014

## Context

Buildings with several blocks have costs that only one block pays. R-0001 excluded blocks as accounting units. Charges and expenses are built in M3, so the model has to be settled before them.

## Options considered

1. **Funds per block.** Good: strict separation. Bad: four more funds for each block, closing entries and reports for each, and a decision for every move between blocks, while all the money is in one bank account.
2. **A block label on records and journal lines, funds shared.** Good: small change, one set of books, balances per block still available. Bad: nothing stops a block from spending another's money; the system only warns.
3. **A label on charges and expenses only.** Good: smallest. Bad: nobody sees whether the money collected for a block is still there.
4. **Each block as its own building (tenant).** Good: no change. Bad: shared costs cannot be split across blocks, and there would be several managers and bank accounts.

## Decision

Option 2. `Building.Block` is a table of the building; every apartment has a `BlockId`. On records and on `Ledger.JournalLine`, `BlockId` is null for the whole building. Entries balance per fund as before, not per block. A reversal copies the label. A block's balance in a fund is its labelled income less its labelled expenses, over all years; closing entries and their reversals carry no label and are not counted, so closing a year does not change it.

Option 4 remains right for a block with its own manager or bank account.

## Consequences

The column joins `Ledger.JournalLine` before any deployment, so nothing is converted. Reports have to state that a block's balance is a share of shared money, not a bank balance. If strict separation is ever needed, funds per block can be added from the labels.
