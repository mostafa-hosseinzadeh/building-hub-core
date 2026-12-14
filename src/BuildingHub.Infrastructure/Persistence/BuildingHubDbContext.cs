using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildingHub.Infrastructure.Persistence;

/// <summary>The single database context (docs/database/README.md). Names are PascalCase, as EF Core produces them.
/// Identity keeps its user tables in the <c>Access</c> schema; roles come from BuildingHub's own tables, so the
/// Identity role tables are not used.</summary>
public sealed class BuildingHubDbContext(
    DbContextOptions<BuildingHubDbContext> options,
    IRequestContext? request = null,
    TimeProvider? clock = null)
    : IdentityUserContext<UserAccount, long>(options), IAppDb
{
    /// <summary>The schemas created by the first migration, one per feature area.</summary>
    public static IReadOnlyList<string> Schemas { get; } =
    [
        "Building", "People", "Access", "Rules", "Ledger", "Charges", "Payments",
        "Treasury", "BankImport", "Handover", "Files", "Audit", "Importing", "System",
    ];

    public DbSet<Building> Buildings => Set<Building>();

    public DbSet<Apartment> Apartments => Set<Apartment>();

    public DbSet<Person> Persons => Set<Person>();

    public DbSet<Tenure> Tenures => Set<Tenure>();

    public DbSet<Headcount> Headcounts => Set<Headcount>();

    public DbSet<VacancyPeriod> VacancyPeriods => Set<VacancyPeriod>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    public DbSet<ManagementTerm> ManagementTerms => Set<ManagementTerm>();

    public DbSet<AccessCode> AccessCodes => Set<AccessCode>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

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

    public bool IsUniqueViolation(DbUpdateException exception, string constraintName) =>
        exception?.InnerException switch
        {
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres => postgres.ConstraintName == constraintName,
            SqlException sql => sql.Errors.Cast<SqlError>().Any(e =>
                (e.Number is 2601 or 2627 && e.Message.Contains($"'{constraintName}'", StringComparison.Ordinal))
                || IsSafetyNetError(e, constraintName)),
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
        if (OnSqlServer)
        {
            ConfigureSqlServer(builder);
        }
        else
        {
            foreach (var entity in TrackedEntities(builder))
            {
                // Mapped to the system column xmin by Npgsql.
                builder.Entity(entity).Property<uint>("Version").IsRowVersion();
            }
        }
    }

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
    }

    private static bool IsSafetyNetError(SqlError error, string constraintName) =>
        error.Number == SqlServerSafetyNets.ConstraintError && error.Message == constraintName;

    private bool AddsAuditEvents() => ChangeTracker.Entries<AuditEvent>().Any(e => e.State == EntityState.Added);

    /// <summary>Takes the chain lock for the rest of the transaction, so audit identities follow the chain order.</summary>
    private void LockAuditChain() =>
        Database.ExecuteSql(
            $"EXEC sp_getapplock @Resource = {SqlServerSafetyNets.AuditChainLock}, @LockMode = 'Exclusive', @LockOwner = 'Transaction'");

    private Task<int> LockAuditChainAsync(CancellationToken cancellationToken) =>
        Database.ExecuteSqlAsync(
            $"EXEC sp_getapplock @Resource = {SqlServerSafetyNets.AuditChainLock}, @LockMode = 'Exclusive', @LockOwner = 'Transaction'",
            cancellationToken);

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
}
