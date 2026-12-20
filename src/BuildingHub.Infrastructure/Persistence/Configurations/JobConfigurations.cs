using BuildingHub.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class JobLeaseConfiguration : IEntityTypeConfiguration<JobLease>
{
    public void Configure(EntityTypeBuilder<JobLease> entity)
    {
        entity.ToTable("JobLease", "System");
        entity.HasKey(l => l.Name);
        entity.Property(l => l.Name).HasMaxLength(JobLease.MaxNameLength).IsUnicode(false);
        entity.Property(l => l.LeasedBy).HasMaxLength(200);
        entity.Property(l => l.Checkpoint).HasMaxLength(JobLease.MaxCheckpointLength);
    }
}

internal sealed class JobRunConfiguration : IEntityTypeConfiguration<JobRun>
{
    public void Configure(EntityTypeBuilder<JobRun> entity)
    {
        entity.ToTable("JobRun", "System");
        entity.Property(r => r.JobName).HasMaxLength(JobLease.MaxNameLength).IsUnicode(false);
        entity.MapEnumAsText(r => r.Trigger, nameof(JobRun.Trigger));
        entity.MapEnumAsText(r => r.Outcome, nameof(JobRun.Outcome));
        entity.Property(r => r.Instance).HasMaxLength(200);
        entity.Property(r => r.CorrelationId).HasMaxLength(64).IsUnicode(false);
        entity.Property(r => r.Error).HasMaxLength(JobRun.MaxErrorLength);

        // The history is read by job and start, newest first; the cleanup reads by start (JOB-09).
        entity.HasIndex(r => new { r.JobName, r.StartedAt });
        entity.HasIndex(r => r.StartedAt);
    }
}
