using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.People;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class PersonConfiguration : IEntityTypeConfiguration<Person>
{
    public void Configure(EntityTypeBuilder<Person> entity)
    {
        entity.ToTable("Person", "People");
        entity.MapTenantOwned();
        entity.Property(p => p.DisplayName).HasMaxLength(Person.DisplayNameMaxLength).IsRequired();
        entity.Property(p => p.Phone).HasMaxLength(20);
        entity.Property(p => p.Email).HasMaxLength(Domain.Access.AccountRules.EmailMaxLength);
        // In a building, a person links to at most one account and an account to at most one person (R-0002 FR-1).
        entity.HasIndex(p => new { p.TenantId, p.UserAccountId }).IsUnique().HasDatabaseName("IX_Person_UserAccountId");
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(p => p.UserAccountId).OnDelete(DeleteBehavior.Restrict);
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
        entity.HasOne<Person>().WithMany()
            .HasForeignKey(t => new { t.TenantId, t.ContactPersonId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(t => t.CoOwners).WithOne()
            .HasForeignKey(c => new { c.TenantId, c.TenureId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Cascade);
        entity.Navigation(t => t.CoOwners).HasField("_coOwners");
        entity.HasIndex(t => new { t.TenantId, t.ApartmentId, t.Kind, t.FromDate }).HasDatabaseName("IX_Tenure_ApartmentId_Kind_FromDate");
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Tenure_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
            t.HasCheckConstraint("CK_Tenure_Contact", "\"Kind\" = 'Residency' OR \"ContactPersonId\" IS NULL");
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
        entity.HasOne<Person>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.PersonId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(c => new { c.TenantId, c.TenureId, c.PersonId }).IsUnique().HasDatabaseName("IX_CoOwner_TenureId_PersonId");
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
