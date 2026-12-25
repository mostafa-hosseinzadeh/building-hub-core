using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>The name of one holder, as typed.</summary>
public sealed class HolderDraft
{
    public string? Name { get; set; }
}

/// <summary>The building's bank account as typed (R-0029 FR-1, FR-6), amounts in rials.</summary>
public sealed class BankAccountDraft
{
    /// <summary>As many holders as the server takes.</summary>
    public const int MaxHolders = 5;

    public long? BankId { get; set; }

    public string? AccountNumber { get; set; }

    public string? Iban { get; set; }

    public string? CardNumber { get; set; }

    public string? BranchName { get; set; }

    public string? BranchCode { get; set; }

    public List<HolderDraft> Holders { get; } = [];

    public long? Reserve { get; set; }

    public long? BankBalance { get; set; }

    public long? BuildingBalance { get; set; }

    public bool HasHolder => Holders.Exists(h => !string.IsNullOrWhiteSpace(h.Name));

    public bool IsComplete =>
        BankId is not null && !string.IsNullOrWhiteSpace(AccountNumber) && HasHolder && Reserve is not null && BankBalance is not null && BuildingBalance is not null;

    /// <summary>The holder's own withdrawable money of that day (FR-6): what the bank shows less the reserve and the
    /// building's part. Below zero, building money was missing already.</summary>
    public long? PersonalBalance => BankBalance is { } bank && BuildingBalance is { } building ? bank - (Reserve ?? 0) - building : null;

    public static BankAccountDraft New() => new() { Holders = { new HolderDraft() }, Reserve = 0 };

    public static BankAccountDraft From(BankAccountItem account)
    {
        ArgumentNullException.ThrowIfNull(account);
        var draft = new BankAccountDraft
        {
            BankId = account.Bank.Id,
            AccountNumber = account.AccountNumber.Number,
            Iban = Text(account.Iban),
            CardNumber = Text(account.CardNumber),
            BranchName = account.BranchName,
            BranchCode = account.BranchCode,
            Reserve = account.Reserve,
            BankBalance = account.OpeningBankBalance,
            BuildingBalance = account.OpeningBuildingBalance,
        };
        draft.Holders.AddRange(account.HolderNames.Select(n => new HolderDraft { Name = n }));
        return draft;
    }

    public SaveBankAccountRequest ToRequest(string? code, long? approvalId) => new(
        BankId!.Value,
        AccountNumber?.Trim(),
        Blank(BranchName),
        Blank(BranchCode),
        [.. Sent.Select(h => h.Name!.Trim())],
        Blank(Iban),
        Blank(CardNumber),
        Reserve!.Value,
        BankBalance!.Value,
        BuildingBalance!.Value,
        code,
        approvalId);

    /// <summary>The place of a holder among the ones sent, by which the server names its errors; below zero for an empty
    /// one.</summary>
    public int IndexOf(HolderDraft holder) => Sent.ToList().IndexOf(holder);

    private IEnumerable<HolderDraft> Sent => Holders.Where(h => !string.IsNullOrWhiteSpace(h.Name));

    private static string? Text(BankAccountNumber? number) => number is null ? null : TreasuryText.Number(number.Number, number.Last4);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
