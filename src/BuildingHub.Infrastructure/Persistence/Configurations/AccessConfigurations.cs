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
        entity.Property(u => u.PhoneNumber).HasMaxLength(20);
        // Phone numbers are a login name too, so they are unique (R-0003 assumptions).
        entity.HasIndex(u => u.PhoneNumber).IsUnique().HasFilter("\"PhoneNumber\" IS NOT NULL");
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
