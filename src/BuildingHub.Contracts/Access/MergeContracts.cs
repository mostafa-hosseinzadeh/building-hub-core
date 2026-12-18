namespace BuildingHub.Contracts.Access;

public enum PersonMergeStatus
{
    Pending,
    Approved,
    Refused,
}

/// <summary>One side of a merge as the administrator sees it: the verified person, their current mobile (null after a
/// move), their account and how many buildings they belong to.</summary>
public sealed record MergeSide(long PersonId, string Name, string? Mobile, long? UserId, string? UserName, int Buildings);

/// <summary>A merge of two verified persons (ADR 0021 point 9). <c>Kept</c> is the old person, whose account survives
/// and takes the merged person's mobile; <c>Merged</c> is the new person, verified in the chat that confirmed.</summary>
public sealed record PersonMergeItem(
    long Id,
    PersonMergeStatus Status,
    DateTimeOffset RequestedAt,
    MergeSide Kept,
    MergeSide Merged,
    DateTimeOffset? DecidedAt);
