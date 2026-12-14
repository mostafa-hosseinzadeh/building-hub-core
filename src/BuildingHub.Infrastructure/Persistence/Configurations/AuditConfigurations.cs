using BuildingHub.Domain.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> entity)
    {
        entity.ToTable("AuditEvent", "Audit");
        entity.HasKey(e => e.Id);
        // The insert trigger replaces the identity, PreviousHash and Hash under a lock (AuditEvent remarks).
        entity.Property(e => e.Id).UseIdentityByDefaultColumn();
        entity.Property(e => e.ActingRole).HasMaxLength(40);
        entity.MapEnumAsText(e => e.Channel, nameof(AuditEvent.Channel));
        entity.Property(e => e.Action).HasMaxLength(100).IsRequired();
        entity.Property(e => e.EntityType).HasMaxLength(100).IsRequired();
        entity.Property(e => e.EntityId).HasMaxLength(100);
        // json, not jsonb: the hash covers the exact text, which jsonb would reformat.
        entity.Property(e => e.Changes).HasColumnType("json");
        entity.Property(e => e.CorrelationId).HasMaxLength(100).IsRequired();
        entity.Property(e => e.PreviousHash).HasMaxLength(64).ValueGeneratedOnAdd();
        entity.Property(e => e.Hash).HasMaxLength(64).IsRequired().ValueGeneratedOnAdd();
        entity.HasIndex(e => new { e.EntityType, e.EntityId });
        entity.HasIndex(e => e.OccurredAt);
        // The chain of each building, and of the platform, is read in Id order (ADR 0020). No foreign key to the tenant,
        // so an audit chain never has to change when its building is removed.
        entity.HasIndex(e => new { e.TenantId, e.Id });
    }
}

internal sealed class DataProtectionKeyConfiguration : IEntityTypeConfiguration<DataProtectionKey>
{
    public void Configure(EntityTypeBuilder<DataProtectionKey> entity)
    {
        entity.ToTable("DataProtectionKey", "System");
        entity.Property(k => k.Id).UseIdentityByDefaultColumn();
        entity.Property(k => k.FriendlyName).HasMaxLength(200);
    }
}
