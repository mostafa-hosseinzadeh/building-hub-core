using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class BuildingPartyConfiguration : IEntityTypeConfiguration<BuildingParty>
{
    public void Configure(EntityTypeBuilder<BuildingParty> entity)
    {
        entity.ToTable("BuildingParty", "People");
        entity.MapTenantOwned();
        entity.MapEnumAsText(p => p.Kind, nameof(BuildingParty.Kind));
        entity.Property(p => p.FirstName).HasMaxLength(BuildingParty.NameMaxLength);
        entity.Property(p => p.LastName).HasMaxLength(BuildingParty.NameMaxLength);
        entity.Property(p => p.LegalName).HasMaxLength(BuildingParty.LegalNameMaxLength);
        entity.Property(p => p.DisplayName).HasMaxLength(BuildingParty.LegalNameMaxLength + 1).IsRequired();
        entity.Property(p => p.Mobile).HasMaxLength(20);
        entity.Property(p => p.NationalCode).HasMaxLength(11);
        entity.Property(p => p.Email).HasMaxLength(Domain.Access.AccountRules.EmailMaxLength);
        entity.Ignore(p => p.IsLinked);
        entity.Ignore(p => p.IsInvitable);
        // In a building, a verified person is linked to at most one record (ADR 0021 point 4).
        entity.HasIndex(p => new { p.TenantId, p.PersonId }).IsUnique().HasFilter("\"PersonId\" IS NOT NULL").HasDatabaseName("IX_BuildingParty_PersonId");
        entity.HasIndex(p => new { p.TenantId, p.Mobile }).HasDatabaseName("IX_BuildingParty_Mobile");
        entity.HasIndex(p => new { p.TenantId, p.NationalCode }).HasDatabaseName("IX_BuildingParty_NationalCode");
        entity.HasOne<VerifiedPerson>().WithMany().HasForeignKey(p => p.PersonId).OnDelete(DeleteBehavior.Restrict);
        // An acceptance waiting for the manager (ADR 0021 point 4): at most one per person in a building.
        entity.HasIndex(p => new { p.TenantId, p.PendingPersonId }).IsUnique().HasFilter("\"PendingPersonId\" IS NOT NULL").HasDatabaseName("IX_BuildingParty_PendingPersonId");
        entity.HasOne<VerifiedPerson>().WithMany().HasForeignKey(p => p.PendingPersonId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_BuildingParty_Kind",
                "(\"Kind\" = 'Real' AND \"FirstName\" IS NOT NULL AND \"LastName\" IS NOT NULL AND \"LegalName\" IS NULL)"
                + " OR (\"Kind\" = 'Legal' AND \"LegalName\" IS NOT NULL AND \"FirstName\" IS NULL AND \"LastName\" IS NULL AND \"PersonId\" IS NULL AND \"PendingPersonId\" IS NULL)");
        });
    }
}

internal sealed class TenureConfiguration : IEntityTypeConfiguration<Tenure>
{
    public void Configure(EntityTypeBuilder<Tenure> entity)
    {
        entity.ToTable("Tenure", "People");
        entity.MapTenantOwned();
        entity.MapEnumAsText(t => t.Kind, nameof(Tenure.Kind));
        entity.HasOne<Apartment>().WithMany()
            .HasForeignKey(t => new { t.TenantId, t.ApartmentId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<BuildingParty>().WithMany()
            .HasForeignKey(t => new { t.TenantId, t.ContactPartyId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(t => t.CoOwners).WithOne()
            .HasForeignKey(c => new { c.TenantId, c.TenureId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Cascade);
        entity.Navigation(t => t.CoOwners).HasField("_coOwners");
        entity.HasIndex(t => new { t.TenantId, t.ApartmentId, t.Kind, t.FromDate }).HasDatabaseName("IX_Tenure_ApartmentId_Kind_FromDate");
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Tenure_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
            t.HasCheckConstraint("CK_Tenure_Contact", "\"Kind\" = 'Residency' OR \"ContactPartyId\" IS NULL");
        });
        // No overlapping tenures of one kind (R-0002 FR-8): the migration adds EX_Tenure_NoOverlap.
    }
}

internal sealed class CoOwnerConfiguration : IEntityTypeConfiguration<CoOwner>
{
    public void Configure(EntityTypeBuilder<CoOwner> entity)
    {
        entity.ToTable("CoOwner", "People");
        entity.MapTenantOwned();
        entity.Property(c => c.SharePercent).HasPrecision(5, 2);
        entity.HasOne<BuildingParty>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.PartyId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(c => new { c.TenantId, c.TenureId, c.PartyId }).IsUnique().HasDatabaseName("IX_CoOwner_TenureId_PersonId");
        entity.ToTable(t => t.HasCheckConstraint("CK_CoOwner_SharePercent", "\"SharePercent\" > 0 AND \"SharePercent\" <= 100"));
    }
}

internal sealed class HeadcountConfiguration : IEntityTypeConfiguration<Headcount>
{
    public void Configure(EntityTypeBuilder<Headcount> entity)
    {
        entity.ToTable("Headcount", "People");
        entity.MapTenantOwned();
        entity.HasOne<Apartment>().WithMany()
            .HasForeignKey(h => new { h.TenantId, h.ApartmentId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Headcount_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
            t.HasCheckConstraint("CK_Headcount_Count", $"\"Count\" BETWEEN 0 AND {Headcount.MaxCount}");
        });
        // No overlapping headcounts (R-0002 FR-8): the migration adds EX_Headcount_NoOverlap.
    }
}

internal sealed class VacancyPeriodConfiguration : IEntityTypeConfiguration<VacancyPeriod>
{
    public void Configure(EntityTypeBuilder<VacancyPeriod> entity)
    {
        entity.ToTable("VacancyPeriod", "People");
        entity.MapTenantOwned();
        entity.Property(v => v.Note).HasMaxLength(VacancyPeriod.NoteMaxLength);
        entity.HasOne<Apartment>().WithMany()
            .HasForeignKey(v => new { v.TenantId, v.ApartmentId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint("CK_VacancyPeriod_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\""));
        // No overlapping vacancy periods: the migration adds EX_VacancyPeriod_NoOverlap.
    }
}
