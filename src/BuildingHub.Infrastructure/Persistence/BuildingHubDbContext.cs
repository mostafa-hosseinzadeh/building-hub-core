using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Billing;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Messaging;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Platform;
using BuildingHub.Domain.Support;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Access;
using BuildingHub.Infrastructure.Persistence.Configurations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildingHub.Infrastructure.Persistence;

/// <summary>The single database context (docs/database/README.md). Names are PascalCase, as EF Core produces them.
/// Identity keeps its user tables in the <c>Access</c> schema; roles come from BuildingHub's own tables, so the
/// Identity role tables are not used.</summary>
/// <remarks>Building-owned tables are filtered by the building of the request (<see cref="ITenantContext"/>, ADR 0020):
/// outside a building they read as empty. Saving stamps the building on new rows and refuses rows of another building.
/// Platform code that must see across buildings uses <c>IgnoreQueryFilters</c> and says why.</remarks>
public sealed class BuildingHubDbContext(
    DbContextOptions<BuildingHubDbContext> options,
    IRequestContext? request = null,
    TimeProvider? clock = null,
    ITenantContext? tenant = null)
    : IdentityUserContext<UserAccount, long>(options), IAppDb
{
    /// <summary>The schemas created by the first migration, one per feature area.</summary>
    public static IReadOnlyList<string> Schemas { get; } =
    [
        "Building", "People", "Access", "Rules", "Ledger", "Charges", "Payments",
        "Treasury", "BankImport", "Handover", "Files", "Audit", "Importing", "System", "Tenancy", "Identity", "Messaging", "Support", "Billing",
    ];

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantRoute> TenantRoutes => Set<TenantRoute>();

    public DbSet<PlatformSettings> PlatformSettings => Set<PlatformSettings>();

    public DbSet<Building> Buildings => Set<Building>();

    public DbSet<Block> Blocks => Set<Block>();

    public DbSet<Apartment> Apartments => Set<Apartment>();

    public DbSet<BuildingParty> Parties => Set<BuildingParty>();

    public DbSet<ServiceCategory> ServiceCategories => Set<ServiceCategory>();

    public DbSet<PartyServiceCategory> PartyServiceCategories => Set<PartyServiceCategory>();

    public DbSet<PartyContact> PartyContacts => Set<PartyContact>();

    public DbSet<PaymentDetail> PaymentDetails => Set<PaymentDetail>();

    public DbSet<VerifiedPerson> VerifiedPersons => Set<VerifiedPerson>();

    public DbSet<PersonMerge> PersonMerges => Set<PersonMerge>();

    public DbSet<MobileLookupDay> MobileLookupDays => Set<MobileLookupDay>();

    public DbSet<Tenure> Tenures => Set<Tenure>();

    public DbSet<Headcount> Headcounts => Set<Headcount>();

    public DbSet<VacancyPeriod> VacancyPeriods => Set<VacancyPeriod>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    public DbSet<ManagementTerm> ManagementTerms => Set<ManagementTerm>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<AccessCode> AccessCodes => Set<AccessCode>();

    public DbSet<OneTimeLink> OneTimeLinks => Set<OneTimeLink>();

    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();

    public DbSet<MessengerAccount> MessengerAccounts => Set<MessengerAccount>();

    public DbSet<ReceivedUpdate> ReceivedUpdates => Set<ReceivedUpdate>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<OutboundMessage> OutboundMessages => Set<OutboundMessage>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();

    public DbSet<TicketAttachment> TicketAttachments => Set<TicketAttachment>();

    public DbSet<Domain.Files.StoredFile> StoredFiles => Set<Domain.Files.StoredFile>();

    public DbSet<Feedback> Feedback => Set<Feedback>();

    public DbSet<BillingSettings> BillingSettings => Set<BillingSettings>();

    public DbSet<SubscriptionPrice> SubscriptionPrices => Set<SubscriptionPrice>();

    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public DbSet<SubscriptionClaim> SubscriptionClaims => Set<SubscriptionClaim>();

    public DbSet<SubscriptionPeriod> SubscriptionPeriods => Set<SubscriptionPeriod>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Fund> Funds => Set<Fund>();

    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();

    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();

    public DbSet<JournalLine> JournalLines => Set<JournalLine>();

    public DbSet<OpeningBalances> OpeningBalances => Set<OpeningBalances>();

    public DbSet<Domain.Rules.Decision> Decisions => Set<Domain.Rules.Decision>();

    public DbSet<Domain.Rules.DecisionFile> DecisionFiles => Set<Domain.Rules.DecisionFile>();

    public DbSet<Domain.Rules.Rule> Rules => Set<Domain.Rules.Rule>();

    public DbSet<Domain.Rules.RuleVersion> RuleVersions => Set<Domain.Rules.RuleVersion>();

    public DbSet<Domain.Charges.CostCategory> CostCategories => Set<Domain.Charges.CostCategory>();

    public DbSet<Domain.Charges.ChargeBatch> ChargeBatches => Set<Domain.Charges.ChargeBatch>();

    public DbSet<Domain.Charges.ChargeLine> ChargeLines => Set<Domain.Charges.ChargeLine>();

    public DbSet<Domain.Charges.ChargeLineShare> ChargeLineShares => Set<Domain.Charges.ChargeLineShare>();

    public DbSet<Domain.Charges.Obligation> Obligations => Set<Domain.Charges.Obligation>();

    public DbSet<Domain.Charges.RecurringCharge> RecurringCharges => Set<Domain.Charges.RecurringCharge>();

    public DbSet<Domain.Treasury.Bank> Banks => Set<Domain.Treasury.Bank>();

    public DbSet<Domain.Treasury.MoneyAccount> MoneyAccounts => Set<Domain.Treasury.MoneyAccount>();

    public DbSet<Domain.Treasury.MoneyAccountNumber> MoneyAccountNumbers => Set<Domain.Treasury.MoneyAccountNumber>();

    public DbSet<Domain.Treasury.Expense> Expenses => Set<Domain.Treasury.Expense>();

    public DbSet<Domain.Treasury.ExpenseFile> ExpenseFiles => Set<Domain.Treasury.ExpenseFile>();

    public DbSet<Domain.Treasury.OtherIncome> OtherIncomes => Set<Domain.Treasury.OtherIncome>();

    public DbSet<Domain.Treasury.OtherIncomeFile> OtherIncomeFiles => Set<Domain.Treasury.OtherIncomeFile>();

    public DbSet<Domain.Treasury.Transfer> Transfers => Set<Domain.Treasury.Transfer>();

    public DbSet<Domain.Treasury.ManagerReimbursement> ManagerReimbursements => Set<Domain.Treasury.ManagerReimbursement>();

    public DbSet<Domain.Treasury.PaidTo> PaidTo => Set<Domain.Treasury.PaidTo>();

    public DbSet<Domain.Idempotency.IdempotencyRecord> IdempotencyRecords => Set<Domain.Idempotency.IdempotencyRecord>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<Domain.Jobs.JobLease> JobLeases => Set<Domain.Jobs.JobLease>();

    public DbSet<Domain.Jobs.JobRun> JobRuns => Set<Domain.Jobs.JobRun>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>The building of the current request, read by the query filters at query time.</summary>
    public long? CurrentTenantId => tenant?.TenantId;

    private bool OnSqlServer => Database.IsSqlServer();

    public Task SaveAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampChangeMetadata();
        if (!OnSqlServer || !AddsAuditEvents())
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        if (Database.CurrentTransaction is not null)
        {
            await LockAuditChainAsync(cancellationToken);
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        // The lock must be held from before the insert until the commit, so this save gets its own transaction.
        return await Database.CreateExecutionStrategy().ExecuteAsync(
            async token =>
            {
                await using var transaction = await Database.BeginTransactionAsync(token);
                await LockAuditChainAsync(token);
                var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, token);
                await transaction.CommitAsync(token);
                return saved;
            },
            cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampChangeMetadata();
        if (!OnSqlServer || !AddsAuditEvents())
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        if (Database.CurrentTransaction is not null)
        {
            LockAuditChain();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        return Database.CreateExecutionStrategy().Execute(() =>
        {
            using var transaction = Database.BeginTransaction();
            LockAuditChain();
            var saved = base.SaveChanges(acceptAllChangesOnSuccess);
            transaction.Commit();
            return saved;
        });
    }

    public async Task<Result<T>> InTransactionAsync<T>(
        Func<CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var strategy = Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            async token =>
            {
                ChangeTracker.Clear();
                await using var transaction = await Database.BeginTransactionAsync(token);
                var result = await work(token);
                if (result.IsSuccess)
                {
                    await transaction.CommitAsync(token);
                }
                else
                {
                    await RollbackAsync(transaction, token);
                    ChangeTracker.Clear();
                }

                return result;
            },
            cancellationToken);
    }

    public void Detach(object entity) => Entry(entity).State = EntityState.Detached;

    public bool IsUniqueViolation(DbUpdateException exception, string constraintName) =>
        exception?.InnerException switch
        {
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres => postgres.ConstraintName == constraintName,
            SqlException sql => sql.Errors.Cast<SqlError>().Any(e =>
                (e.Number is 2601 or 2627 && e.Message.Contains($"'{constraintName}'", StringComparison.Ordinal))
                || IsSafetyNetError(e, constraintName)),
            _ => false,
        };

    public bool IsReferenceViolation(DbUpdateException exception) =>
        exception?.InnerException switch
        {
            PostgresException postgres => postgres.SqlState is PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation,
            SqlException sql => sql.Errors.Cast<SqlError>().Any(e => e.Number == 547 && e.Message.Contains("FK_", StringComparison.Ordinal)),
            _ => false,
        };

    public bool IsOverlapViolation(DbUpdateException exception, string constraintName) =>
        exception?.InnerException switch
        {
            PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } postgres => postgres.ConstraintName == constraintName,
            SqlException sql => sql.Errors.Cast<SqlError>().Any(e => IsSafetyNetError(e, constraintName)),
            _ => false,
        };

    protected override void OnModelCreating(ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.OnModelCreating(builder);
        builder.Entity<UserAccount>().ToTable("UserAccount", "Access");
        builder.Entity<IdentityUserClaim<long>>().ToTable("UserClaim", "Access");
        builder.Entity<IdentityUserLogin<long>>().ToTable("UserLogin", "Access");
        builder.Entity<IdentityUserToken<long>>().ToTable("UserToken", "Access");
        builder.ApplyConfigurationsFromAssembly(typeof(BuildingHubDbContext).Assembly);
        AddTenantFilters(builder);
        builder.Entity<UserAccount>().HasIndex(u => u.PhoneNumber).IsUnique()
            .HasFilter(OnSqlServer ? "[PhoneNumberConfirmed] = 1" : "\"PhoneNumberConfirmed\"")
            .HasDatabaseName("IX_UserAccount_PhoneNumber");
        PaymentDetailConfiguration.AddDefaultIndexes(builder.Entity<PaymentDetail>(), OnSqlServer);
        if (OnSqlServer)
        {
            ConfigureSqlServer(builder);
        }
        else
        {
            // The trial balance sums from the index alone.
            NpgsqlIndexBuilderExtensions.IncludeProperties(
                JournalLineConfiguration.BalanceIndex(builder.Entity<JournalLine>()), nameof(JournalLine.DebitRials), nameof(JournalLine.CreditRials), nameof(JournalLine.JournalEntryId));
            foreach (var entity in TrackedEntities(builder))
            {
                // Mapped to the system column xmin by Npgsql.
                builder.Entity(entity).Property<uint>("Version").IsRowVersion();
            }
        }
    }

    /// <summary>The building of a tenant-owned row must be the request's building (ADR 0020). Role assignments show
    /// the building's and the platform's; audit events the chain of the building, or the platform's outside a building;
    /// files those of the building's records, or those of no building outside one.</summary>
    private void AddTenantFilters(ModelBuilder builder)
    {
        var method = typeof(BuildingHubDbContext).GetMethod(nameof(FilterByTenant), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        foreach (var type in builder.Model.GetEntityTypes().Select(e => e.ClrType).Where(t => t.IsAssignableTo(typeof(ITenantOwned))).ToList())
        {
            method.MakeGenericMethod(type).Invoke(this, [builder]);
        }

        builder.Entity<RoleAssignment>().HasQueryFilter(a => a.TenantId == null || a.TenantId == CurrentTenantId);
        builder.Entity<AuditEvent>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        builder.Entity<Domain.Files.StoredFile>().HasQueryFilter(f => f.TenantId == CurrentTenantId);
    }

    private void FilterByTenant<T>(ModelBuilder builder)
        where T : class, ITenantOwned =>
        builder.Entity<T>().HasQueryFilter(e => e.TenantId == CurrentTenantId);

    private static List<Type> TrackedEntities(ModelBuilder builder) =>
        builder.Model.GetEntityTypes().Select(e => e.ClrType).Where(t => t.IsAssignableTo(typeof(TrackedEntity))).ToList();

    /// <summary>What differs on SQL Server (ADR 0017). The safety-net triggers are declared so that EF Core reads
    /// generated values in a way triggers allow.</summary>
    private static void ConfigureSqlServer(ModelBuilder builder)
    {
        foreach (var entity in TrackedEntities(builder))
        {
            builder.Entity(entity).Property<byte[]>("Version").IsRowVersion();
        }

        // The default collation ignores case, so the lower-case rule compares the binary text.
        builder.Entity<Tenant>().ToTable(t => t.HasCheckConstraint(
            TenantConfiguration.RouteCheck, "\"Route\" COLLATE Latin1_General_100_BIN2 = LOWER(\"Route\")"));
        builder.Entity<TenantRoute>().ToTable(t => t.HasCheckConstraint(
            TenantRouteConfiguration.RouteCheck, "\"Route\" COLLATE Latin1_General_100_BIN2 = LOWER(\"Route\")"));

        builder.Entity<AuditEvent>(entity =>
        {
            // The hash covers the exact text, so the JSON is kept as written, checked but not normalised.
            entity.Property(e => e.Changes).HasColumnType("nvarchar(max)");
            entity.ToTable(t => t.HasCheckConstraint("CK_AuditEvent_Changes", "ISJSON(\"Changes\") = 1"));
            // The chain trigger runs after the insert; until then the hash is empty.
            entity.Property(e => e.Hash).HasDefaultValue(string.Empty);
            entity.ToTable(t =>
            {
                t.HasTrigger(SqlServerSafetyNets.AuditEventChainTrigger);
                t.HasTrigger(SqlServerSafetyNets.AuditEventNoChangeTrigger);
            });
        });
        builder.Entity<ApartmentAttributeValue>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.ApartmentAttributeValueNoOverlapTrigger));
        builder.Entity<Tenure>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.TenureNoOverlapTrigger));
        builder.Entity<Headcount>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.HeadcountNoOverlapTrigger));
        builder.Entity<VacancyPeriod>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.VacancyPeriodNoOverlapTrigger));
        builder.Entity<RoleAssignment>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.RoleAssignmentNoOverlapTrigger));
        builder.Entity<FiscalYear>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.FiscalYearNoOverlapTrigger));
        builder.Entity<Domain.Rules.RuleVersion>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.RuleVersionNoOverlapTrigger));
        builder.Entity<JournalEntry>().ToTable(t =>
        {
            t.HasTrigger(SqlServerSafetyNets.JournalEntryNoChangeTrigger);
            t.HasTrigger(SqlServerSafetyNets.JournalEntryOpenYearTrigger);
        });
        builder.Entity<JournalLine>().ToTable(t =>
        {
            t.HasTrigger(SqlServerSafetyNets.JournalLineNoChangeTrigger);
            t.HasTrigger(SqlServerSafetyNets.JournalLineOpenYearTrigger);
        });
        builder.Entity<Domain.Charges.ChargeLineShare>().ToTable(t => t.HasTrigger(SqlServerSafetyNets.ChargeLineShareNoChangeTrigger));
        SqlServerIndexBuilderExtensions.IncludeProperties(
            JournalLineConfiguration.BalanceIndex(builder.Entity<JournalLine>()), nameof(JournalLine.DebitRials), nameof(JournalLine.CreditRials), nameof(JournalLine.JournalEntryId));
    }

    private static bool IsSafetyNetError(SqlError error, string constraintName) =>
        error.Number == SqlServerSafetyNets.ConstraintError && error.Message == constraintName;

    private bool AddsAuditEvents() => ChangeTracker.Entries<AuditEvent>().Any(e => e.State == EntityState.Added);

    /// <summary>Takes the lock of each chain the new events join, for the rest of the transaction, so audit identities
    /// follow the chain order. Locks are taken in a fixed order, so two saves cannot deadlock on them.</summary>
    private void LockAuditChain()
    {
        foreach (var resource in AuditChainLocks())
        {
            Database.ExecuteSql($"EXEC sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction'");
        }
    }

    private async Task LockAuditChainAsync(CancellationToken cancellationToken)
    {
        foreach (var resource in AuditChainLocks())
        {
            await Database.ExecuteSqlAsync(
                $"EXEC sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction'",
                cancellationToken);
        }
    }

    private List<string> AuditChainLocks() =>
        [.. ChangeTracker.Entries<AuditEvent>().Where(e => e.State == EntityState.Added)
            .Select(e => SqlServerSafetyNets.AuditChainLock(e.Entity.TenantId)).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>An error raised in a SQL Server trigger has already ended the transaction; rolling back again would
    /// fail, so that is not treated as an error.</summary>
    private async Task RollbackAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction, CancellationToken token)
    {
        try
        {
            await transaction.RollbackAsync(token);
        }
        catch (InvalidOperationException) when (OnSqlServer)
        {
        }
    }

    private void StampChangeMetadata()
    {
        StampTenant();
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var userId = request?.UserId;
        foreach (var entry in ChangeTracker.Entries<TrackedEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property(e => e.CreatedAt).CurrentValue = now;
                entry.Property(e => e.CreatedBy).CurrentValue = userId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(e => e.ModifiedAt).CurrentValue = now;
                entry.Property(e => e.ModifiedBy).CurrentValue = userId;
            }
        }
    }

    /// <summary>Gives new rows the request's building and refuses any change to a row of another building, or to a
    /// building-owned row outside a building (ADR 0020). The query filters already keep other buildings' rows out of
    /// queries; this also covers rows attached by hand.</summary>
    private void StampTenant()
    {
        var current = CurrentTenantId;
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var property = entry.Property(e => e.TenantId);
            if (current is null)
            {
                throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} belongs to a building, and this request works in none.");
            }

            // A new row's key to its building holds 0, or a temporary value EF Core gives it as a key that refers to
            // the generated key of Tenant.
            if (entry.State == EntityState.Added && (property.IsTemporary || property.CurrentValue == 0))
            {
                property.CurrentValue = current.Value;
                property.IsTemporary = false;
            }
            else if (property.CurrentValue != current.Value || (entry.State == EntityState.Modified && property.OriginalValue != current.Value))
            {
                throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} belongs to building {property.CurrentValue}, and this request works in building {current}.");
            }
        }

        foreach (var entry in ChangeTracker.Entries<RoleAssignment>().Where(e => e.State == EntityState.Added))
        {
            var platform = entry.Entity.Role == Role.Administrator;
            if (!platform && current is null)
            {
                throw new InvalidOperationException("A building role is assigned in a building, and this request works in none.");
            }

            entry.Property(e => e.TenantId).CurrentValue = platform ? null : current;
        }

        foreach (var entry in ChangeTracker.Entries<RoleAssignment>().Where(e => e.State is EntityState.Modified or EntityState.Deleted))
        {
            if (entry.Property(e => e.TenantId).OriginalValue is { } owner && owner != current)
            {
                throw new InvalidOperationException("The role assignment belongs to another building.");
            }
        }

        foreach (var entry in ChangeTracker.Entries<AuditEvent>().Where(e => e.State == EntityState.Added))
        {
            entry.Property(e => e.TenantId).CurrentValue = current;
        }
    }
}
