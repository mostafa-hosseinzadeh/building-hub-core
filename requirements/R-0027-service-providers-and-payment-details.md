# R-0027 — Service providers and their payment details

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0012, R-0020, R-0005, R-0023, ADR 0020, ADR 0021

## Problem

Buildings pay people and companies for services such as cleaning, elevator servicing, water, electricity and plumbing. The manager also pays some expenses personally and is reimbursed. Today the payee of an expense is free text (R-0012 FR-1), so contact and payment details are typed again for every payment and are lost at handover. Source: owner's decision, 2026-12-14.

## Goal

Managers keep the contact and payment details of the parties their building pays, find them again quickly, and pay the right account. Every manager records their own payment details for reimbursements.

## Functional requirements

- **FR-1:** A service provider must be a party linked to the building (ADR 0021) and marked with one or more service categories. The categories are: cleaning, elevator servicing, water services, electricity services, gas services, plumbing, heating and cooling, gardening, security, waste collection, repairs and construction, and other. The administrator can add categories, and categories have fa and en names.
- **FR-2:** An individual provider must be a Real party of the building, with an optional mobile and national code (ADR 0021): each building keeps its own record, linked to a verified person only when that person accepts. A provider may also be an owner, resident, manager or auditor; it is one party with several roles. The mobile lookup of R-0023 FR-6 applies when the manager enters a mobile.
- **FR-3:** A company provider must be a Legal party kept in the building: name, optional national ID (شناسه ملی), phone, address and contact people. The manager finds companies by name within their building; Persian and Arabic letter forms and spacing are ignored, as in R-0020 FR-8. Duplicates are accepted, and the manager can merge them.
- **FR-4:** The manager must be able to keep payment details for each provider: IBAN, card number, account number with bank, and the account holder's name. Details are normalised and checked as in R-0020 FR-2 and FR-3, and one is marked as default. Payment details belong to the building's link to the party: a change by one building never changes what another building pays.
- **FR-5:** An expense (R-0012 FR-1) must be able to name a provider and the payment detail used. The detail is copied onto the expense when it is recorded, so later edits do not change past payments. Free-text payees remain possible for one-off payments.
- **FR-6:** Each manager must record their own payment details for the building when their term starts (R-0005). Until they do, expenses paid by the manager personally and reimbursements are refused with `treasury.manager_payment_details_required`. Payment details never pass from one manager to the next; each new manager adds their own.
- **FR-7:** Adding or changing payment details must require step-up TOTP and be audited, with the old and new values masked. It must show a notice to the auditor for 30 days. A warning must be shown when a provider's payment detail equals the manager's own or a member's. Making a detail the default, deleting one, and merging two companies or a record with payment details need the same code.
- **FR-8:** The manager must see a provider's payment history: expenses, dates, amounts and the payment details used, and must be able to list providers by category.
- **FR-9:** Full payment details must be visible only to the active manager and the auditor; others, including past managers, see at most the last four characters (as R-0020 FR-9). A past manager keeps masked access to their own details for their term's reimbursements.

## Acceptance criteria

- **AC-1 (FR-2):** Given an individual provider recorded in building A, when the manager of building B adds a provider with the same mobile, then B gets its own record, and none of A's payment details, notes or roles are shown.
- **AC-2 (FR-3):** Given a company recorded in building A, when the manager of building B searches its name, then nothing is found.
- **AC-3 (FR-4, security):** Given buildings A and B both pay the same individual, when A changes the IBAN it keeps for them, then B's IBAN is unchanged.
- **AC-4 (FR-6):** Given a new manager without payment details, when they record an expense paid personally, then it is refused with `treasury.manager_payment_details_required`.
- **AC-5 (FR-5):** Given an expense paid to a provider's IBAN, when the provider's IBAN is later changed, then the expense still shows the IBAN used.

## Non-functional requirements

- **NFR-1 (privacy and security):** Payment details follow R-0020 NFR-1: never logged, and masked in audit events.

## Out of scope

- Checking an IBAN's holder name with a bank or an inquiry service; bank transfer files; provider ratings; contracts and purchase orders.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-14 | Created as draft | Owner's decision: keep providers' contact and payment data | — |
| 2026-12-14 | Individuals shared as Real parties identified by mobile (national code optional); companies kept per building; payment details per building; status agreed | Owner's answers | Project owner, 2026-12-14 |
| 2026-12-22 | FR-2, AC-1: individuals are the building's own records, not shared | Revised ADR 0021; owner's decisions on the steps of M3 | Project owner, 2026-12-22 |
| 2026-12-23 | FR-7: the code also for the default, deletion and merges, as proposed with the prototypes (question 12). Choices of step 3.2: the first detail is the default, and the default is deleted only as the last one; a manager's own details belong to their term; the warning also names past managers and other providers with the number; the administrator sees masked numbers; an account number has 5 to 24 digits, and its bank is text until the list of banks comes (R-0029) | Step 3.2 | Project owner, 2026-12-23 (merge of PR #42) |
| 2026-12-23 | FR-3's letter normalisation applies to all stored free text and to every search, digits included; half-spaces stay in stored text and match a space in searches | Owner's request on review of step 3.2 | Project owner, 2026-12-23 (half-spaces: merge of PR #42) |
| 2026-12-23 | Choices of step 3.3: an expense takes the provider's default detail unless another is chosen, and none when paid in cash; a manager's own details are needed for a cash reimbursement too, and an earlier term is paid to its own details | Step 3.3 | Project owner, 2026-12-23 (merge of PR #43) |
| 2026-12-24 | NFR-1: no encryption at rest | Owner's decision: the platform's operators are trusted (ADR 0027) | Project owner, 2026-12-24 |
| 2026-12-25 | With step 3.6, choices for the owner's review: (1) wrong check digits warn while the number is typed, and the same number elsewhere in the building is shown after saving; (2) a new provider who is a person of the building already is chosen from its records, so there is no second record; (3) the provider's page merges another company into the open one; (4) the list leaves out the prototype's column "Paid this year", which the API does not give; the provider's page has the total of all payments | Client pages of step 3.6 | Proposed; accepted with the merge of the step's pull request |
