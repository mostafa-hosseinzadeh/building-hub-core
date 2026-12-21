# R-0024 — Tickets for managers and feedback from all users

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0023, R-0025, R-0026, ADR 0020, ADR 0021

## Problem

Several building actions can only be done by the administrator (route change, number release, reset codes for shared accounts, foreign backups, subscription questions), and users have no way to tell the operator what is wrong or missing. Source: owner's decision, 2026-12-14.

## Goal

Managers raise tickets to the administrator and follow them to an answer; every user can send feedback.

## Functional requirements

- **FR-1:** A manager (or incoming manager) must be able to open a ticket for their building, with a category, a subject, a message and up to 5 attachments (R-0017 rules). The categories are: route change, manual verification, account recovery, backup restore, subscription and payment, bug, other.
- **FR-2:** A ticket must have the states open, waiting for the manager, waiting for the administrator, resolved and closed, and a thread of messages. Both sides can reply; the manager can close, and can reopen within 14 days.
- **FR-3:** Typed tickets must carry the data the administrator needs and offer the action in the ticket, so that it is done and audited from there:
  - route change: the new route, checked against R-0023 FR-3;
  - manual verification: the building record and its mobile, for a person who cannot use the platform bot; the administrator verifies the number by hand after checking it outside the system (ADR 0021 point 2);
  - subscription: the payment claim (R-0026).
- **FR-4:** The administrator must see all tickets, with filters by state, category and building, and the age of the oldest unanswered ticket.
- **FR-5:** Every signed-in user must be able to send feedback (kind: idea, problem, praise; a message; optionally the page it concerns and a screenshot). It goes to the administrator; the sender sees their own feedback and any reply. Building data is not attached automatically.
- **FR-6:** Removed (2026-12-14): the administrator reads every building without a grant (R-0023 FR-5, R-0004 FR-3).
- **FR-7:** New tickets, replies and state changes must notify the other side in the app, and by email or a messenger bot where configured.

## Acceptance criteria

- **AC-1 (FR-3):** Given a route-change ticket, when the administrator approves it, then the route changes, the redirect is created (R-0023 FR-4), the ticket is resolved, and all three are audited.
- **AC-2:** Removed with FR-6.
- **AC-3 (FR-5):** Given a resident, when they send feedback, then they see it in their list and cannot see anyone else's.

## Non-functional requirements

- **NFR-1:** Ticket and feedback text is user input: stored as plain text, shown escaped, attachments scanned like other uploads (R-0017).

## Assumptions

- **[A]** Feedback from owners and residents goes to the administrator, not to their manager; residents' requests to their manager stay outside the app for now.

## Out of scope

- SLA timers, ticket assignment to several administrators, a public status page.
- Requests from owners and residents to their own manager: they contact the manager outside the app (owner's decision, 2026-12-14).

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-14 | Created as draft | Owner's decision | — |
| 2026-12-14 | Owner's answers recorded; status agreed | Owner's review | Project owner, 2026-12-14 |
| 2026-12-14 | FR-1 "support access" category, FR-6 and AC-2 removed | The administrator reads every building, read-only (owner's decision at the start of step T.2) | Project owner, 2026-12-14 |
| 2026-12-19 | FR-1 and FR-3: "number release" replaced by "manual verification"; attachments (FR-1) and the feedback screenshot (FR-5) wait for the upload pipeline of M2; the subscription ticket's payment claim and action come with step T.5; FR-7 in the app by unread marks, in the platform bot and by email | The manager releases a number in the building (R-0023 FR-7); the upload pipeline and payment claims come later (owner's decisions at the start of step T.4) | Project owner, 2026-12-19 |
| 2026-12-21 | Proposed with step 2.3, for the owner's review: every message of a ticket, of either side, may carry up to 5 attachments, not only the first (FR-1) | Choice made while building step 2.3 | — |
