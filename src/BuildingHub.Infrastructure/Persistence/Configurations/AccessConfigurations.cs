using BuildingHub.Domain.Access;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> entity)
    {
        entity.Property(u => u.DisplayName).HasMaxLength(AccountRules.DisplayNameMaxLength).IsRequired();
        // The phone number is the main identity and a login name: required and unique (R-0003 FR-8).
        entity.Property(u => u.PhoneNumber).HasMaxLength(AccountRules.PhoneMaxLength).IsRequired();
        // Unique among accounts that verified it, with an engine-specific filter set in BuildingHubDbContext: after a
        // number move the old account keeps the phone unverified (ADR 0021 point 7).
        entity.ToTable(t => t.HasCheckConstraint("CK_UserAccount_PhoneNumber", "\"PhoneNumber\" LIKE '+%'"));
        entity.MapNullableEnumAsText(u => u.PreferredLanguage, nameof(UserAccount.PreferredLanguage));
        entity.MapNullableEnumAsText(u => u.PreferredCurrencyUnit, nameof(UserAccount.PreferredCurrencyUnit));
        entity.MapNullableEnumAsText(u => u.PreferredDigits, nameof(UserAccount.PreferredDigits));
        entity.MapNullableEnumAsText(u => u.PreferredCalendar, nameof(UserAccount.PreferredCalendar));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_UserAccount_MaxBuildings", $"\"MaxBuildings\" IS NULL OR \"MaxBuildings\" BETWEEN 0 AND {Domain.Platform.PlatformSettings.MaxBuildingsLimit}"));
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(u => u.MergedIntoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RoleAssignmentConfiguration : IEntityTypeConfiguration<RoleAssignment>
{
    public void Configure(EntityTypeBuilder<RoleAssignment> entity)
    {
        entity.ToTable("RoleAssignment", "Access");
        entity.MapTracked();
        entity.MapEnumAsText(a => a.Role, nameof(RoleAssignment.Role));
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Domain.People.BuildingParty>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.PartyId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(a => new { a.UserId, a.Role, a.FromDate }).HasDatabaseName("IX_RoleAssignment_UserId_Role_FromDate");
        entity.HasIndex(a => new { a.TenantId, a.PartyId, a.Role, a.FromDate }).HasDatabaseName("IX_RoleAssignment_PartyId_Role_FromDate");
        // The administrator is a platform role, held by an account without a building; every other assigned role
        // belongs to one record of one building (ADR 0020, ADR 0021; owner's decision at the start of step T.3a).
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_RoleAssignment_Tenant",
            "(\"Role\" = 'Administrator' AND \"TenantId\" IS NULL AND \"UserId\" IS NOT NULL AND \"PartyId\" IS NULL)"
            + " OR (\"Role\" <> 'Administrator' AND \"TenantId\" IS NOT NULL AND \"PartyId\" IS NOT NULL AND \"UserId\" IS NULL)"));
        // No overlapping assignments of one role to one account or record: the migration adds EX_RoleAssignment_NoOverlap.
        entity.ToTable(t => t.HasCheckConstraint("CK_RoleAssignment_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\""));
    }
}

internal sealed class ManagementTermConfiguration : IEntityTypeConfiguration<ManagementTerm>
{
    /// <summary>One open management term per building.</summary>
    public const string OpenIndex = "IX_ManagementTerm_Open";

    public void Configure(EntityTypeBuilder<ManagementTerm> entity)
    {
        entity.ToTable("ManagementTerm", "Access");
        entity.MapTenantOwned();
        entity.Ignore(t => t.IsOpen);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(t => t.UserId);
        // One open term per building (R-0004 FR-2).
        entity.HasIndex(t => t.TenantId).IsUnique().HasFilter("\"EndedAt\" IS NULL").HasDatabaseName(OpenIndex);
        entity.ToTable(t => t.HasCheckConstraint("CK_ManagementTerm_Dates", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\""));
    }
}

internal sealed class AccessCodeConfiguration : IEntityTypeConfiguration<AccessCode>
{
    public void Configure(EntityTypeBuilder<AccessCode> entity)
    {
        entity.ToTable("AccessCode", "Access");
        entity.MapTracked();
        entity.MapEnumAsText(c => c.Purpose, nameof(AccessCode.Purpose));
        entity.Property(c => c.CodeHash).HasMaxLength(64).IsFixedLength().IsRequired();
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(c => c.UserId).HasFilter("\"UsedAt\" IS NULL AND \"RevokedAt\" IS NULL");
        entity.Ignore(c => c.IsOpen);
    }
}

internal sealed class OneTimeLinkConfiguration : IEntityTypeConfiguration<OneTimeLink>
{
    public void Configure(EntityTypeBuilder<OneTimeLink> entity)
    {
        entity.ToTable("OneTimeLink", "Access");
        entity.MapTracked();
        entity.MapEnumAsText(l => l.Purpose, nameof(OneTimeLink.Purpose));
        entity.Property(l => l.TokenHash).HasMaxLength(64).IsFixedLength().IsRequired();
        entity.HasIndex(l => l.TokenHash).IsUnique();
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(l => l.UserId).HasFilter("\"UsedAt\" IS NULL AND \"RevokedAt\" IS NULL");
        entity.Ignore(l => l.IsOpen);
    }
}

internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> entity)
    {
        entity.ToTable("ApprovalRequest", "Access");
        entity.MapTracked();
        entity.MapEnumAsText(r => r.Purpose, nameof(ApprovalRequest.Purpose));
        entity.MapEnumAsText(r => r.Status, nameof(ApprovalRequest.Status));
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Domain.Messaging.MessengerAccount>().WithMany().HasForeignKey(r => r.MessengerAccountId).OnDelete(DeleteBehavior.Restrict);
        // One open request per user: a new one replaces it (R-0021 FR-16).
        entity.HasIndex(r => r.UserId).IsUnique().HasFilter("\"Status\" IN ('Pending', 'Approved')").HasDatabaseName(Application.Access.Approvals.OpenIndex);
        entity.HasIndex(r => new { r.UserId, r.CreatedAt });
        // A sign-in has a number to pick and no building; an action the other way round.
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_ApprovalRequest_Purpose",
            "(\"Purpose\" = 'SignIn' AND \"Number\" IS NOT NULL AND \"TenantId\" IS NULL AND \"TargetId\" IS NULL)"
            + " OR (\"Purpose\" <> 'SignIn' AND \"Number\" IS NULL AND \"TenantId\" IS NOT NULL)"));
    }
}
