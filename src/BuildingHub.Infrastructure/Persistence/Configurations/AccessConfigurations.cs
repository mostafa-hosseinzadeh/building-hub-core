using BuildingHub.Domain.Access;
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
        entity.HasIndex(u => u.PhoneNumber).IsUnique();
        entity.ToTable(t => t.HasCheckConstraint("CK_UserAccount_PhoneNumber", "\"PhoneNumber\" LIKE '+%'"));
        entity.MapNullableEnumAsText(u => u.PreferredLanguage, nameof(UserAccount.PreferredLanguage));
        entity.MapNullableEnumAsText(u => u.PreferredCurrencyUnit, nameof(UserAccount.PreferredCurrencyUnit));
        entity.MapNullableEnumAsText(u => u.PreferredDigits, nameof(UserAccount.PreferredDigits));
        entity.MapNullableEnumAsText(u => u.PreferredCalendar, nameof(UserAccount.PreferredCalendar));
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
        entity.HasIndex(a => new { a.UserId, a.Role, a.FromDate });
        // No overlapping assignments of one role to one user: the migration adds EX_RoleAssignment_NoOverlap.
        entity.ToTable(t => t.HasCheckConstraint("CK_RoleAssignment_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\""));
    }
}

internal sealed class ManagementTermConfiguration : IEntityTypeConfiguration<ManagementTerm>
{
    public void Configure(EntityTypeBuilder<ManagementTerm> entity)
    {
        entity.ToTable("ManagementTerm", "Access");
        entity.MapTracked();
        entity.Ignore(t => t.IsOpen);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(t => t.UserId);
        entity.ToTable(t => t.HasCheckConstraint("CK_ManagementTerm_Dates", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\""));
        // One open term (R-0004 FR-2): the migration adds the unique index IX_ManagementTerm_Open on (true) WHERE "EndedAt" IS NULL.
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
