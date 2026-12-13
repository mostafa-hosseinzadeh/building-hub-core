using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Infrastructure.Access;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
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

    public Task SaveAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampChangeMetadata();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampChangeMetadata();
        return base.SaveChanges(acceptAllChangesOnSuccess);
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
                    await transaction.RollbackAsync(token);
                    ChangeTracker.Clear();
                }

                return result;
            },
            cancellationToken);
    }

    public bool IsUniqueViolation(DbUpdateException exception, string constraintName) =>
        exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
        && postgres.ConstraintName == constraintName;

    public bool IsOverlapViolation(DbUpdateException exception, string constraintName) =>
        exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } postgres
        && postgres.ConstraintName == constraintName;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.OnModelCreating(builder);
        builder.Entity<UserAccount>().ToTable("UserAccount", "Access");
        builder.Entity<IdentityUserClaim<long>>().ToTable("UserClaim", "Access");
        builder.Entity<IdentityUserLogin<long>>().ToTable("UserLogin", "Access");
        builder.Entity<IdentityUserToken<long>>().ToTable("UserToken", "Access");
        builder.ApplyConfigurationsFromAssembly(typeof(BuildingHubDbContext).Assembly);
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
