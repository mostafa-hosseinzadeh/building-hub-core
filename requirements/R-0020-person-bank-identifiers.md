# R-0020 — Bank identifiers of people

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0002, R-0010, R-0011, R-0013, R-0015, R-0019

## Problem

Statement rows name the other side of each transaction only by a card number, an account number, an IBAN (Sheba) or a name. The manager knows which resident, owner, contractor or company uses which card or account, but today matches each row by memory. Source: owner request with a real list, 2026-12-11 (the list itself is private and is not stored in the repository).

## Goal

The manager keeps the bank identifiers of the people the building deals with, and the system uses them to suggest who a bank transaction belongs to.

## Functional requirements

- **FR-1:** The manager must be able to add, edit and remove bank identifiers on a person: card number (16 digits), account number (digits), IBAN (`IR` followed by 24 digits) or name alias (text as it appears in statements).
- **FR-2:** Identifiers must be normalised before storing and matching: Persian and Arabic digits to Western, spaces, dashes and a trailing `.` removed, `IR` upper-cased, Arabic ي and ك to Persian ی and ک, repeated spaces collapsed.
- **FR-3:** Card numbers must pass the Luhn check and IBANs the ISO 13616 mod-97 check; a failure is a warning, not an error.
- **FR-4:** Each identifier must belong to exactly one person; one person may have many identifiers. The manager may move an identifier to another person explicitly, which is audited.
- **FR-5:** When a statement row or parsed message is reviewed, the system must look up its counterparty identifier and suggest the matching people, their tenures active on the transaction date, and their open obligations or pending claims; the manager confirms.
- **FR-6:** When the manager confirms a transaction for a person and the counterparty identifier is unknown, the system must offer to remember it for that person.
- **FR-7:** The manager must be able to import identifiers in bulk from an Excel sheet `PersonBankIdentifiers` (person reference code or name, identifier), both in the historical import (R-0015) and on its own at any time, with the same staging, validation and correction steps.
- **FR-8:** Bulk import must treat names that differ only by Arabic and Persian letter forms (ي/ی, ك/ک, ة/ه, ء variants) or spacing as the same person and show a warning; it must drop exact duplicate rows with a warning; and it must report an error when one identifier is mapped to people whose normalised names differ, so the manager fixes the list.
- **FR-9:** Full identifiers must be visible only to the active manager and the auditor; others (including past managers) see at most the last four characters.

## Acceptance criteria

- **AC-1 (FR-2):** Given the identifier `۶۰۳۷ ۹۹۱۲ ۳۴۵۶ ۷۸۹۰.`, when saved, then it is stored and matched as `6037991234567890`.
- **AC-2 (FR-5):** Given card `6219860000000018` linked to a person with an active residency tenure in apartment 7, when a deposit row from that card is reviewed, then apartment 7's resident tenure is the first suggestion.
- **AC-3 (FR-4):** Given a card already linked to one person, when the manager adds it to another person, then it is refused with `people.identifier_taken` unless they choose "move to this person".
- **AC-4 (FR-8):** Given one card listed for `علي رضايي` and for `علی رضایی` in an import, when validated, then both rows resolve to one person with a warning.
- **AC-4b (FR-8):** Given one card listed for `علی رضایی` and for `زهرا احمدی`, when validated, then an error `import.identifier_conflict` is shown on both rows.
- **AC-5 (FR-3):** Given IBAN `IR000000000000000000000000`, when saved, then a checksum warning is shown and saving is still allowed.
- **AC-6 (FR-9):** Given a past manager, when they open a person, then identifiers show only the last four characters.

(All values above are synthetic.)

## Non-functional requirements

- **NFR-1 (privacy and security):** Identifiers are personal financial data: never written to logs, masked in audit events, and included in the data export only when the admin includes them explicitly.
- **NFR-2 (encryption at rest, optional):** Setting `Security:BankIdentifiers:EncryptAtRest` (default `false`). When `true`, values are encrypted with ASP.NET Data Protection using a key ring on a separate mounted secret, and looked up through an HMAC-SHA256 of the normalised value with a key from configuration. Changing the setting runs a background job that converts existing rows; matching keeps working during the change.
- **NFR-3 (performance):** Matching a 1,000-row statement against 5,000 identifiers takes under 2 seconds.

## Constraints

- No identifier data from real buildings is stored in the repository, tests or documentation; tests use synthetic values.

## Assumptions

- Persons that are not owners or residents (contractors, utility companies) are recorded as people without tenures.

## Out of scope

- Verifying identifiers with banks; automatic posting without confirmation.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Owner request | Project owner |
| 2026-12-11 | One identifier per person; spelling variants merged, other conflicts are errors; encryption at rest optional | Owner decision | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
