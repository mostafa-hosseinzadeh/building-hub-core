using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>An amount for each of a few funds, each up to what the fund has or owes. With one fund it is just an amount
/// (prototypes/m3/money.html, manager-account.html).</summary>
public sealed class FundAmounts
{
    private readonly Dictionary<FundCode, long?> _amounts;

    /// <summary>Starts with everything, which is what is deposited or paid back most of the time.</summary>
    public FundAmounts(IEnumerable<FundAmount> limits)
    {
        Limits = [.. limits.Where(l => l.Amount > 0)];
        _amounts = Limits.ToDictionary(l => l.Fund, l => (long?)l.Amount);
    }

    public IReadOnlyList<FundAmount> Limits { get; }

    public long? this[FundCode fund]
    {
        get => _amounts.GetValueOrDefault(fund);
        set => _amounts[fund] = value;
    }

    public bool IsOver(FundAmount limit)
    {
        ArgumentNullException.ThrowIfNull(limit);
        return this[limit.Fund] > limit.Amount;
    }

    /// <summary>The funds with an amount, in the order they are sent.</summary>
    public IReadOnlyList<FundAmount> Chosen => [.. Limits.Where(l => this[l.Fund] is { } amount && amount != 0).Select(l => new FundAmount(l.Fund, this[l.Fund]!.Value))];

    public bool IsReady => Chosen.Count > 0 && Chosen.All(c => c.Amount > 0) && !Limits.Any(IsOver);
}
