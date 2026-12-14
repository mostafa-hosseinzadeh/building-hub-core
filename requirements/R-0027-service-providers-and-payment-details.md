# R-0027 — Service providers and their payment details

- **Status:** draft
- **Owner:** Project owner
- **Related:** R-0012, R-0020, R-0005, R-0023, ADR 0020, ADR 0021

## Problem

Buildings pay people and companies for services (plumber, cleaner, elevator company, gardener), and the manager pays expenses personally and is reimbursed. Today the payee of an expense is free text (R-0012 FR-1), so contact and payment details are typed again for every payment and are lost at handover. Source: owner's decision, 2026-12-14.

## Goal

Managers keep the contact and payment details of the people and companies their building pays, find them again quickly, and pay the right account. Every manager records their own payment details for reimbursements.

## Functional requirements

- **FR-1:** The manager must be able to record a service provider: kind (individual or company), name, service categories (for example plumbing, electrical, elevator, cleaning, gardening, security, other), contact phone, address and notes.
- **FR-2:** An **individual** provider must be identified by their phone number (international form, as accounts are; ADR 0021) and an optional reference identity (national code). Finding an individual is by exact phone number or exact national code only, never by name across buildings. Adding one does not create, change or link a central account.
- **FR-3:** A **company** provider must be found by name in a shared company directory that all managers can search (at least 3 characters; Persian and Arabic letter forms and spacing ignored, as R-0020 FR-8). A manager can pick a listed company or add a new one. Duplicate companies are accepted; the administrator can merge them.
- **FR-4:** Shared company records must hold only the name, the national ID (شناسه ملی) when known, and the public phone and address. Everything else, including payment details, contacts at the company and notes, belongs to the building that recorded it.
- **FR-5:** The manager must be able to keep payment details for each provider: IBAN, card number, account number with bank, and the account holder's name. Details are normalised and checked as in R-0020 FR-2 and FR-3, and one is marked as default. Payment details are per building: a change by one building never changes what another building pays.
- **FR-6:** An expense (R-0012 FR-1) must be able to name a provider and the payment detail used. The detail is copied onto the expense when it is recorded, so later edits do not change past payments. Free-text payees remain possible for one-off payments.
- **FR-7:** Each manager must record their own payment details when their term starts (R-0005). Until they do, expenses paid by the manager personally and reimbursements are refused with `treasury.manager_payment_details_required`. Payment details never pass from one manager to the next; each new manager adds their own.
- **FR-8:** Adding or changing payment details must require step-up TOTP, be audited with the old and new values masked, and show a notice to the auditor for 30 days. A warning must be shown when a provider's payment detail equals the manager's own or a member's.
- **FR-9:** The manager must see a provider's payment history: expenses, dates, amounts, and the payment details used.
- **FR-10:** Full payment details must be visible only to the active manager and the auditor; others, including past managers, see at most the last four characters (as R-0020 FR-9). A past manager keeps masked access to their own details for their term's reimbursements.

## Acceptance criteria

- **AC-1 (FR-3):** Given a company «شرکت آسانسور نمونه» recorded by building A, when the manager of building B searches «آسانسور نمونه», then the company is listed with its name and national ID, and none of A's payment details or notes.
- **AC-2 (FR-5, security):** Given building A changes the IBAN it keeps for a shared company, when building B opens the company, then B's IBAN is unchanged.
- **AC-3 (FR-7):** Given a new manager without payment details, when they record an expense paid personally, then it is refused with `treasury.manager_payment_details_required`.
- **AC-4 (FR-6):** Given an expense paid to a provider's IBAN, when the provider's IBAN is later changed, then the expense still shows the IBAN used.
- **AC-5 (FR-2, privacy):** Given an individual recorded by building A, when the manager of building B searches by their name, then nothing is found.

## Non-functional requirements

- **NFR-1 (privacy and security):** Payment details follow R-0020 NFR-1 and NFR-2: never logged, masked in audit events, encryption at rest by the same setting.
- **NFR-2 (performance):** Company search answers within 300 ms with 50,000 companies.

## Assumptions

- **[A]** "Reference identity" of an individual is the national code; it is optional because many providers will not give it.
- **[A]** A provider may also be an owner or resident of the building; the manager links the provider to that person explicitly, never by matching.

## Out of scope

- Checking an IBAN's holder name with a bank or an inquiry service (an external, often paid, integration); bank transfer files; provider ratings; contracts and purchase orders.

## Open questions

- Shared company directory across all buildings (as written), or one per building?
- Should the shared directory also hold individuals found by exact phone or national code, so their name is filled in, or keep individuals per building only (as written, for privacy)?

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-14 | Created as draft | Owner's decision: keep providers' contact and payment data | — |
