using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Billing;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Messaging;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Platform;
using BuildingHub.Domain.Support;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Common;

/// <summary>The database as use cases see it. Implemented by the DbContext in Infrastructure.</summary>
public interface IAppDb
{
    /// <summary>Buildings as the platform sees them: central, not filtered by building.</summary>
    DbSet<Tenant> Tenants { get; }

    /// <summary>Every route each building holds or held (R-0023 FR-4); central.</summary>
    DbSet<TenantRoute> TenantRoutes { get; }

    /// <summary>The installation's single settings row; central.</summary>
    DbSet<PlatformSettings> PlatformSettings { get; }

    DbSet<Building> Buildings { get; }

    /// <summary>The blocks of the building, at least one (R-0028).</summary>
    DbSet<Block> Blocks { get; }

    DbSet<Apartment> Apartments { get; }

    DbSet<BuildingParty> Parties { get; }

    /// <summary>The kinds of service a provider gives (R-0027 FR-1); central.</summary>
    DbSet<ServiceCategory> ServiceCategories { get; }

    /// <summary>Which records are service providers, and of what; building-owned, like the next two.</summary>
    DbSet<PartyServiceCategory> PartyServiceCategories { get; }

    /// <summary>The contact people of companies (R-0027 FR-3).</summary>
    DbSet<PartyContact> PartyContacts { get; }

    /// <summary>Where the building pays its providers and reimburses its managers (R-0027 FR-4, FR-6).</summary>
    DbSet<PaymentDetail> PaymentDetails { get; }

    DbSet<VerifiedPerson> VerifiedPersons { get; }

    DbSet<MobileLookupDay> MobileLookupDays { get; }

    /// <summary>Merges of two verified persons (ADR 0021 point 9; step T.3c).</summary>
    DbSet<PersonMerge> PersonMerges { get; }

    DbSet<Tenure> Tenures { get; }

    DbSet<Headcount> Headcounts { get; }

    DbSet<VacancyPeriod> VacancyPeriods { get; }

    DbSet<RoleAssignment> RoleAssignments { get; }

    DbSet<ManagementTerm> ManagementTerms { get; }

    /// <summary>Accounts' memberships of buildings (ADR 0021 point 1); building-owned.</summary>
    DbSet<Membership> Memberships { get; }

    DbSet<AccessCode> AccessCodes { get; }

    /// <summary>One-time sign-in, reset and connect links; central.</summary>
    DbSet<OneTimeLink> OneTimeLinks { get; }

    /// <summary>Requests to approve a sign-in or an action in the bot (R-0021 FR-16); central.</summary>
    DbSet<ApprovalRequest> ApprovalRequests { get; }

    /// <summary>Messenger accounts linked to verified persons by the platform bot; central.</summary>
    DbSet<MessengerAccount> MessengerAccounts { get; }

    /// <summary>Bot updates already handled, for de-duplication; central.</summary>
    DbSet<ReceivedUpdate> ReceivedUpdates { get; }

    /// <summary>The state of each private chat with the bot; central.</summary>
    DbSet<Conversation> Conversations { get; }

    /// <summary>Notices waiting to be sent to chats; central.</summary>
    DbSet<OutboundMessage> OutboundMessages { get; }

    /// <summary>Managers' tickets to the administrator (R-0024); building-owned, read across buildings by the
    /// administrator.</summary>
    DbSet<Ticket> Tickets { get; }

    /// <summary>The messages of tickets; building-owned.</summary>
    DbSet<TicketMessage> TicketMessages { get; }

    /// <summary>The files of ticket messages; building-owned.</summary>
    DbSet<TicketAttachment> TicketAttachments { get; }

    /// <summary>Uploaded files' metadata (R-0017); filtered to the request's building, or outside one to files of no
    /// building.</summary>
    DbSet<StoredFile> StoredFiles { get; }

    /// <summary>Feedback from users to the administrator (R-0024 FR-5); central.</summary>
    DbSet<Feedback> Feedback { get; }

    /// <summary>The installation's subscription settings (R-0026); one row, central.</summary>
    DbSet<BillingSettings> BillingSettings { get; }

    /// <summary>Subscription prices per period kind, dated; central.</summary>
    DbSet<SubscriptionPrice> SubscriptionPrices { get; }

    /// <summary>Each building's subscription; building-owned.</summary>
    DbSet<Subscription> Subscriptions { get; }

    /// <summary>Managers' subscription payment claims; building-owned, read across buildings by the administrator.</summary>
    DbSet<SubscriptionClaim> SubscriptionClaims { get; }

    /// <summary>Accepted subscription periods; building-owned.</summary>
    DbSet<SubscriptionPeriod> SubscriptionPeriods { get; }

    /// <summary>The chart of accounts (R-0007 FR-1); building-owned, like the rest of the ledger.</summary>
    DbSet<Account> Accounts { get; }

    DbSet<Fund> Funds { get; }

    DbSet<FiscalYear> FiscalYears { get; }

    /// <summary>Posted entries, which never change. Only <c>LedgerPostingService</c> adds them.</summary>
    DbSet<JournalEntry> JournalEntries { get; }

    DbSet<JournalLine> JournalLines { get; }

    /// <summary>The opening balances of the books with their figures (R-0032), one per building.</summary>
    DbSet<OpeningBalances> OpeningBalances { get; }

    /// <summary>Decisions of the building meeting and the manager (R-0006); building-owned, like the rules.</summary>
    DbSet<Domain.Rules.Decision> Decisions { get; }

    DbSet<Domain.Rules.DecisionFile> DecisionFiles { get; }

    DbSet<Domain.Rules.Rule> Rules { get; }

    DbSet<Domain.Rules.RuleVersion> RuleVersions { get; }

    /// <summary>The building's cost categories (R-0008 FR-2); building-owned, like the treasury below.</summary>
    DbSet<Domain.Charges.CostCategory> CostCategories { get; }

    /// <summary>Charges (R-0008): drafts, issued and reversed ones; building-owned, like the next four.</summary>
    DbSet<Domain.Charges.ChargeBatch> ChargeBatches { get; }

    /// <summary>The lines of charges and of recurring charges.</summary>
    DbSet<Domain.Charges.ChargeLine> ChargeLines { get; }

    /// <summary>What each tenure was charged for a line, and why. Never changes.</summary>
    DbSet<Domain.Charges.ChargeLineShare> ChargeLineShares { get; }

    /// <summary>The debts of tenures.</summary>
    DbSet<Domain.Charges.Obligation> Obligations { get; }

    DbSet<Domain.Charges.RecurringCharge> RecurringCharges { get; }

    /// <summary>The installation's list of banks (R-0029 FR-2); central.</summary>
    DbSet<Domain.Treasury.Bank> Banks { get; }

    /// <summary>The bank account, the ones it replaced, and the cash box (R-0012 FR-4).</summary>
    DbSet<Domain.Treasury.MoneyAccount> MoneyAccounts { get; }

    DbSet<Domain.Treasury.MoneyAccountNumber> MoneyAccountNumbers { get; }

    DbSet<Domain.Treasury.Expense> Expenses { get; }

    DbSet<Domain.Treasury.ExpenseFile> ExpenseFiles { get; }

    DbSet<Domain.Treasury.OtherIncome> OtherIncomes { get; }

    DbSet<Domain.Treasury.OtherIncomeFile> OtherIncomeFiles { get; }

    DbSet<Domain.Treasury.Transfer> Transfers { get; }

    DbSet<Domain.Treasury.ManagerReimbursement> ManagerReimbursements { get; }

    /// <summary>The payment details expenses and reimbursements were paid to, as they were (R-0027 FR-5).</summary>
    DbSet<Domain.Treasury.PaidTo> PaidTo { get; }

    /// <summary>Finished financial POSTs by <c>Idempotency-Key</c>; building-owned.</summary>
    DbSet<Domain.Idempotency.IdempotencyRecord> IdempotencyRecords { get; }

    DbSet<AuditEvent> AuditEvents { get; }

    /// <summary>Scheduled jobs' due times, leases and checkpoints (R-0022 FR-4, FR-5); central.</summary>
    DbSet<Domain.Jobs.JobLease> JobLeases { get; }

    /// <summary>Job run history, 30 days (JOB-09); central.</summary>
    DbSet<Domain.Jobs.JobRun> JobRuns { get; }

    /// <summary>Saves tracked changes and fills in change metadata; the database chains new audit events.</summary>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction inside the retrying execution strategy (DATA-01, MONO-03).
    /// Commits when it succeeds and rolls back when it returns errors or throws. A transient failure repeats the whole
    /// unit with an empty change tracker, so <paramref name="work"/> must load and create everything it uses itself.
    /// </summary>
    Task<Result<T>> InTransactionAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken);

    /// <summary>Stops tracking <paramref name="entity"/>, for example after a save of it failed.</summary>
    void Detach(object entity);

    /// <summary>True when <paramref name="exception"/> is a unique violation of the named index or constraint.</summary>
    bool IsUniqueViolation(DbUpdateException exception, string constraintName);

    /// <summary>True when <paramref name="exception"/> is a violation of a foreign key: a row it names is gone, or a row
    /// to delete is still named.</summary>
    bool IsReferenceViolation(DbUpdateException exception);

    /// <summary>True when <paramref name="exception"/> is a violation of the named overlap (exclusion) constraint.</summary>
    bool IsOverlapViolation(DbUpdateException exception, string constraintName);
}
