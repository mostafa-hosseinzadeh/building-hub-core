using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Identity;

public enum PersonMergeStatus
{
    /// <summary>The person proved both sides in one bot session; the administrator has not decided.</summary>
    Pending,
    Approved,
    Refused,
}

/// <summary>
/// A merge of two verified persons (<c>Identity.PersonMerge</c>, central; ADR 0021 point 9; step T.3c), typically after
/// a number moved to a new messenger account and the person verified again as someone new. The person signs in to the
/// old account on the site and opens the bot from there in the chat verified as the new person, which proves both in
/// one session; the administrator then approves or refuses. On approval the old account survives with its credentials
/// and roles and takes the new mobile; the new person's records, memberships and messenger link move to it, and the
/// new person and their account are kept, locked, for the audit trail (owner's decisions at the start of step T.3c).
/// </summary>
public sealed class PersonMerge : TrackedEntity
{
    private PersonMerge()
    {
    }

    /// <summary>The old person, who survives.</summary>
    public long KeptPersonId { get; private set; }

    /// <summary>The new person, who is merged away.</summary>
    public long MergedPersonId { get; private set; }

    /// <summary>The old account, signed in on the site when the merge link was issued.</summary>
    public long RequestedByUserId { get; private set; }

    /// <summary>When the person confirmed in the bot.</summary>
    public DateTimeOffset RequestedAt { get; private set; }

    public PersonMergeStatus Status { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public long? DecidedByUserId { get; private set; }

    public bool IsPending => Status == PersonMergeStatus.Pending;

    public static PersonMerge Request(long keptPersonId, long mergedPersonId, long requestedByUserId, DateTimeOffset now) => new()
    {
        KeptPersonId = keptPersonId,
        MergedPersonId = mergedPersonId,
        RequestedByUserId = requestedByUserId,
        RequestedAt = now,
        Status = PersonMergeStatus.Pending,
    };

    public void Decide(bool approve, long administratorId, DateTimeOffset now)
    {
        if (!IsPending)
        {
            throw new InvalidOperationException("The merge was decided already.");
        }

        Status = approve ? PersonMergeStatus.Approved : PersonMergeStatus.Refused;
        DecidedAt = now;
        DecidedByUserId = administratorId;
    }
}
