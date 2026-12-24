# R-0029 — The building's bank account and its holder's personal use

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0005, R-0011, R-0012, R-0013, R-0014, R-0020, R-0031, ADR 0024

## Problem

The account a building uses usually belongs to a person, who may also use it for their own money. The bank keeps a small amount from the day the account is opened, and that amount is the holder's too. So the bank's balance alone does not say how much of the money is the building's, and a shortage can go unnoticed. Source: owner's request, 2026-12-23.

## Goal

The manager and the auditor see at any time how much of the bank balance is the building's, whether it equals the ledger, and whether building money was used personally. Personal use is allowed; it is made visible instead of forbidden.

## Terms

- **Reserve:** what the bank keeps from the opening of the account and does not pay out. It belongs to the holder. The bank freezes nothing later.
- **Withdrawable balance:** bank balance − reserve.
- **Personal balance:** the holder's own withdrawable money in the account: its opening amount, plus personal deposits, less personal withdrawals, adjusted by FR-8.
- **Building's money:** bank balance − reserve − personal balance.
- **Shortage:** the amount by which the personal balance is below zero.

## Functional requirements

Release 1.0:

- **FR-1:** The building's bank account must hold: bank, account number, branch name and code, the name or names of its holders, IBAN, card number, and reserve. Bank, account number and a holder are required.
- **FR-2:** Banks must come from a list of the installation, seeded with the banks of Iran and the largest reserve of each: 1,000,000 IRR by default. The reserve of an account is between zero and its bank's maximum.
- **FR-3:** An IBAN or card number with wrong check digits must be refused, unlike those of other people (R-0020 FR-3), because others pay into this account.
- **FR-4:** Adding an account or changing its details must require step-up TOTP, be audited with the numbers masked, and show the auditor a notice for 30 days.
- **FR-5:** Every journal line of the bank or the cash box must name its money account, so that each account's ledger balance stays known after the account is replaced.
- **FR-6:** When an account is added, the manager must enter the bank balance of that day and how much of it is the building's. The rest, less the reserve, is the opening personal balance. The building's part of the account in use on the start day of the books must equal the funds' opening money in the bank (R-0032 FR-4).
- **FR-7:** The manager must be able to mark an imported bank row as personal, with a reason from a list: own income, transfer out, fee, repayment, other. A personal row is never posted to the ledger. The fee of a personal transfer is personal too.
- **FR-8:** The manager must be able to give part of the holder's personal balance to the building as a payment of a tenure (R-0011), at most what is there. The personal balance falls by that amount without a bank row. In the same way, a reimbursement of the manager may stay in the account and raise the personal balance.
- **FR-9:** Of a personal row the system must keep only date and time, amount, direction, balance after, reason, and whether the other party was a known person or provider of the building (R-0020, R-0027). The bank's text and the other party are removed when the row is marked, and an uploaded statement file is not kept once its rows are read. Rows not yet reviewed are shown to the manager only.
- **FR-10:** The system must show the manager and the auditor the bank balance, the reserve, the withdrawable balance, the personal balance and the building's money, and compare the building's money with the ledger balance of the account. A difference is shown with its likely causes: rows not reviewed, records without a bank row, and gaps in the statements. The system must never post an entry to remove it.
- **FR-11:** When the personal balance is below zero, the manager and the auditor must see the shortage and since when. It ends when the holder pays into the account and the deposit is marked personal.
- **FR-12:** These figures must state the date up to which statements are imported and whether rows are missing.
- **FR-13:** The page of the account must advise keeping it for the building only, and for residency costs only where owner costs are large.
- **FR-14:** The auditor must be able to see every personal row as kept by FR-9.

After release 1.0:

- **FR-15:** Tenures must see an account page: the account's details for paying into it, and its transactions from the ledger. Expenses are shown in full, their own payments in full, and the payments of others as monthly totals only, so that nobody can tell who has not paid (R-0014 FR-6). Other blocks follow R-0028 FR-10.
- **FR-16:** Tenures must see, per fiscal year and manager, the net personal shortage at the end and the number of personal rows. Also the largest shortage and the number of days with one, because a yearly net hides money taken and returned within the year. A personal balance above zero is shown as "no shortage", without its amount.
- **FR-17:** Personal rows whose other party was known to the building must be flagged to the auditor.
- **FR-18:** The administrator must be able to manage the banks: names, largest reserve, IBAN code, card prefixes and the format of account numbers, several of each where a bank has them. The formats are hints in the form, and the system checks that the IBAN, card and account number are of the chosen bank. A mismatch is a warning, not a refusal, because cards of merged banks can keep their earlier prefixes.
- **FR-19:** Everyone who pays into the account must be notified when its details change.
- **FR-20:** An account in the name of an outgoing manager must be emptied and replaced at handover (R-0005). A shortage is repaid before, or recorded as that manager's debt.
- **FR-21:** Money received or sent by mistake must be recorded as to be returned or to be recovered, each return linked to its original, and the open ones listed. A return to another account than the sender's gives a warning, because it is a common fraud. Until then the manager uses adjusting entries (R-0007 FR-9).

## Acceptance criteria

Release 1.0:

- **AC-1 (FR-10):** Given a bank balance of 101,000,000 IRR, a reserve of 1,000,000 and a personal balance of 20,000,000, when the ledger balance of the account is 80,000,000, then the building's money is 80,000,000, the withdrawable balance is 100,000,000 and the difference is zero.
- **AC-2 (FR-7, FR-11):** Given a personal balance of 100,000 IRR, when a personal withdrawal of 100,000 and its fee of 6,000 are marked, then a shortage of 6,000 is shown to the manager and the auditor, and the ledger is unchanged; when a deposit of 6,000 is marked personal, then the shortage has ended.
- **AC-3 (FR-3, error):** Given an IBAN with wrong check digits, when the account is saved, then it is refused with `treasury.iban_invalid`.
- **AC-4 (FR-2, error):** Given a bank whose largest reserve is 1,000,000 IRR, when an account with a reserve of 1,000,001 is saved, then it is refused with `treasury.reserve_too_large`.
- **AC-5 (FR-9, security):** Given a row marked personal, when any user reads it or the audit log, then neither the bank's text nor the other party is there.
- **AC-6 (FR-8):** Given a personal balance of 5,000,000 IRR, when the manager gives 3,000,000 of it as a payment of their own tenure, then the tenure is credited, the personal balance is 2,000,000 and the difference to the ledger is unchanged; giving 3,000,000 again is refused with `treasury.personal_balance_too_low`.
- **AC-7 (FR-7):** Given a bank row matched to a payment, when the manager marks it personal, then it is refused until the match is undone.
- **AC-8 (FR-5):** Given an account replaced by another, when the ledger is read, then the balance of each is known separately and the old one is zero.

After release 1.0:

- **AC-9 (FR-16):** Given a manager who took 50,000,000 IRR and returned it three months later in the same year, when a resident opens the figures, then the net is zero, and the largest shortage is 50,000,000 with its days.
- **AC-10 (FR-15, security):** Given a resident of apartment 5, when they open the account's transactions, then the payment of apartment 8 appears only within a monthly total.

## Non-functional requirements

- **NFR-1 (privacy):** The account's full numbers are never logged and are masked in audit events.

## Constraints

- The system cannot prevent personal use or know the truth of a reason; it shows what the statements prove. The figures are only as complete as the imported statements.
- Personal money never enters the ledger (ADR 0024).

## Out of scope

- A personal balance per joint holder; asking a bank for a balance or a holder's name.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-23 | Created: account details, reserve, personal use, reconciliation; split between release 1.0 and later | Owner's request and answers | Project owner, 2026-12-23; items marked [Proposed] on review |
| 2026-12-23 | Items marked [Proposed] accepted; marks removed | Merge of the pull request without comments (PR #41) | Project owner, 2026-12-23 |
| 2026-12-23 | FR-2: 29 banks from the central bank's list; Persian names as listed, English names partly from Wikipedia. FR-4: the code also for adding the account (question 12 of the M3 prototypes). FR-6: opening balances are kept with the account and not posted to the ledger | Step 3.3 | Project owner, 2026-12-23 (merge of PR #43) |
| 2026-12-24 | FR-6: the opening balance and the funds' opening money agree | R-0032 | Project owner, 2026-12-24; items marked [Proposed] on review |
