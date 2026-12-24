# 0027 — The platform's operators are trusted: no encryption of stored data, no ledger seal

- **Status:** accepted
- **Date:** 2026-12-24
- **Deciders:** Project owner
- **Requirements:** R-0016, R-0020, R-0025, R-0027, R-0030
- **Supersedes:** ADR 0025

## Context

Bank numbers could be encrypted in the database (R-0020 NFR-2), backups and exports were to be encrypted, and every posted entry was to get a signed copy (R-0030, ADR 0025). All of these protect against someone who reaches the database or the server's storage directly. Only the people who run the platform's infrastructure do, and the owner trusts them.

## Options considered

1. **Keep the protections.** Good: they also help when a copy of the database leaks. Bad: keys to keep and back up, whose loss loses data or proof; a second form of every bank number; a copy of the whole ledger; more settings, jobs and tests.
2. **Trust the operators and remove them.** Good: fewer secrets and moving parts. Bad: whoever holds a copy of the database or of a backup reads the bank numbers, and a change made directly in the database is noticed only when it breaks a rule of the ledger.

## Decision

Option 2, by the owner.

- **[C]** Bank numbers are stored as plain text. Masking by role, masked audit events, TOTP for changes and the auditor's notice stay (R-0027 FR-7, FR-9): they protect against users, not operators.
- **[C]** Building backups and data exports are not encrypted. Export files open in Excel.
- **[C]** Posted entries get no signed copy; R-0030 is withdrawn.
- **[C]** The messenger bot's token, proxy and webhook secret stay encrypted in the platform settings.

What does not change: password hashes, sign-in cookies, HTTPS and FTPS; the triggers that refuse changes of posted entries and audit events; the audit hash chain; the nightly consistency check; and the signature of building backups (ADR 0022), which checks files that users upload.

## Consequences

Backups of the database and of file storage hold readable personal and bank data, so the operator restricts who can read them. If the seal is wanted later, entries posted before then cannot be proven.
