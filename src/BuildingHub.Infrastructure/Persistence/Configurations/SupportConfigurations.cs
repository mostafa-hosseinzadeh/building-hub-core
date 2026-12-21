using BuildingHub.Domain.Files;
using BuildingHub.Domain.Support;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> entity)
    {
        entity.ToTable("Ticket", "Support");
        entity.MapTenantOwned();
        entity.MapEnumAsText(t => t.Category, nameof(Ticket.Category));
        entity.MapEnumAsText(t => t.State, nameof(Ticket.State));
        entity.MapNullableEnumAsText(t => t.Decision, nameof(Ticket.Decision));
        entity.Property(t => t.Subject).HasMaxLength(Ticket.SubjectMaxLength).IsRequired();
        entity.Property(t => t.RequestedRoute).HasMaxLength(Tenant.RouteMaxLength);
        entity.Property(t => t.Mobile).HasMaxLength(20);
        entity.Ignore(t => t.IsTyped);
        entity.Ignore(t => t.IsActive);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(t => t.OpenedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(t => t.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);

        // PartyId is kept as data, without a foreign key: the manager may merge the record away later, and the ticket
        // keeps the mobile it was opened for.
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Ticket_TypedData",
            "(\"Category\" = 'RouteChange' AND \"RequestedRoute\" IS NOT NULL AND \"PartyId\" IS NULL AND \"Mobile\" IS NULL)"
            + " OR (\"Category\" = 'ManualVerification' AND \"RequestedRoute\" IS NULL AND \"PartyId\" IS NOT NULL AND \"Mobile\" IS NOT NULL)"
            + " OR (\"Category\" NOT IN ('RouteChange', 'ManualVerification') AND \"RequestedRoute\" IS NULL AND \"PartyId\" IS NULL AND \"Mobile\" IS NULL)"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Ticket_Ended",
            "(\"State\" IN ('Resolved', 'Closed') AND \"EndedAt\" IS NOT NULL) OR (\"State\" NOT IN ('Resolved', 'Closed') AND \"EndedAt\" IS NULL)"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Ticket_Waiting",
            "\"WaitingSince\" IS NULL OR \"State\" IN ('Open', 'WaitingForAdministrator')"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Ticket_Decision",
            "(\"Decision\" IS NULL AND \"DecidedAt\" IS NULL AND \"DecidedByUserId\" IS NULL) OR (\"Decision\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND \"DecidedByUserId\" IS NOT NULL)"));

        // The manager's list in a building, newest activity first; the administrator's across buildings, and the oldest
        // unanswered ticket.
        entity.HasIndex(t => new { t.TenantId, t.LastActivityAt });
        entity.HasIndex(t => t.LastActivityAt);
        entity.HasIndex(t => t.WaitingSince);
    }
}

internal sealed class TicketMessageConfiguration : IEntityTypeConfiguration<TicketMessage>
{
    public void Configure(EntityTypeBuilder<TicketMessage> entity)
    {
        entity.ToTable("TicketMessage", "Support");
        entity.MapTenantOwned();
        entity.Property(m => m.Body).HasMaxLength(TicketMessage.BodyMaxLength).IsRequired();
        entity.HasOne<Ticket>().WithMany()
            .HasForeignKey(m => new { m.TenantId, m.TicketId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(m => m.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(m => new { m.TenantId, m.TicketId, m.SentAt });
    }
}

internal sealed class TicketAttachmentConfiguration : IEntityTypeConfiguration<TicketAttachment>
{
    public void Configure(EntityTypeBuilder<TicketAttachment> entity)
    {
        entity.ToTable("TicketAttachment", "Support");
        entity.MapTenantOwned();
        entity.HasOne<TicketMessage>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.TicketMessageId }).HasPrincipalKey(m => new { m.TenantId, m.Id }).OnDelete(DeleteBehavior.Restrict);

        // A file has one owner, and an owned file cannot be deleted (R-0017 FR-5).
        entity.HasOne<StoredFile>().WithMany().HasForeignKey(a => a.FileId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(a => a.FileId).IsUnique();
    }
}

internal sealed class FeedbackConfiguration : IEntityTypeConfiguration<Feedback>
{
    public void Configure(EntityTypeBuilder<Feedback> entity)
    {
        entity.ToTable("Feedback", "Support");
        entity.MapTracked();
        entity.MapEnumAsText(f => f.Kind, nameof(Feedback.Kind));
        entity.Property(f => f.Message).HasMaxLength(Feedback.MessageMaxLength).IsRequired();
        entity.Property(f => f.Page).HasMaxLength(Feedback.PageMaxLength);
        entity.Property(f => f.Reply).HasMaxLength(Feedback.MessageMaxLength);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(f => f.RepliedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<StoredFile>().WithMany().HasForeignKey(f => f.ScreenshotFileId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(f => f.ScreenshotFileId).IsUnique().HasFilter("\"ScreenshotFileId\" IS NOT NULL");
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Feedback_Reply",
            "(\"Reply\" IS NULL AND \"RepliedAt\" IS NULL AND \"RepliedByUserId\" IS NULL) OR (\"Reply\" IS NOT NULL AND \"RepliedAt\" IS NOT NULL AND \"RepliedByUserId\" IS NOT NULL)"));

        // A user's own list, and the administrator's newest first.
        entity.HasIndex(f => new { f.UserId, f.SentAt });
        entity.HasIndex(f => f.SentAt);
    }
}
