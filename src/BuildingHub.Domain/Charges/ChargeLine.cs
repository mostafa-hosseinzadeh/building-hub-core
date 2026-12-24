using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using BuildingHub.Domain.Treasury;

namespace BuildingHub.Domain.Charges;

/// <summary>What the manager enters for a line of a charge or of a recurring charge (R-0008 FR-1 to FR-5). It follows
/// <paramref name="RuleId"/> or has <paramref name="Settings"/> of its own. <paramref name="Amount"/> is the total, or the
/// amount of each apartment for <see cref="SplitMethod.Fixed"/>; a manual list has <paramref name="ApartmentAmounts"/>
/// instead.</summary>
public sealed record ChargeLineInput(
    long CategoryId,
    long? BlockId,
    long? Amount,
    long? RuleId,
    RuleSettings? Settings,
    long? ExpenseId,
    string? Note,
    IReadOnlyList<long> ExemptApartmentIds,
    IReadOnlyList<ApartmentAmount> ApartmentAmounts);

/// <summary>An amount of a manual list, in rials.</summary>
public sealed record ApartmentAmount(long ApartmentId, long Rials);

/// <summary>
/// A cost to split (<c>Charges.ChargeLine</c>, R-0008 FR-2) in a <see cref="ChargeBatch"/> or a
/// <see cref="RecurringCharge"/>. Lines of a draft are replaced as a whole; issuing fixes them with the rule version they
/// follow and its settings (R-0006 FR-7).
/// </summary>
public sealed class ChargeLine : TrackedEntity, ITenantOwned
{
    public const int NoteMaxLength = 200;

    private readonly List<ChargeLineApartment> _apartments = [];

    private ChargeLine()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    /// <summary>The charge of the line; null for a line of a recurring charge.</summary>
    public long? BatchId { get; private set; }

    public long? RecurringChargeId { get; private set; }

    /// <summary>The place in the list, from 0.</summary>
    public int Position { get; private set; }

    /// <summary>The category says who pays, to which fund and income account.</summary>
    public long CategoryId { get; private set; }

    /// <summary>The block whose apartments pay, or null for the whole building (R-0028 FR-6).</summary>
    public long? BlockId { get; private set; }

    /// <summary>Null exactly for a manual list.</summary>
    public Money? Amount { get; private set; }

    /// <summary>The rule the line follows, or null when it has settings of its own (FR-5).</summary>
    public long? RuleId { get; private set; }

    /// <summary>The version of the rule an issued line followed; null before that.</summary>
    public long? RuleVersionId { get; private set; }

    /// <summary>The line's own settings, or once issued those of the version it followed.</summary>
    public RuleSettings? Settings { get; private set; }

    /// <summary>The expense the line recovers.</summary>
    public long? ExpenseId { get; private set; }

    /// <summary>A text for the statement.</summary>
    public string? Note { get; private set; }

    /// <summary>The apartments that are exempt, or those of a manual list with their amounts.</summary>
    public IReadOnlyCollection<ChargeLineApartment> Apartments => _apartments;

    /// <summary>Checks what does not need the database. <paramref name="recurring"/> lines recover no expense, which
    /// belongs to one period.</summary>
    public static Result<ChargeLine> Create(ChargeLineInput input, int position, bool recurring)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        if (input.RuleId is null == input.Settings is null)
        {
            errors.Add(new DomainError(input.RuleId is null ? PeopleErrors.Required : PeopleErrors.NotApplicable, "settings"));
        }

        input.Settings?.Validate(errors);
        CheckAmounts(input, errors);
        if (recurring && input.ExpenseId is not null)
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "expenseId"));
        }

        var note = TextRules.OptionalText(input.Note, NoteMaxLength, "note", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<ChargeLine>(errors);
        }

        var line = new ChargeLine
        {
            Position = position,
            CategoryId = input.CategoryId,
            BlockId = input.BlockId,
            Amount = input.Amount is { } rials ? Money.FromRials(rials) : null,
            RuleId = input.RuleId,
            Settings = input.Settings,
            ExpenseId = input.ExpenseId,
            Note = note,
        };
        line._apartments.AddRange(input.ExemptApartmentIds.Select(id => new ChargeLineApartment(id, null)));
        line._apartments.AddRange(input.ApartmentAmounts.Select(a => new ChargeLineApartment(a.ApartmentId, Money.FromRials(a.Rials))));
        return line;
    }

    /// <summary>The same line for a charge made from a recurring one.</summary>
    internal ChargeLine Copy()
    {
        var copy = new ChargeLine
        {
            Position = Position,
            CategoryId = CategoryId,
            BlockId = BlockId,
            Amount = Amount,
            RuleId = RuleId,
            Settings = Settings,
            Note = Note,
        };
        copy._apartments.AddRange(_apartments.Select(a => new ChargeLineApartment(a.ApartmentId, a.Amount)));
        return copy;
    }

    /// <summary>Fixes the version an issued line follows, with its settings.</summary>
    internal void Follow(RuleVersion version) => (RuleVersionId, Settings) = (version.Id, version.Settings);

    private static void CheckAmounts(ChargeLineInput input, List<DomainError> errors)
    {
        // Whether a rule asks for a manual list is known only with the version in force in the period.
        var isList = input.Settings is { } settings ? settings.SplitMethod == SplitMethod.ManualList : input.ApartmentAmounts.Count > 0;
        if (!isList)
        {
            if (input.ApartmentAmounts.Count > 0)
            {
                errors.Add(new DomainError(PeopleErrors.NotApplicable, "apartmentAmounts"));
            }

            if (input.Amount is { } amount)
            {
                TreasuryRules.CheckAmount(amount, "amount", errors);
            }
            else
            {
                errors.Add(new DomainError(PeopleErrors.Required, "amount"));
            }
        }
        else
        {
            if (input.Amount is not null)
            {
                errors.Add(new DomainError(PeopleErrors.NotApplicable, "amount"));
            }

            // An apartment that is not listed has no share, so nothing is left to exempt.
            if (input.ExemptApartmentIds.Count > 0)
            {
                errors.Add(new DomainError(PeopleErrors.NotApplicable, "exemptApartmentIds"));
            }

            if (input.ApartmentAmounts.Count == 0)
            {
                errors.Add(new DomainError(PeopleErrors.Required, "apartmentAmounts"));
            }

            for (var i = 0; i < input.ApartmentAmounts.Count; i++)
            {
                TreasuryRules.CheckAmount(input.ApartmentAmounts[i].Rials, $"apartmentAmounts[{i}].amount", errors);
            }
        }

        if (input.ExemptApartmentIds.Distinct().Count() != input.ExemptApartmentIds.Count)
        {
            errors.Add(new DomainError(PeopleErrors.Duplicate, "exemptApartmentIds"));
        }

        if (input.ApartmentAmounts.DistinctBy(a => a.ApartmentId).Count() != input.ApartmentAmounts.Count)
        {
            errors.Add(new DomainError(PeopleErrors.Duplicate, "apartmentAmounts"));
        }
    }
}

/// <summary>What a line says about one apartment (<c>Charges.ChargeLineApartment</c>): its amount in a manual list, or
/// without an amount that it is exempt (R-0008 FR-3, FR-4).</summary>
public sealed class ChargeLineApartment : TrackedEntity, ITenantOwned
{
    internal ChargeLineApartment(long apartmentId, Money? amount) => (ApartmentId, Amount) = (apartmentId, amount);

    private ChargeLineApartment()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long ChargeLineId { get; private set; }

    public long ApartmentId { get; private set; }

    public Money? Amount { get; private set; }
}
