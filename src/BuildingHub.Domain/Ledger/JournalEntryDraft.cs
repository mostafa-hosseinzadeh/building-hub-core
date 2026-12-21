using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Ledger;

/// <summary>An entry a use case wants to post: a business date, a kind, a description and lines that balance within
/// each fund (R-0007 FR-3). <c>LedgerPostingService</c> posts it.</summary>
public sealed record JournalEntryDraft(DateOnly Date, JournalEntryKind Kind, string Description, IReadOnlyList<JournalLineDraft> Lines)
{
    /// <summary>The record that caused the entry, such as an expense; null for an adjusting entry.</summary>
    public JournalSource? Source { get; init; }

    /// <summary>The entry this one reverses; set exactly for <see cref="JournalEntryKind.Reversal"/>.</summary>
    public long? ReversesEntryId { get; init; }

    /// <summary>What is wrong with the entry by itself, before accounts and the fiscal year are looked up.</summary>
    public IReadOnlyList<DomainError> Validate()
    {
        if ((Kind == JournalEntryKind.Reversal) != ReversesEntryId.HasValue)
        {
            throw new InvalidOperationException("A reversal names the entry it reverses, and no other kind does.");
        }

        var errors = new List<DomainError>();
        TextRules.RequiredText(Description, JournalEntry.DescriptionMaxLength, "description", errors);
        if (Lines.Count == 0)
        {
            errors.Add(new DomainError(TextRules.Required, "lines"));
        }

        for (var i = 0; i < Lines.Count; i++)
        {
            if (Lines[i].Amount <= Money.Zero || Lines[i].Amount > JournalLine.MaxAmount)
            {
                errors.Add(new DomainError(PeopleErrors.OutOfRange, $"lines[{i}].amount"));
            }
        }

        // Amounts out of range are reported alone: a sum of them could overflow.
        if (errors.Count == 0 && Lines.GroupBy(l => l.Fund).Any(f => !Balance(f).IsZero))
        {
            errors.Add(new DomainError(LedgerErrors.FundUnbalanced));
        }

        return errors;
    }

    private static Money Balance(IEnumerable<JournalLineDraft> lines) =>
        Money.Sum(lines.Select(l => l.IsDebit ? l.Amount : -l.Amount));
}

/// <summary>One line of a draft: an amount debited or credited to an account in a fund.
/// <paramref name="TenureId"/> and <paramref name="ManagementTermId"/> name the sub-ledger: whose receivable or
/// advance, or which manager's term.</summary>
public sealed record JournalLineDraft(string AccountCode, FundCode Fund, bool IsDebit, Money Amount, long? TenureId = null, long? ManagementTermId = null)
{
    public static JournalLineDraft Debit(string accountCode, FundCode fund, Money amount, long? tenureId = null, long? managementTermId = null) =>
        new(accountCode, fund, true, amount, tenureId, managementTermId);

    public static JournalLineDraft Credit(string accountCode, FundCode fund, Money amount, long? tenureId = null, long? managementTermId = null) =>
        new(accountCode, fund, false, amount, tenureId, managementTermId);
}

/// <summary>The record behind an entry: its type name and id.</summary>
public sealed record JournalSource(string Type, long Id);
