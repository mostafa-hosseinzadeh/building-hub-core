using BuildingHub.Application.Common;
using BuildingHub.Domain.Idempotency;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> entity)
    {
        entity.ToTable("IdempotencyRecord", "System");
        entity.HasKey(r => r.Id);
        entity.Property(r => r.Id).UseIdentityByDefaultColumn();
        entity.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.Property(r => r.Operation).HasMaxLength(IdempotencyRecord.OperationMaxLength).IsUnicode(false).IsRequired();
        entity.Property(r => r.Fingerprint).HasMaxLength(64).IsUnicode(false).IsFixedLength().IsRequired();
        entity.Property(r => r.Response).IsRequired();

        // The claim: attempts with one key wait here for the first to commit (REL-02).
        entity.HasIndex(r => new { r.TenantId, r.UserId, r.Operation, r.Key }).IsUnique().HasDatabaseName(Idempotency.KeyIndex);
        entity.HasIndex(r => r.CreatedAt);
    }
}
