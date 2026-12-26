# API

Status: accepted in planning, 2026-12-11. Decision: ADR 0010.

## Routes

`/api/buildinghub/v1/{area}/{resource}[/{id}][/{action}]` (API-03). Long URL style: reads use query strings (API-01); no personal data or secrets in URLs.

Areas: `building`, `people`, `access`, `rules`, `ledger`, `charges`, `payments`, `treasury`, `bankimport`, `handover`, `reports`, `files`, `importing`, `exports`, `system`.

The data of one building is under its route (ADR 0020): `/api/buildinghub/v1/buildings/{route}/{area}/...`, for example `GET buildings/sample-tower/people/parties`. The building is resolved before authorization; a building that does not exist or that the caller holds no role in answers 404 `tenancy.building_not_found`, so routes cannot be probed. The administrator enters every building read-only; a suspended building is read-only for its members during its read-only period (default 30 days; `POST platform/buildings/{id}/suspension` changes it) and then answers them 403 `tenancy.building_suspended`, whose problem carries the suspension's `reason`; in an archived building, in a suspended one during its read-only period, and for the administrator without a role there, every POST answers 403 `tenancy.building_read_only`. Once a building's subscription is unpaid past the grace days, every POST of its members answers 402 `billing.subscription_inactive`, except the manager's subscription claims and tickets (R-0026 FR-8). An old route answers 308 to the same path under the building's current route until the administrator removes the redirect (pages answer 301; R-0023 FR-4). `GET buildings/{route}/access/session` gives the caller's roles there, for a suspended building its `statusReason` and `readOnlyUntil`, and, in `subscription`, the subscription banner: for the manager from 14 days before the end and in grace, for every member once unpaid. Sign-in, the own account, the session (which lists the caller's buildings, those without a route included, by id), the installation wizard (`POST setup`), building creation (`access/buildings`), the manager's first route (`POST access/buildings/{id}/route`) and the platform's administration (`access/users`, `access/role-assignments`, `access/person-merges`, `platform/buildings`, `platform/settings`, `platform/bot`, `platform/tickets`, `platform/feedback`, `platform/billing`), each user's own feedback (`access/feedback`, `access/support/summary`) and the platform bot's webhook (`messengers/{provider}/updates/{secret}`) stay outside any building.

## Methods

Only GET and POST (API-02). GET reads; POST commands, named by action:

| Example | Purpose |
| --- | --- |
| `GET payments/claims?status=submitted&sort=createdAt&dir=desc&page=1&pageSize=50` | List claims |
| `POST payments/claims` | Submit a claim |
| `POST payments/claims/{id}/approve` | Approve (body: approvedAmount, reason, allocations) |
| `POST payments/claims/{id}/reject` | Reject (body: reason) |
| `POST charges/batches/{id}/preview` | Calculate shares (no posting) |
| `POST charges/batches/{id}/issue` | Issue |
| `POST charges/batches/{id}/reverse` | Reverse (body: reason) |
| `GET reports/statements/{tenureId}?format=png` | Statement as PNG, PDF, text or CSV |
| `POST importing/batches/{id}/validate` | Validate an import |
| `POST handover/handovers/{id}/accept` | Accept a handover |

## Session

The client reads `GET access/session` first: it says whether the user is signed in, their roles, whether TOTP enrolment is pending, whether setup is still needed, and gives the antiforgery token for the `X-CSRF` header of every POST. Login is `POST access/session/login` (user name or phone number and password), answered with `SignedIn`, `TotpRequired` (then `POST access/session/totp` with a code or a recovery code) or `TotpEnrolmentRequired` (then `POST access/account/totp/setup` and `.../enable`). `approvalInBot` in the answers of the login and of the session says that the user can approve in the bot instead of entering a code (see "Approval in the bot"). The token changes with the identity, so the client reads the session again after each of these and after `POST access/session/logout`. A fresh installation is set up with `POST building/setup`. The session also carries the user's display preferences (null values follow the building), whether "forgot password" can send email, and `verificationRequired` with the platform bot's `botLink`: once the bot is set up, an account whose mobile is not verified enters no building (409 `tenancy.verification_required`) until it verifies in the bot (ADR 0021 point 2).

## Accounts

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET`/`POST access/account/preferences` | signed in | Language, currency unit, digits, calendar (R-0003 FR-6) |
| `POST access/account/password` | signed in | Change the password with the current one |
| `POST access/password/forgot` | anyone | Email a reset link; always 202, 409 `access.email_reset_unavailable` without email |
| `POST access/password/reset` | anyone | New password with the emailed link's user id and token |
| `POST access/password/redeem` | anyone | New password with a reset code |
| `GET access/users`, `GET access/users/{id}` | administrator | Accounts; `personId` is the verified person who owns one, null while its mobile is not verified |
| `POST access/users/{id}/reset-code` | administrator | Reset code, which also sets the first password of an account created by verification (R-0003 FR-5, FR-10, revised) |
| `POST access/persons/verify` | administrator | Manual verification of a mobile after checking it outside the system (ADR 0021 point 2): verifies the named account, or the account holding the number, or creates one without a password; 409 `identity.mobile_already_verified`, `identity.account_already_verified` |
| `GET`/`POST access/role-assignments`, `POST access/role-assignments/{id}/end` | administrator | Administrator roles, to accounts (R-0004 FR-3) |
| `POST access/users/{id}/building-limit` | administrator | The account's own limit on buildings it may create (`maxBuildings` 0 to 1000, or null to follow `platform/settings`' `maxBuildingsPerUser`, default 3) |
| `GET access/person-merges?status=Pending` | administrator | Merges the person confirmed in the bot: the kept (old) and merged (new) person with mobile, account and number of buildings |
| `POST access/person-merges/{id}/approve`, `.../refuse` | administrator | Approve: the old account keeps its credentials and roles and takes the new mobile; the new person's records, memberships, management terms, role assignments and messenger links move to it (a record of a building where the old person is linked already is unlinked for the manager to merge); the new person and account are kept, locked. Refuse changes nothing. Both tell the person in the bot; 409 `identity.merge_not_open` |
| `GET access/buildings/allowance` | signed in with TOTP done | Whether the user verified their mobile, how many buildings they created and may create |
| `POST access/buildings` | signed in with TOTP done, verified | Creates a building (`BuildingSetup`); the user becomes its manager and the session is refreshed, so TOTP enrolment follows (R-0023 FR-2); 409 `tenancy.verification_required` (AC-13), `tenancy.building_limit`, `tenancy.route_taken`; 403 `tenancy.administrator_creates_none` |
| `GET access/invitations` | signed in, verified | The verified person's invitations: building, route, roles, the recorded name, `Open` or `AwaitingConfirmation`; 409 `tenancy.verification_required` before verification |
| `POST access/invitations/{partyId}/accept`, `.../decline` | signed in, verified | Accept (`Joined`, or `AwaitingConfirmation` when the names differ) or decline; 409 `tenancy.invitation_not_open` |

| `POST access/account/connect-link` | signed in, unverified | A one-time link (15 minutes) that opens the platform bot for this account, so the contact shared there verifies it; 409 `messaging.bot_not_configured`, `identity.account_already_verified` |
| `POST access/account/merge-link` | signed in with TOTP done, verified | A one-time link (15 minutes) that opens the platform bot for a merge: opened in the chat verified as the person's new verified person, the person confirms there that both are them (ADR 0021 point 9); 409 `messaging.bot_not_configured`, `identity.nothing_to_merge` |
| `POST access/links/sign-in` | anyone | Signs in with a one-time link from the bot (`token` from the link's fragment); `SignedIn`, `TotpEnrolmentRequired`, or `TotpRequired` for an account with TOTP, which then finishes with `POST access/session/totp` (the link replaces the password only); 400 `access.link_invalid` |
| `POST access/links/reset` | anyone | New password with a one-time reset link from the bot; 400 `access.link_invalid` |

### Approval in the bot

Instead of a TOTP code, a user with a linked chat may approve the sign-in or the action there (R-0003 FR-11, R-0021 FR-16; step 3.5b). The client asks for an approval, reads it every two seconds until `state` is no longer `Waiting`, and then goes on with its `id`. An approval counts once, for the session, the building, the action and the target it was asked for.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `POST access/session/approvals` | a sign-in after its password | Sends the request to the chat. The answer has the `number` to show, which the user picks among three. 401 `access.totp_login_expired` without such a sign-in, or after it was rejected |
| `GET access/session/approvals/{id}` | the same sign-in | `state`: `Waiting`, `Approved`, `Rejected` (a wrong number too; the sign-in is over, also for a code) or `Expired` (too old, replaced or used) |
| `POST access/session/approvals/{id}/complete` | the same sign-in | Signs in with the approval; answers `SignedIn` like the login |
| `POST buildings/{route}/access/approvals` | manager | Asks for the approval of `action` on `targetId`, the id in the action's address: the year, the bank account, the payment detail or the party; the provider for `AddPaymentDetail`; none where the address has none |
| `GET buildings/{route}/access/approvals/{id}` | the same session | As above, without a number |

Asking answers 409 `access.approval_unavailable` without a linked chat, and at sign-in when the bot was the first step already: after a sign-in link, or with a password set by a reset link until the app was used once. It answers 429 `access.approval_limit` after five requests in 15 minutes, 502 `access.approval_not_sent` when the messenger does not take it, and 423 while the account is locked. An action or sign-in sent with an approval that is not for it answers 409 `access.approval_invalid`. An action that is refused for another reason afterwards has used its approval up.

Accounts are created by verification only: the platform bot (step T.3b) or the administrator's manual verification. Nobody creates accounts by hand, invitation codes are gone, and managers issue no codes (ADR 0021 point 8).

Codes are returned once, in `IssuedCodeResponse`; they never appear in URLs.

## Building records

A building's people and companies (ADR 0021), under `buildings/{route}/people/parties`:

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET parties`, `GET parties/{id}` | members, by data scope | Records; contact details only for the manager, the auditor and one's own record |
| `POST parties`, `POST parties/{id}/update` | manager | Real (first and last name) or Legal (legal name); the answer lists other records with the same national code as a warning |
| `POST parties/{id}/merge` | manager | Merges a duplicate into `intoId`: tenures and link move, and what makes it a service provider; the duplicate is deleted. A company, or a duplicate with payment details, needs a code in `totpCode` (R-0027 FR-7) |
| `POST parties/lookup` | manager | Whether a verified person holds one exact mobile, with their name only; daily limit, 429 `tenancy.lookup_limit` |
| `GET parties/{id}/invitation` | manager, auditor, administrator | The record as an invitation: `NotInvitable`, `Open`, `AwaitingConfirmation` (with the verified names), `Declined`, `Removed` or `Linked`, and the platform bot's link with the route as its start parameter. `Open` does not say whether anyone verified the number (ADR 0021 fault 4) |
| `POST parties/{id}/invite-again` | manager | Shows the building's invitations again after a decline or removal; 409 `tenancy.not_invitable` |
| `POST parties/{id}/confirm-link` | manager | Confirms an acceptance made under another name: links the record and activates the membership; 409 `tenancy.nothing_to_confirm` |
| `POST parties/{id}/release-number` | manager | "This number no longer belongs to this person": ends the link and the membership at once, keeps the record and its tenures, records `newMobile` (optional) |

A Real record with a mobile and a role (a co-owner, a residency's contact, or an auditor assignment) is an invitation to whoever verifies that mobile. The building's auditors are assigned to records with `GET`/`POST buildings/{route}/access/role-assignments` (`partyId`, role `Auditor`) and `.../{id}/end`, by the manager (owner's decision at the start of step T.3a).

## Service providers

The people and companies a building pays for services (R-0027; step 3.2), under `buildings/{route}/people`. A provider is a record of the building (see Building records) with at least one service category, so an owner can be one too. "Readers" are the manager, the auditor and the administrator.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET service-categories` (no building) | every signed-in user | The categories all buildings share, with `nameFa` and `nameEn` |
| `POST platform/service-categories` | administrator | Adds a category; field error `people.category_name_taken` |
| `GET providers?search=&categoryId=` | readers | Providers with their categories, phone and default payment detail; sorts by `name` or `changedAt`. `search` finds names whatever their Persian or Arabic letter forms and spacing (FR-3) |
| `GET providers/{id}` | readers | One provider with its contact people and payment details |
| `POST providers`, `POST providers/{id}/update` | manager | `party` as in `POST parties`, `categoryIds` (at least one) and for a company `phone`, `address` and up to 20 `contacts` (`name`, `role`, `phone`), which replace the ones before. `update` also makes any record of the building a provider. The answer warns with `sameNationalCode` and, for companies, `sameName` |
| `POST providers/{id}/payment-details` | manager, TOTP | Adds a payment detail: `kind` (`Iban`, `Card`, `Account`), `number`, `holderName`, `bankName` for an account only, and `isDefault`. The first one is the default whatever is sent |
| `POST .../payment-details/{id}/update`, `.../default`, `.../delete` | manager, TOTP | Changes it, makes it the default, or deletes it. 409 `people.payment_detail_is_default` for the default while there are others |
| `GET manager-payment-details` | manager, auditor, past manager, administrator | The managers' own payment details by term (FR-6): one's own terms, or every term for the auditor and the administrator |
| `POST manager-payment-details`, `.../{id}/update`, `.../default`, `.../delete` | manager, TOTP | The same for the signed-in manager's own, of the running term |
| `GET payment-detail-changes` | readers | The changes of the last 30 days for the auditor's notice (FR-7): who, when, whose, from and to with the last four digits, `isDefault`, and `shownUntil` |

Changes of payment details answer the owner's list of details. `number` is the normalised number for the active manager and the auditor, and null for others, who get `last4` (FR-9). With the number come two warnings, neither of which refuses anything: `checkDigitsWrong` (R-0020 FR-3) and `sameAs`, who else in the building has the same number: `Manager`, `PastManager`, `Member` (a record with a tenure, an auditor assignment or an account) or `Provider`. "TOTP" is as in Ledger.

## Platform bot

The platform bot (R-0021 FR-15; ADR 0018, ADR 0021; step T.3b):

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `POST messengers/{provider}/updates/{secret}` | the messenger | Webhook. The secret path segment is checked in constant time (Bale sends no secret header); a wrong one answers 404 `messaging.unknown_webhook`. Every update with the right secret answers 200, so it is not resent. No antiforgery token |
| `GET platform/bot` | administrator | Whether a token and proxy are set (never their values), the bot's user name and link, when it was connected, `Webhook` or `Polling` |
| `POST platform/bot` | administrator | Sets (`token`, `proxy`), keeps (null) or removes (empty) them; a new token renews the webhook secret |
| `POST platform/bot/connect` | administrator | Checks the token with the messenger, takes the bot's user name, and sets the webhook to `{App:PublicBaseUrl}/api/buildinghub/v1/messengers/{provider}/updates/{secret}` (HTTPS), or removes it when polling; 502 `messaging.bot_unreachable` |

## Tickets and feedback

A manager's tickets to the administrator and every user's feedback (R-0024; step T.4). Ticket and feedback text is plain text, shown escaped (NFR-1); files are uploaded first (see [Files](#files)) and named by id. A ticket is `Open` until the administrator answers, then `WaitingForManager` or `WaitingForAdministrator` by turn, `Resolved` by the administrator and `Closed` by the manager. Each side's list marks a ticket `unread` when the other side acted since it last opened the ticket; opening it with `GET .../{id}` marks it read.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET buildings/{route}/support/tickets?state=` | manager | The building's tickets, newest activity first; `state` is a state name, `unanswered` (open or waiting for the administrator) or `active` |
| `POST buildings/{route}/support/tickets` | manager | Opens a ticket: `category`, `subject`, `message` and optionally up to 5 `fileIds`; a `RouteChange` also needs `route`, checked like any route (R-0023 FR-3); a `ManualVerification` needs `partyId`, a Real record with a mobile, not linked, whose mobile no verified person holds (409 `tenancy.not_invitable`, `identity.mobile_already_verified`). Categories: `RouteChange`, `ManualVerification`, `AccountRecovery`, `BackupRestore`, `Subscription`, `Bug`, `Other` |
| `GET buildings/{route}/support/tickets/{id}` | manager | The ticket with its thread and typed data |
| `POST .../{id}/messages`, `.../close`, `.../reopen` | manager | Reply (409 `support.ticket_not_open` once resolved or closed), close, or reopen within 14 days of the end, with an optional message (409 `support.reopen_not_allowed`). Every message, of either side, may carry up to 5 `fileIds`; the thread gives each message's `attachments` |
| `GET platform/tickets?state=&category=&buildingId=` | administrator | Every building's tickets, with `oldestUnansweredSince`: since when the oldest ticket of any building has waited for an answer (FR-4) |
| `GET platform/tickets/{id}` | administrator | A ticket of any building; for a route change whether the route is still free, for a manual verification the record, its mobile and the verified person once there is one |
| `POST platform/tickets/{id}/messages`, `.../resolve` | administrator | Answer, or resolve with an optional message |
| `POST platform/tickets/{id}/decision` | administrator | The typed ticket's action (FR-3, AC-1), `Approved` or `Refused` (a refusal needs a `message`). An approved route change changes the route and keeps the old one redirecting; an approved manual verification creates the verified person and their account, with `message` as the audited reason. Either resolves the ticket; 409 `support.action_not_available` for other categories or an approved ticket |
| `GET access/feedback`, `POST access/feedback` | every signed-in user | One's own feedback, newest first, with the reply (seen from then on); send `kind` (`Idea`, `Problem`, `Praise`), `message` and optionally `page`, a path of this site, and `screenshotFileId`, an uploaded image |
| `GET platform/feedback?kind=&answered=`, `POST platform/feedback/{id}/reply` | administrator | All feedback with the sender's name; one reply each (409 `support.feedback_replied`) |
| `GET access/support/summary` | every signed-in user | Unread tickets of the buildings one manages and unseen feedback replies; for the administrator also unread tickets of every building and feedback without a reply |

Each step tells the other side (FR-7): the active administrators or the building's active managers get a short notice in their chat with the platform bot and, where email is configured and the account has an address, an email. Notices carry the ticket number and category only, never what a user wrote. Two changes of one ticket at the same moment answer 409 `concurrency.conflict` to the second.

## Building blocks

The blocks of a building (R-0028, ADR 0023; step 3.1), under `/api/buildinghub/v1/buildings/{route}`. While a building has one block, no answer names it: `blocks` is empty, and `block` of an apartment, a rule or a journal line is null. Null in a divided building means the whole building. Every change answers the blocks that are left to show and is audited; except for the division, changes are refused with 409 `building.not_divided` while there is one block. A name another block has is the field error `building.block_name_taken`.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET .` (the building) | every member, administrator | The settings; `blocks` are its blocks in order |
| `GET blocks` | manager, auditor, administrator | The blocks in order, with their apartments and today's total area |
| `POST blocks/divide` | manager | Names the first block (`firstName`) and adds the second (`secondName`) with the apartments in `secondBlockApartmentIds`; 409 `building.already_divided` |
| `POST blocks`, `POST blocks/{id}/rename` | manager | Adds or renames a block (`name`, at most 20 characters) |
| `POST blocks/order` | manager | `blockIds`: every block once, in the wanted order |
| `POST blocks/{id}/delete` | manager | Removes a block without an apartment, rule, charge line or journal line, otherwise 409 `building.block_in_use` |
| `GET apartments?blockId=` | members, by their scope; administrator | Apartments of one block; the sort `number` goes block by block |
| `POST apartments` | manager | `area` and `ratio` (for costs split by custom ratio, R-0008 FR-3) are more than 0 with two decimals; `blockId` is needed in a divided building; 409 `building.apartment_number_taken` within the block (AC-2) |
| `POST apartments/{id}/attributes` | manager | New `area`, `parkingSpaces`, `storageUnits` and `ratio` from `effectiveFrom` on; earlier values stay (R-0001 FR-3) |
| `POST apartments/{id}/move` | manager | Moves it to `blockId` under `number`, free there; its debts and history go with it (FR-5). 409 `building.apartment_block_in_use` with `apartments` once a charge for its block alone was issued to it; its number may still change. Dividing a building again refuses such an apartment too |

## Files

Receipts, photos and documents (R-0017; step 2.3). A file is uploaded first; the request that saves its record names its id, and the record takes it in the same transaction. A file has one record. An id that is not an unused upload of the caller answers the field error `validation.unknown_reference`; more files than the record takes, `files.too_many`; a PDF where only an image fits, `files.type_not_allowed`; a file over the limit, `files.too_large`. The limit is on the stored size, which for an image differs from the upload's: 512 KB, or the building's own limit (`POST platform/buildings/{id}/file-limit`). It is checked when the record takes the file, because an upload has no building yet; the building's session and a ticket's details give it in bytes as `maxFileSize`. Uploads no record took are deleted after 24 hours.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `POST files` | every signed-in user | Uploads one file as the form field `file` (`multipart/form-data`, with the `X-CSRF` header) and answers `id`, `name`, `contentType` and `size`. JPEG, PNG, WebP or PDF by content; at most 5 MB are read: 413 `files.too_large`, 415 `files.type_not_allowed`. Images are encoded again, upright and without metadata: 400 `files.image_unreadable`, or `files.image_too_large` over 25 megapixels. 409 `files.too_many_unused` with 20 uploads waiting for a record. Outside any building, so it also works while a subscription is unpaid |
| `POST platform/buildings/{id}/file-limit` | administrator | Sets the largest file the building's records take: `maxFileKilobytes` 100 to 5120, or null for the default of 512. Files stored before stay. Answers the building's details; audited in its chain |
| `GET buildings/{route}/files/{id}` | whoever reads the owning record | A file of a building's record: ticket attachments and subscription receipts for the manager and the administrator |
| `GET files/{id}` | the uploader, the feedback's sender, the administrator | A file outside a building: one's own upload no record took yet and the screenshot of one's own feedback; for the administrator every feedback's, ticket's and claim's |

Images are sent `inline`, PDFs as `attachment`. Without access the answer is the same 404 as for a file that does not exist (AC-3).

## Subscriptions

Building subscriptions (R-0026; step T.5). Amounts are whole rials. A price is per active apartment per month of the period, so each period kind (`Monthly`, `Quarterly`, `Annual`) has its own price and may be offered or not; a period's fee is the price times the active apartments on the day the claim is registered times the period's months (FR-1, AC-2b). A price change applies to periods that start from the next day on. Periods count in the installation's month basis (`Jalali` or `Gregorian`), chosen once in the installation wizard (`POST setup` with `monthBasis`, Jalali when omitted) or with `--create-admin --month-basis`; a later different choice answers `billing.month_basis_fixed`. A subscription is `NotRequired`, `Free` (below the free limit), `Trial`, `Active`, in `Grace` or `Unpaid`; `Unpaid` makes the building read-only (402 `billing.subscription_inactive`) but for the endpoints below and tickets.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET buildings/{route}/billing/subscription` | manager | The state with the trial end, the last paid day, the covered and grace ends and the days left; the month basis; the active apartments; the offered period kinds with their fee and the days they would cover if accepted today; the claims and the accepted periods (FR-6) |
| `POST buildings/{route}/billing/claims` | manager | Registers a claim: `kind`, `amount` (as paid), `paidOn` (not in the future, at most a year ago), `reference`, optional `note`. Opens a `Subscription` ticket that carries the claim (FR-4). One claim at a time is open (409 `billing.claim_already_open`); a kind not offered on the day the period would start answers 409 `billing.period_not_offered`. Optional `receiptFileId`: the payment's receipt, an uploaded image or PDF, given back as the claim's `receipt` |
| `GET buildings/{route}/billing/periods/{id}/receipt?language=fa\|en` | manager | The period's receipt, an A4 PDF (FR-9) |
| `GET platform/billing/settings`, `POST platform/billing/settings` | administrator | Whether buildings need a subscription (off until turned on), trial days (default 30), grace days (default 7), the free limit (`freeBelowApartments`, null for off); the prices in effect and those to come |
| `POST platform/billing/prices` | administrator | One kind's `pricePerApartmentMonth` and whether it is `offered`, from tomorrow on; a second change on the same day replaces the first |
| `GET platform/billing/buildings/{id}` | administrator | One building's subscription, claims and periods |
| `POST platform/billing/buildings/{id}/requirement`, `.../trial` | administrator | Requires a subscription of the building (`true`), frees it (`false`) or lets it follow the installation (`null`) (FR-2); sets the trial's last day (FR-3) |
| `GET platform/billing/claims?state=&buildingId=` | administrator | Every building's claims, newest first; `state` is a state name or `open` |
| `POST platform/billing/claims/{id}/accept`, `.../reject`, `.../request-information` | administrator | Accepts (optional `message`): the period starts on the later of the claim's day and the day after the current trial or period (FR-5, AC-3); rejects with the `message` as the reason; or asks for more, keeping the claim open. Each writes the message into the claim's ticket, resolves it (or passes the turn to the manager when asking), is audited in the building's chain and tells its managers; 409 `billing.claim_not_open` once decided |

Managers are reminded 14, 7 and 1 days before the end of the trial or the last period, each once, through the platform bot and by email (FR-6); the `SubscriptionCheck` job runs every hour (see Jobs). It also starts the trial of a building that reached the free limit, as does adding or reactivating an apartment. Subscription money is the operator's: nothing here writes to the building's ledger (FR-9, AC-4). A claim needs no `Idempotency-Key`: the one-open-claim rule makes a repeat harmless.

## Ledger

The building's ledger (R-0007; step 2.2), under `buildings/{route}/ledger`. Amounts are whole rials, dates Gregorian. "Readers" are the manager, the auditor, the administrator and past managers; a past manager gets only the entries dated within their terms, no account balances, and no trace of a reversal dated after the term (R-0004 AC-2). Owners and residents do not read the ledger.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET accounts?fiscalYearId=` | readers | The chart by code, inactive accounts included, with balances on each account's normal side, all funds together, at the end of the year or today. Income and expenses count from the start of the year, before its closing entries |
| `POST accounts`, `accounts/{id}/rename`, `.../deactivate`, `.../activate` | manager | Adds an account (four digits starting with the group's digit; no fund balance accounts), renames any account, takes one out of use or back (FR-1). 409 `ledger.account_is_system` or `ledger.account_has_balance` (any fund, in an open year for income and expenses) |
| `GET fiscal-years` | readers | The years, newest first, with `canClose` and `canReopen`, the start day, and a planned change of it with its gap-filler period. `isInitial` marks the period the books started in. A period up to today that nothing was posted to has no `id` |
| `POST fiscal-years/{id}/close` | manager, TOTP, key | Closes the oldest open year after it ended (FR-7): one entry per fund moves income and expenses to the fund's balance. 409 `ledger.year_not_ended`, `ledger.year_order`, `ledger.period_closed` |
| `POST fiscal-years/{id}/reopen` | manager, TOTP, key | Reopens the last closed year with a reason and reverses its closing entries. 409 `ledger.year_not_closed`, `ledger.year_order` |
| `POST fiscal-years/start`, `.../start/cancel` | manager | Changes the day later years start on (FR-5), or takes the change back before its gap-filler period starts. 409 `ledger.start_unchanged`, `ledger.no_planned_change`. Before the books start, the change ends the initial period before the new start |
| `GET entries?fiscalYearId=&kind=&fund=&account=&search=&blockId=&wholeBuilding=` | readers | The journal, last posted first; sorts by `number` or `date`. Fund, account and block are matched on the same line, `wholeBuilding=true` keeps lines of no block; `search` is an entry number or a part of the description |
| `GET entries/{id}` | readers | An entry with its lines and the entries it is linked to. Lines of the bank and the cash box name their `moneyAccount` (R-0029 FR-5), and lines of an apartment's debt or credit name their `apartment` and whether its `Owner` or `Resident` owes it. `description` is empty for deposits, reimbursements and a replaced account without a note, and for opening balances: the kind says it |
| `POST entries` | manager, key | An adjusting entry with a reason (FR-9). Receivables, advances, the payable to the manager and fund balances are refused by line (`ledger.account_not_allowed`), because their own forms keep them equal to the records behind them |
| `POST entries/{id}/reverse` | manager, key | Reverses an adjusting entry once, with a reason and a date on or after the entry's (FR-3, AC-2). 409 `ledger.already_reversed`, `ledger.entry_not_reversible` for the other kinds, whose own forms take them back |
| `GET trial-balance?from=&to=` | manager, auditor, administrator | Debits and credits per account and fund of any period (FR-6) |

"TOTP" needs a current code in `totpCode` (field error `access.totp_invalid`; it counts towards the lockout, 423) or the `approvalId` of an approval in the bot (see "Approval in the bot"); "key" needs an `Idempotency-Key` (see Idempotency). A date in a closed year answers 409 `ledger.period_closed` (AC-4).

### Start of the books

Under `ledger/opening-balances` (R-0032; steps 3.5a and 3.7b). Until the books start, every POST that would post an entry, and closing a year, answers 409 `ledger.books_not_started`; drafts of charges can be made. The start day is `goLiveDate` of the building settings, which is fixed from then on; an entry dated before it answers `ledger.no_fiscal_year`. "Readers" are the manager, the auditor and the administrator.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET` | readers | `status` (`Draft`, `Confirmed`, or `Closed` with the initial period), the initial period, the balance sheet by fund with each fund's `balance` and entry in force, the debts, credits and what is owed to managers, and a `fingerprint` of exactly these figures and the start day. `bankDifference` is the building's part of the bank account less the bank money of the funds, and has to be 0 |
| `POST draft` | manager | Saves all figures in place of the ones there are: `money` by fund (`bank`, `cashBox`), `debts` and `credits` by tenure, one per fund, and `owedToManagers`. Without a `fund`, an ownership owes the owner fund and a residency the resident operating fund; `owedSince` is by default the start day; `managementTermId` the active manager's. Tenures that began after the start day are refused. Field errors are under `debts[n]` and so on; 409 `ledger.books_started` |
| `POST confirm` | manager, TOTP, key | Starts the books with the figures shown (`fingerprint`): one entry per fund on the start day, and the opening debts. 409 `ledger.opening_bank_differs` with `difference`, `ledger.opening_balances_changed`, `ledger.books_started`, `treasury.bank_account_required`; field error on `startDate` when it is after today, or, with `apartments`, before a debt or a tenure of the figures |
| `POST correct` | manager, TOTP, key | Corrects confirmed figures while the initial period is open: all `figures`, a `reason`, the `fingerprint` it started from and, when it was wrong too, `bankBuildingBalance`. The entry of each fund that changes is reversed and posted anew on the start day. Field errors `ledger.opening_debt_paid` and `treasury.more_than_owed` below what was paid already; 409 `ledger.period_closed` |
| `GET own` | every member | The opening debts and credits of the user's own tenures, whatever other roles they have (FR-8, AC-5): `kind` (`Debt`, `Credit`), fund, `amount`, `paid`, `owedSince`, and `correction` with the `date` of the last correction and the amount `before` it. `before` is 0 for a figure a correction added, `amount` 0 for one it took back. The reason is not given. Empty until the books start |

## Money accounts and spending

The building's money (R-0012, R-0027 FR-5 to FR-8, R-0029 FR-1 to FR-6; step 3.3), under `/api/buildinghub/v1/buildings/{route}`. Amounts are whole rials. "Readers" are the manager, the auditor and the administrator. Every record posts one journal entry in its own transaction and is taken back only by its own `reverse`, once, with `date` (on or after its own) and `reason`; 409 `ledger.already_reversed`.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET banks` (not under a building) | every signed-in user | The seeded list of banks with the largest reserve of an account |
| `GET treasury/money` | readers | What the bank account and the cash box hold and what is owed to managers, in all and by fund. In a divided building `blocks` gives, by block and fund, `charged`, `collected`, `spent` and `left` (charged less spent) of what was recorded for one block (R-0028 FR-7) |
| `GET treasury/bank-accounts` | readers | The account in use first, then the replaced ones, each with its own `balance`. Numbers as in payment details: `number` for the active manager and the auditor, `last4` for everyone |
| `POST treasury/bank-accounts`, `.../{id}/update` | manager, TOTP | Adds the account or corrects its details. `reserve`, `bankBalance` and `buildingBalance` are of the first day; what is left is the holder's own and is not in the ledger (ADR 0024). Field errors `treasury.iban_invalid`, `treasury.card_invalid`, `treasury.reserve_too_large`; 409 `treasury.one_active_bank_account`, `treasury.bank_account_closed`. Before the books start, the first day is their start day; from then on the `buildingBalance` of that account is corrected with the opening balances (`ledger.books_started`) |
| `POST treasury/bank-accounts/{id}/replace` | manager, TOTP, key | Puts another account in its place from `date` on (not after today, not before the old account's last entry) and moves all its money there by fund, so the old one is left at zero. This move is not reversed (409 `treasury.transfer_not_reversible`) |
| `GET treasury/bank-account-changes` | readers | The changes of the last 30 days for the auditor's notice (R-0029 FR-4), numbers masked, with the names of the changed fields |
| `GET charges/cost-categories` | readers | The cost categories with payer, fund, income and expense account, default treatment of vacant apartments and `isInUse` |
| `POST charges/cost-categories`, `.../{id}/update`, `.../activate`, `.../deactivate` | manager | Changes the list and answers it. A category in use keeps its payer, fund and accounts: 409 `charges.category_in_use`. Field errors `charges.category_name_taken`, `ledger.account_not_allowed` |
| `GET treasury/expenses?from=&to=&categoryId=&fund=&blockId=&wholeBuilding=&withoutAttachment=&paidByManager=&providerId=` | readers | Expenses with `totalAmount`, reversed ones not counted. `providerId` is the payment history of a provider (R-0027 FR-8). Sorts by `date` or `amount` |
| `GET treasury/expenses/{id}` | readers | One expense with its files, its reversal, and `paidTo`: a copy of the payment detail used, which later changes of the detail leave alone (R-0027 AC-5) |
| `POST treasury/expenses` | manager, key | Records an expense from the `Bank`, the `CashBox` or the `Manager`'s own money, for a `providerId` or a `payeeName`. A bank or manager payment takes the provider's default detail unless `paymentDetailId` names another. `warnings`: `NoAttachment` (unless turned off in the settings, R-0012 FR-5), `BlockShort`, `FundShort` with the missing amount; none refuses. 409 `treasury.manager_payment_details_required` (R-0027 FR-6); field errors `treasury.bank_account_required`, `charges.category_not_offered` |
| `POST treasury/expenses/{id}/files`, `treasury/other-income/{id}/files` | manager | Adds `fileIds`, up to 10 files for a record |
| `POST treasury/expenses/{id}/reverse` | manager, key | Takes it back; 409 `treasury.expense_reimbursed` when the manager would then have been paid back too much |
| `GET`, `POST treasury/other-income`, `.../{id}/reverse` | readers; manager, key | Income that is not a charge, on an income account without a use of its own (interest, rent) |
| `GET treasury/transfers`, `POST treasury/transfers/cash-deposit`, `.../between-funds`, `.../{id}/reverse` | readers; manager, key | Cash put in the bank by fund (R-0011 FR-6), and money moved between two funds inside one account by a recorded `decisionId` (R-0007 FR-8). No more than the fund has there: field error `treasury.balance_too_low` |
| `GET treasury/manager-accounts` | readers, past managers | What each management term is owed and how it came about; a past manager sees their own terms |
| `POST treasury/reimbursements`, `GET .../{id}`, `POST .../{id}/reverse` | manager, key; readers | Pays the manager back by fund, of the running term or of an earlier `managementTermId`, no more than the fund owes (`treasury.more_than_owed`) |

Bank money goes to the account in use now, whatever the entry's date, reversals included; without one, any entry on the bank answers `treasury.bank_account_required`. "TOTP" and "key" are as in Ledger.

## Charges

Charges and recurring charges (R-0008; step 3.5), under `/api/buildinghub/v1/buildings/{route}`. "Readers" are the manager, the auditor and the administrator. Residents see their own debts from M4 on.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET charges/batches?fiscalYearId=&state=&blockId=&wholeBuilding=&recurringChargeId=` | readers | Charges, the latest made first; sorts by `period` or `due`. `fiscalYearId` is the year the period starts in; `blockId` and `wholeBuilding=true` keep charges with a line for them; `state` is `Draft`, `Issued` or `Reversed` |
| `GET charges/batches/{id}` | readers | A charge with its lines. Once issued, `issued` has every share as it was that day, with the days and values behind it, the totals by fund, the journal entry, who issued it and the reversal |
| `POST charges/batches`, `.../{id}/update` | manager | A draft: `name`, `from`, `to` (a year at most) and all its `lines`, which replace the ones it had. A line has a `categoryId` that sets payer, fund and account, an `amount` (the total, or per apartment for `Fixed`) or `apartmentAmounts` (`ManualList`), and either `ruleId` or `settings`. Field errors are under `lines[n]` |
| `POST charges/batches/{id}/delete` | manager | Deletes a draft |
| `GET charges/batches/{id}/preview` | readers | What issuing would charge now: per line the shares, the apartments without one and why, rounding and buffer; the totals; `problems` with line, apartment and days; and a `fingerprint` of exactly these shares, null while there are problems |
| `POST charges/batches/{id}/issue` | manager, key | Issues what was previewed: `fingerprint`, `issueDate` (not after today) and `dueDate` (without it, `chargeDueDays` of the building settings after the issue, 10 to start with). Makes the debts and one journal entry, and fixes the rule versions followed. 409 `charges.preview_outdated` when the shares changed since. A problem of the preview is a field error on `lines[n]` with its `apartments`: `charges.no_payer`, `charges.value_missing`, `charges.nobody_pays`, `charges.rule_not_in_force`, `charges.amount_missing`, `charges.expense_reversed`, `charges.category_not_offered` |
| `POST charges/batches/{id}/reverse` | manager, key | Reverses the whole charge with `date` and `reason` and cancels its debts. 409 `charges.batch_has_payments` with `apartments` while payments are allocated to one, `ledger.already_reversed`, `charges.batch_not_issued` |
| `GET charges/recurring`, `GET charges/recurring/{id}` | readers | Recurring charges with their lines, the last period issued, open drafts, and the next Solar Hijri month |
| `POST charges/recurring`, `.../{id}/update`, `.../stop`, `.../resume` | manager | Changes affect later periods only. Its lines recover no expense |
| `GET charges/recurring/{id}/preview?from=&to=` | readers | As the preview of a charge |
| `POST charges/recurring/{id}/draft` | manager | Makes a draft of a period, to add lines |
| `POST charges/recurring/{id}/issue` | manager, key | Issues a period at once, with the `fingerprint` of its preview. A day is issued once: 409 `charges.period_already_issued` until that charge is reversed, `charges.recurring_stopped` |

An issued charge answers 409 `charges.batch_issued` to every other change. A line follows the version of its rule that is in force on the last day of the period.

## Rules and decisions

A building's decisions and rules (R-0006), under `/api/buildinghub/v1/buildings/{route}`. Days are inclusive.

| Endpoint | Who | What |
| --- | --- | --- |
| `GET decisions`, `GET decisions/{id}` | manager, auditor, administrator | Decisions, the latest first; one with its notes, files, the rule versions it enacted or ended, and `isInUse` |
| `POST decisions` | manager | Records a decision (`decisionDate` not after today, `source` `BuildingMeeting` or `Manager`, `title`, `notes`) with `fileIds` from `POST files` |
| `POST decisions/{id}/update` | manager | Corrects it; 409 `rules.decision_in_use` once an issued charge follows one of its rule versions |
| `POST decisions/{id}/files` | manager | Adds `fileIds`, also to a decision in use; up to 20 files for a decision, none is ever removed |
| `GET rules`, `GET rules/{id}` | manager, auditor, administrator | Rules with every version, the latest first: its `state` (`Upcoming`, `InForce`, `Ended`), days, texts, settings, decisions and `inUseThrough` |
| `POST rules` | manager | A rule with its first version. Financial rules need `settings`, the others take none. English name and text are optional. `blockId` makes it a rule of one block, for good (R-0028 FR-6) |
| `POST rules/{id}/versions` | manager | Adds a version after the latest one, which then ends on the day before (AC-3); field error `rules.start_too_early` when it would start no later than the latest one, or within the days of charges that follow that one |
| `POST rules/{id}/versions/{versionId}/update` | manager | Changes a version between its neighbours; 409 `rules.version_in_use` once an issued charge follows it (AC-1) |
| `POST rules/{id}/versions/{versionId}/delete` | manager | Removes a version no charge follows: the one before it runs on, and a rule goes with its only version, unless a draft or a recurring charge follows it (409 `rules.rule_in_use`). Answers the rules that are left |
| `POST rules/{id}/end` | manager | Ends the rule without a replacement: `lastDay` and `decisionId`; field error `rules.end_too_early` when charges follow it after that day |
| `GET rules/in-force` | every member | The rules in force today with the known next version and the earlier ones, and rules no longer in force (FR-6). Texts in both languages (English null where missing: show the Persian); of a decision only `source` and `decisionDate` |

## Jobs

Scheduled jobs (R-0022 FR-4 to FR-6, ADR 0017; runbook in docs/deployment). For the administrator: `GET system/jobs` lists the hosting profile, the job mode, whether a trigger token is set, and each job with its period, next due time, `overdue` (late by more than its period), `running`, `resuming` (a run stopped with work left) and its last run; `GET system/jobs/runs?job=&page=&pageSize=` lists runs newest first (trigger, start and end, outcome `Running`, `Succeeded`, `Paused`, `Failed` or `Abandoned`, items processed, failed and skipped, a short error); `POST system/jobs/{name}/run` runs one chunk at once, due or not (404 for an unknown job, 409 `jobs.busy` while it runs). `POST system/jobs/run-due` is the trigger URL for the host's scheduled task: it needs `Authorization: Bearer` with `Jobs:TriggerToken` and no session or antiforgery token, answers 401 `access.unauthenticated` without it, and runs one chunk of each due job.

While migrations run at start-up (`Database:MigrateOnStartup`), every request but `/health/live` answers 503 with `Retry-After: 30`: API calls with `server.unavailable`, pages with a maintenance page.

## Errors

RFC 9457 Problem Details (`application/problem+json`) for every error, including 404, 405, model binding and unhandled exceptions (ERR-03, API-04):

```json
{
  "type": "https://buildinghub.example/errors/payments.claim_already_reviewed",
  "title": "The claim has already been reviewed.",
  "status": 409,
  "detail": "Claim 1842 was approved at 2026-05-01T10:12:00Z.",
  "instance": "/api/buildinghub/v1/payments/claims/1842/approve",
  "code": "payments.claim_already_reviewed",
  "correlationId": "0HN8...",
  "errors": [ { "field": "approvedAmount", "code": "validation.must_be_positive" } ]
}
```

A refusal about certain apartments names them in `apartments`, beside `code` or in the entry of `errors` (R-0008 FR-13), and one about two amounts that must be equal states their `difference` in rials (R-0032 AC-2). The `type` base URL is configurable. Codes are stable; the client shows localized text by code. Retryable errors use 429 or 503 with `Retry-After` (ERR-04).

## Idempotency

Financial POSTs (claims, approvals, payments, expenses, transfers, batch issue and reverse, handover accept, import commit) require `Idempotency-Key` (a UUID created by the client before the first attempt); without one they answer 400 `idempotency.key_required`. The server claims the key atomically in `System.IdempotencyRecord`, per building, user and operation, in the transaction that does the work, stores the body of the successful answer and replays it for at least 24 hours; the same key with a different request returns 422 `idempotency.key_reused` (REL-01 to REL-03). A refused request changed nothing and keeps nothing: the same key may be sent again, corrected. A TOTP code is not part of the comparison, and a repeat does not need a valid one. In use since step 2.2 by the ledger's adjusting entries, reversals, year close and reopen, since step 3.3 by every record of the treasury, since step 3.5 to issue and reverse charges, and since step 3.5a to confirm and correct opening balances.

## Lists

`sort` and `dir` (`asc`, `desc`, `dsc`) (API-05); `page` (from 1) and `pageSize` (default 50, max 200); default order newest change first (DATA-02). Responses: `{ "items": [...], "page": 1, "pageSize": 50, "total": 123 }`.

## Text

Free text is stored with Persian letters for their Arabic look-alikes (ي, ك, ھ and their presentation forms), Western digits, and ordinary spaces for no-break ones, trimmed; the answer shows it that way. Half-spaces and line breaks stay. Every `search` is cleaned the same way and takes a half-space and a space as equal, so it finds text whatever keyboard either was typed on. Names of people and providers are matched more loosely still: without spaces, marks and hamza forms.

## Documentation

OpenAPI document and UI only in Development (API-06). Every endpoint declares authorization policy and response types (API-08), checked by an architecture test.
