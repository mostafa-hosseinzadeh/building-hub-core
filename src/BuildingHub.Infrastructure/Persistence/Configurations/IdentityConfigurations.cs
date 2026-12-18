using BuildingHub.Domain.Identity;
using BuildingHub.Domain.People;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class VerifiedPersonConfiguration : IEntityTypeConfiguration<VerifiedPerson>
{
    public void Configure(EntityTypeBuilder<VerifiedPerson> entity)
    {
        entity.ToTable("Person", "Identity");
        entity.MapTracked();
        entity.Property(p => p.Mobile).HasMaxLength(20);
        entity.Property(p => p.FirstName).HasMaxLength(BuildingParty.NameMaxLength).IsRequired();
        entity.Property(p => p.LastName).HasMaxLength(BuildingParty.NameMaxLength).IsRequired();
        entity.Property(p => p.NationalCode).HasMaxLength(10);
        entity.Ignore(p => p.DisplayName);
        // As MapEnumAsText does, with the table's name in the constraint's.
        entity.Property(p => p.Method).HasConversion<string>().HasMaxLength(40);
        entity.ToTable(t => t.HasCheckConstraint("CK_Person_Method", "\"Method\" IN ('Messenger', 'Manual')"));
        // A mobile is verified for one person, a national code belongs to one person, and a person owns at most one
        // account (ADR 0021 point 1).
        entity.HasIndex(p => p.Mobile).IsUnique().HasFilter("\"Mobile\" IS NOT NULL").HasDatabaseName("IX_Person_Mobile");
        // A mobile is taken away only by a number move, which records when (ADR 0021 point 7).
        entity.ToTable(t => t.HasCheckConstraint("CK_Person_Mobile", "\"Mobile\" IS NOT NULL OR \"MobileReleasedAt\" IS NOT NULL"));
        entity.HasIndex(p => p.NationalCode).IsUnique().HasFilter("\"NationalCode\" IS NOT NULL").HasDatabaseName("IX_Person_NationalCode");
        entity.HasIndex(p => p.UserAccountId).IsUnique().HasFilter("\"UserAccountId\" IS NOT NULL").HasDatabaseName("IX_Person_UserAccountId");
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(p => p.UserAccountId).OnDelete(DeleteBehavior.Restrict);
        // A merged person gave their mobile to the survivor (ADR 0021 point 9).
        entity.HasOne<VerifiedPerson>().WithMany().HasForeignKey(p => p.MergedIntoId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint("CK_Person_MergedIntoId", "\"MergedIntoId\" IS NULL OR \"Mobile\" IS NULL"));
    }
}

internal sealed class PersonMergeConfiguration : IEntityTypeConfiguration<PersonMerge>
{
    public void Configure(EntityTypeBuilder<PersonMerge> entity)
    {
        entity.ToTable("PersonMerge", "Identity");
        entity.MapTracked();
        entity.MapEnumAsText(m => m.Status, nameof(PersonMerge.Status));
        entity.Ignore(m => m.IsPending);
        entity.HasOne<VerifiedPerson>().WithMany().HasForeignKey(m => m.KeptPersonId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<VerifiedPerson>().WithMany().HasForeignKey(m => m.MergedPersonId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(m => m.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(m => m.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint("CK_PersonMerge_Persons", "\"KeptPersonId\" <> \"MergedPersonId\""));
        // One open merge per pair; the administrator sees the newest first.
        entity.HasIndex(m => new { m.KeptPersonId, m.MergedPersonId }).IsUnique().HasFilter("\"Status\" = 'Pending'").HasDatabaseName("IX_PersonMerge_Pending");
        entity.HasIndex(m => m.MergedPersonId);
        entity.HasIndex(m => m.RequestedAt);
    }
}

internal sealed class MobileLookupDayConfiguration : IEntityTypeConfiguration<MobileLookupDay>
{
    public void Configure(EntityTypeBuilder<MobileLookupDay> entity)
    {
        entity.ToTable("MobileLookupDay", "Identity");
        entity.HasKey(d => new { d.UserId, d.Day });
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        entity.ToTable(t => t.HasCheckConstraint("CK_MobileLookupDay_Count", "\"Count\" >= 0"));
    }
}
