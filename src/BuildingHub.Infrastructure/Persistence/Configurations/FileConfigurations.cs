using BuildingHub.Domain.Files;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> entity)
    {
        entity.ToTable("StoredFile", "Files");
        entity.MapTracked();
        entity.MapEnumAsText(f => f.Type, nameof(StoredFile.Type));
        entity.Property(f => f.StorageKey).HasMaxLength(StoredFile.StorageKeyLength).IsUnicode(false).IsFixedLength().IsRequired();
        entity.Property(f => f.OriginalName).HasMaxLength(StoredFile.NameMaxLength).IsRequired();
        entity.Property(f => f.Sha256).HasMaxLength(64).IsUnicode(false).IsFixedLength().IsRequired();
        entity.HasOne<Tenant>().WithMany().HasForeignKey(f => f.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(f => f.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint("CK_StoredFile_Size", "\"Size\" > 0"));

        // Only a record gives a file its building.
        entity.ToTable(t => t.HasCheckConstraint("CK_StoredFile_Linked", "\"TenantId\" IS NULL OR \"LinkedAt\" IS NOT NULL"));
        entity.HasIndex(f => f.StorageKey).IsUnique();

        // The clean-up's and the per-user limit's uploads that no record uses.
        entity.HasIndex(f => new { f.UploadedByUserId, f.UploadedAt }).HasDatabaseName("IX_StoredFile_Unused").HasFilter("\"LinkedAt\" IS NULL");
    }
}
