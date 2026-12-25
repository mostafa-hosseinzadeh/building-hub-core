using BuildingHub.Domain.Access;
using BuildingHub.Domain.Audit;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Access;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BuildingHub.Architecture.Tests;

/// <summary>
/// Every table is either a building's or central (ADR 0020). A building's rows carry the building, are filtered to the
/// request's building, and refer only to rows of the same building. A central table is listed here with the reason,
/// so a new table cannot become central by accident. Checked on both engines' models; no database is needed.
/// </summary>
public sealed class TenancyTests
{
    private static readonly Dictionary<Type, string> Central = new()
    {
        [typeof(Tenant)] = "the buildings themselves",
        [typeof(TenantRoute)] = "routes are looked up before any building is entered, and are unique across buildings",
        [typeof(BuildingHub.Domain.Platform.PlatformSettings)] = "the installation's own settings",
        [typeof(UserAccount)] = "accounts are central; people are kept per building (ADR 0021, revised)",
        [typeof(BuildingHub.Domain.Identity.VerifiedPerson)] = "a verified person is one person in every building (ADR 0021)",
        [typeof(BuildingHub.Domain.Identity.PersonMerge)] = "a merge joins two verified persons, who are central (ADR 0021 point 9)",
        [typeof(BuildingHub.Domain.People.ServiceCategory)] = "one list of services for every building, kept by the administrator (R-0027 FR-1)",
        [typeof(BuildingHub.Domain.Treasury.Bank)] = "one list of banks for every building (R-0029 FR-2)",
        [typeof(BuildingHub.Domain.Identity.MobileLookupDay)] = "a manager's lookups are counted across buildings (R-0023 AC-5)",
        [typeof(IdentityUserClaim<long>)] = "part of the central account",
        [typeof(IdentityUserLogin<long>)] = "part of the central account",
        [typeof(IdentityUserToken<long>)] = "part of the central account",
        [typeof(AccessCode)] = "codes of central accounts; replaced in step T.3",
        [typeof(DataProtectionKey)] = "the app's own keys",
        [typeof(BuildingHub.Domain.Jobs.JobLease)] = "scheduled jobs run for the whole installation (R-0022 FR-4)",
        [typeof(BuildingHub.Domain.Jobs.JobRun)] = "the history of installation-wide jobs (JOB-09)",
        [typeof(OneTimeLink)] = "links of central accounts",
        [typeof(ApprovalRequest)] = "requests to central accounts; the building of an action is part of what is approved (R-0021 FR-16)",
        [typeof(BuildingHub.Domain.Messaging.MessengerAccount)] = "the platform bot's links to verified persons, who are central (ADR 0021)",
        [typeof(BuildingHub.Domain.Messaging.ReceivedUpdate)] = "updates reach the platform bot before any building is known",
        [typeof(BuildingHub.Domain.Messaging.Conversation)] = "a chat with the platform bot belongs to no building",
        [typeof(BuildingHub.Domain.Messaging.OutboundMessage)] = "notices to chats of the platform bot",
        [typeof(RoleAssignment)] = "platform roles have no building; building roles carry it (CK_RoleAssignment_Tenant)",
        [typeof(BuildingHub.Domain.Support.Feedback)] = "feedback goes from a user to the administrator, with no building data (R-0024 FR-5)",
        [typeof(BuildingHub.Domain.Billing.BillingSettings)] = "the installation's own subscription settings (R-0026)",
        [typeof(BuildingHub.Domain.Billing.SubscriptionPrice)] = "the operator's prices apply to every building (R-0026 FR-1)",
        [typeof(BuildingHub.Domain.Files.StoredFile)] = "an upload belongs to no building until a record takes it, and feedback never has one (R-0017)",
        [typeof(AuditEvent)] = "one chain per building and one for the platform, which has no building",
    };

    public static TheoryData<DatabaseProvider> Engines => new() { DatabaseProvider.PostgreSql, DatabaseProvider.SqlServer };

    [Theory]
    [MemberData(nameof(Engines))]
    public void Every_entity_belongs_to_a_building_or_is_listed_as_central(DatabaseProvider engine)
    {
        var unclassified = Model(engine).GetEntityTypes()
            .Where(e => !e.ClrType.IsAssignableTo(typeof(ITenantOwned)) && !Central.ContainsKey(e.ClrType))
            .Select(e => e.ClrType.Name)
            .ToList();

        Assert.Empty(unclassified);
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void A_buildings_rows_carry_the_building_and_are_filtered_by_it(DatabaseProvider engine)
    {
        foreach (var entity in Model(engine).GetEntityTypes().Where(e => e.ClrType.IsAssignableTo(typeof(ITenantOwned))))
        {
            var tenant = entity.FindProperty(nameof(ITenantOwned.TenantId))!;
            Assert.False(tenant.IsNullable, $"{entity.ClrType.Name}.TenantId is nullable");
            Assert.Contains(entity.GetForeignKeys(), k => k.PrincipalEntityType.ClrType == typeof(Tenant) && k.Properties.SequenceEqual([tenant]));
            Assert.True(entity.GetDeclaredQueryFilters().Count > 0, $"{entity.ClrType.Name} has no query filter");
        }
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void A_buildings_rows_refer_only_to_rows_of_the_same_building(DatabaseProvider engine)
    {
        var crossing = Model(engine).GetEntityTypes()
            .Where(e => e.ClrType.IsAssignableTo(typeof(ITenantOwned)))
            .SelectMany(e => e.GetForeignKeys())
            .Where(k => k.PrincipalEntityType.ClrType.IsAssignableTo(typeof(ITenantOwned)))
            .Where(k => k.Properties.All(p => p.Name != nameof(ITenantOwned.TenantId)) || k.PrincipalKey.Properties.All(p => p.Name != nameof(ITenantOwned.TenantId)))
            .Select(k => $"{k.DeclaringEntityType.ClrType.Name} -> {k.PrincipalEntityType.ClrType.Name}")
            .ToList();

        Assert.Empty(crossing);
    }

    private static IModel Model(DatabaseProvider engine)
    {
        var connection = engine == DatabaseProvider.SqlServer ? "Server=none;Database=none" : "Host=none;Database=none";
        using var db = new BuildingHubDbContext(new DbContextOptionsBuilder<BuildingHubDbContext>().UseBuildingHubDatabase(connection, engine).Options);
        return db.GetService<IDesignTimeModel>().Model;
    }
}
