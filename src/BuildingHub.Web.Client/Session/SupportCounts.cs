using BuildingHub.Contracts.Support;
using BuildingHub.Web.Client.Api;
using BuildingHub.Web.Client.Layout;

namespace BuildingHub.Web.Client.Session;

/// <summary>
/// What waits for the signed-in user in support (R-0024 FR-7): unread tickets and feedback replies, and for the
/// administrator unread tickets of every building and feedback without a reply. The menu shows the counts; a page that
/// reads a ticket or the feedback refreshes them, since reading marks them read on the server.
/// </summary>
public sealed class SupportCounts(ApiClient api, SessionState session, TimeProvider clock)
{
    /// <summary>How long the menu reuses the counts before it asks again on the next page change.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);

    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public SupportSummary? Summary { get; private set; }

    public event Action? Changed;

    /// <summary>The count for a menu link's badge, or 0.</summary>
    public int For(MenuBadge badge) => Summary is not { } s ? 0 : badge switch
    {
        MenuBadge.Tickets => s.UnreadTickets,
        MenuBadge.Feedback => s.UnreadFeedbackReplies,
        MenuBadge.TicketDesk => s.AdministratorUnreadTickets ?? 0,
        MenuBadge.FeedbackDesk => s.UnansweredFeedback ?? 0,
        _ => 0,
    };

    /// <summary>Asks the server again, unless the counts are recent and <paramref name="force"/> is false. A failure
    /// keeps the counts shown: they are a hint, and every page loads its own data.</summary>
    public async Task RefreshAsync(bool force = false)
    {
        if (!session.IsAuthenticated || (!force && clock.GetUtcNow() - _loadedAt < MaxAge))
        {
            return;
        }

        _loadedAt = clock.GetUtcNow();
        var result = await api.GetSupportSummaryAsync();
        if (result.Value is { } summary && summary != Summary)
        {
            Summary = summary;
            Changed?.Invoke();
        }
    }
}
