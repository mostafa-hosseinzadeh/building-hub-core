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

    /// <summary>Lets the entry use deactivated accounts: only closing a year and taking its closing back do, because an
    /// account may have been deactivated in between.</summary>
    public bool AllowsInactiveAccounts { get; init; }

    /// <summary>Whether the kind says nothing by itself. A move of money between accounts, a reimbursement and an opening
    /// balance may go without a description: their kind and lines say what happened.</summary>
    public bool NeedsDescription =>
        Kind is not (JournalEntryKind.CashDeposit or JournalEntryKind.AccountTransfer or JournalEntryKind.Reimbursement or JournalEntryKind.Opening);

    /// <summary>The entry that takes <paramref name="entry"/> back (R-0007 FR-3): the same lines, block included, with
    /// debit and credit swapped, and the reason as its description.</summary>
    public static JournalEntryDraft ReversalOf(
        JournalEntry entry,
        DateOnly date,
        string reason,
        IReadOnlyDictionary<long, string> accountCodes,
        IReadOnlyDictionary<long, FundCode> funds)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(accountCodes);
        ArgumentNullException.ThrowIfNull(funds);
        var lines = entry.Lines.OrderBy(l => l.Id).Select(l =>
        {
            var wasDebit = l.Debit.IsPositive;
            return new JournalLineDraft(accountCodes[l.AccountId], funds[l.FundId], !wasDebit, wasDebit ? l.Debit : l.Credit, l.TenureId, l.ManagementTermId, l.BlockId);
        });
        return new JournalEntryDraft(date, JournalEntryKind.Reversal, reason, [.. lines]) { ReversesEntryId = entry.Id };
    }

    /// <summary>What is wrong with the entry by itself, before accounts and the fiscal year are looked up.</summary>
    public IReadOnlyList<DomainError> Validate()
    {
        if ((Kind == JournalEntryKind.Reversal) != ReversesEntryId.HasValue)
        {
            throw new InvalidOperationException("A reversal names the entry it reverses, and no other kind does.");
        }

        var errors = new List<DomainError>();
        if (NeedsDescription)
        {
            TextRules.RequiredText(Description, JournalEntry.DescriptionMaxLength, "description", errors);
        }
        else
        {
            TextRules.OptionalText(Description, JournalEntry.DescriptionMaxLength, "description", errors);
        }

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
/// advance, or which manager's term. <paramref name="BlockId"/> is the block of the record behind the line, or null for the
/// whole building.</summary>
/// <remarks>A line of the bank or the cash box goes to the open money account; only the entry that empties a replaced
/// bank account names <see cref="MoneyAccountId"/>. A reversal does not copy it, so a replaced account stays at
/// zero.</remarks>
public sealed record JournalLineDraft(
    string AccountCode, FundCode Fund, bool IsDebit, Money Amount, long? TenureId = null, long? ManagementTermId = null, long? BlockId = null)
{
    /// <summary>The money account of the line when it is not the open one.</summary>
    public long? MoneyAccountId { get; init; }

    public static JournalLineDraft Debit(
        string accountCode, FundCode fund, Money amount, long? tenureId = null, long? managementTermId = null, long? blockId = null) =>
        new(accountCode, fund, true, amount, tenureId, managementTermId, blockId);

    public static JournalLineDraft Credit(
        string accountCode, FundCode fund, Money amount, long? tenureId = null, long? managementTermId = null, long? blockId = null) =>
        new(accountCode, fund, false, amount, tenureId, managementTermId, blockId);
}

/// <summary>The record behind an entry: its type name and id.</summary>
public sealed record JournalSource(string Type, long Id);
