# R-0031 — Projects and several bank accounts

- **Status:** agreed, for after release 1.0
- **Owner:** Project owner
- **Related:** R-0007, R-0008, R-0010, R-0012, R-0014, R-0028, R-0029, ADR 0023, ADR 0024

## Problem

Owners pay for large works, such as repairing the roof or buying a water tank and pump, and often collect that money in an account of its own. Release 1.0 has one active bank account and no way to follow the money of one work. Source: owner's request, 2026-12-23.

## Goal

The manager follows what each project collected, spent and has left, with or without a bank account of its own, while the building keeps one set of books.

## Functional requirements

- **FR-1:** The manager must be able to create a project for the whole building or for one block, with a name, a description, an optional decision (R-0006) and an optional budget, and close it.
- **FR-2:** A charge line, an expense and other income may name a project. A project of a block takes records of that block only.
- **FR-3:** A building must have one active charges account and may have more accounts for projects, each with the details and checks of R-0029. A project uses an account of its own or the charges account; the charges account may also hold owner costs.
- **FR-4:** Funds must stay shared; a project is a label on records and journal lines, like a block. The system must show for each project what was charged, collected, spent and is left, and for each account whose money it holds.
- **FR-5:** A payment must be recorded in the account it arrived in. When that is not the project's account, the system must propose a transfer. One bank transfer may settle debts of several projects (R-0010 FR-4).
- **FR-6:** A project with money left can be closed only after the manager decides what happens to it: refund, another project, or a fund, with a decision where money moves between funds (R-0007 FR-8).
- **FR-7:** Owners of the apartments a project targets must see its details. Everyone else sees its totals, unless the manager opens the details of that project to them.
- **FR-8:** The manager must be able to choose the fund that receives the bank interest of an account (in release 1.0 with each interest record, R-0012 FR-3).

## Acceptance criteria

- **AC-1 (FR-1, FR-7):** Given a roof project of block A, when a resident of A or an owner of block B opens it, then they see its totals only; an owner of A sees every expense; after the manager opens it, all three see every expense.
- **AC-2 (FR-3, FR-4):** Given a project with its own account, when 10,000,000 IRR is collected and 4,000,000 spent, then the project has 6,000,000 left, equal to the ledger balance of its account, and the charges account is unchanged.
- **AC-3 (FR-5):** Given a project payment that arrived in the charges account, when it is recorded, then the debt is settled, the charges account shows it holds money of the project, and a transfer is proposed.
- **AC-4 (FR-6, error):** Given a project with 2,000,000 IRR left, when the manager closes it without a choice, then it is refused with `treasury.project_has_money`.

## Constraints

- Records of release 1.0 have no project, and stay so.
- One manager and one set of books per building.

## Out of scope

- Funds per project; contracts, tenders and progress of works.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-23 | Created, for after release 1.0 | Owner's request and answers | Project owner, 2026-12-23 |
