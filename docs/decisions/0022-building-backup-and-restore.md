# 0022 — Building backups made and restored by the manager

- **Status:** proposed (the owner's direction of 2026-12-14; the mechanisms below await the owner's acceptance)
- **Date:** 2026-12-14
- **Deciders:** Project owner
- **Requirements:** R-0025, R-0016, R-0017, R-0019
- **Supersedes:** ADR 0011 in part (in-app backup and restore were out of scope; whole-installation backups stay with the host)

## Context

The owner decided that the manager can back up and restore their building, see the list of backups, download them and upload one. Several buildings now share one database (ADR 0020), so an engine-level dump cannot serve one building. Posted journal entries and audit events are never updated or deleted, so a restore cannot overwrite them in place. A backup that is uploaded is input from outside, and it could try to write into other buildings or into central accounts.

## Options considered

1. **Logical backup of one tenant, restore into a fresh tenant that then takes over the route** — Good: immutability is kept; the old state stays available; works on both engines and on shared hosting. Bad: the restore needs ID remapping and takes as long as an import.
2. **Restore in place by deleting the tenant's rows** — Bad: breaks the append-only rules of the ledger and the audit log.
3. **Engine dumps** — Bad: not per tenant; not possible on shared hosting.

## Decision

Option 1.

- **[R]** A backup is a ZIP holding:
  - a manifest: format version, app version, tenant route, time, row counts, the audit chain head;
  - one JSON Lines file per table, holding the tenant's rows only;
  - the tenant's stored files;
  - an HMAC-SHA256 signature over the manifest and the file hashes, with a key of the installation.
- **[R]** Central accounts are not in the backup. People keep their own data. Memberships are written as phone numbers and roles, and they become pending invitations on restore (ADR 0021), so a backup can never create or take over an account.
- **[R]** A restore never touches the live tenant:
  1. The backup is checked: signature, format version, row counts, references, and the audit chain must verify.
  2. Its rows are loaded with new IDs into a new tenant in state `Restoring`.
  3. The manager confirms with TOTP.
  4. The new tenant takes over the route, and the old one becomes `Archived`: read-only, and kept for the retention period.
  5. Every step is audited, in both tenants' chains and the platform chain.
- **[R]** An uploaded backup must carry this installation's signature. A backup from another installation, or an edited one, is restored only by the administrator, as a new building, after review.
- **[R]** Backups are made on demand and by a nightly job, where the hosting profile allows it. They are stored in file storage under the tenant. Retention and size quotas are set by the administrator; the defaults are 7 daily and 4 weekly copies. Downloads are logged and need step-up TOTP.
- **[C]** The host still backs up the whole database and file storage (ADR 0011 runbook); a building backup does not replace it.

## Consequences

Easy: a manager can recover from their own mistakes, move a building to another installation (through the administrator), and keep their own copies. Harder: the backup format becomes an interface with versions and tests; restore is the riskiest feature and gets round-trip tests on both engines, plus tests with tampered and foreign files; storage use grows.
