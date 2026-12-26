using BuildingHub.Contracts.Charges;

namespace BuildingHub.Web.Client.Features.Charges;

/// <summary>A charge that is not issued yet, as typed; its lines are saved one by one.</summary>
public sealed class ChargeDraft(ChargeDetails saved)
{
    /// <summary>The longest name, as the server takes it.</summary>
    public const int NameMaxLength = 120;

    /// <summary>The longest name of a recurring charge; that of its charges has the month after it.</summary>
    public const int RecurringNameMaxLength = 100;

    public string? Name { get; set; } = saved.Charge.Name;

    public DateOnly? From { get; set; } = saved.Charge.From;

    public DateOnly? To { get; set; } = saved.Charge.To;

    public bool IsDirty => (Name ?? string.Empty).Trim() != saved.Charge.Name || From != saved.Charge.From || To != saved.Charge.To;

    public bool IsComplete => !string.IsNullOrWhiteSpace(Name) && From is { } from && To is { } to && from <= to;

    public SaveChargeRequest ToRequest(IEnumerable<ChargeLineDraft> lines) => new(Name!.Trim(), From!.Value, To!.Value, [.. lines.Select(l => l.ToRequest())]);
}
