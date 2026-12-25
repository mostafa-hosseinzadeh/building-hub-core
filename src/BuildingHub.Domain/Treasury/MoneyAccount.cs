using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Treasury;

/// <summary>Where the building keeps money.</summary>
public enum MoneyAccountKind
{
    Bank,
    CashBox,
}

/// <summary>A bank of the installation's list (<c>Treasury.Bank</c>, R-0029 FR-2), shared by all buildings. The migration
/// adds the banks the central bank of Iran lists.</summary>
public sealed class Bank : TrackedEntity
{
    public const int NameMaxLength = 60;

    /// <summary>What a bank keeps from the opening of an account at most, unless its own row says otherwise.</summary>
    public const long DefaultMaxReserve = 1_000_000;

    private Bank()
    {
        NameFa = "";
        NameEn = "";
    }

    public string NameFa { get; private set; }

    public string NameEn { get; private set; }

    /// <summary>The largest reserve of an account, in rials.</summary>
    public Money MaxReserve { get; private set; }
}

/// <summary>What the manager enters for the building's bank account (R-0029 FR-1, FR-6), amounts in rials.
/// <paramref name="BuildingBalance"/> is the building's part of <paramref name="BankBalance"/> on the day the account was
/// added.</summary>
public sealed record BankAccountInput(
    long BankId,
    string? AccountNumber,
    string? BranchName,
    string? BranchCode,
    IReadOnlyList<string?>? HolderNames,
    string? Iban,
    string? CardNumber,
    long Reserve,
    long BankBalance,
    long BuildingBalance);

/// <summary>A bank account that passed <see cref="MoneyAccount.Check"/>: text cleaned, numbers normalised, by kind.</summary>
public sealed record CheckedBankAccount(
    long BankId,
    string? BranchName,
    string? BranchCode,
    string HolderNames,
    IReadOnlyDictionary<BankNumberKind, string> Numbers,
    Money Reserve,
    Money BankBalance,
    Money BuildingBalance);

/// <summary>
/// The building's bank account or cash box (<c>Treasury.MoneyAccount</c>, R-0012 FR-4, R-0029). A building has one open
/// account of each kind; a replaced bank account stays, closed, with its lines in the ledger. Its numbers are rows of
/// <see cref="MoneyAccountNumber"/>. The balances here are those of the first day, as the manager entered them: what
/// the building has now is in the ledger.
/// </summary>
public sealed class MoneyAccount : TrackedEntity, ITenantOwned
{
    public const int BranchNameMaxLength = 60;
    public const int BranchCodeMaxLength = 10;
    public const int MaxHolders = 5;

    /// <summary>Room for the names of all holders, one in a line.</summary>
    public const int HolderNamesMaxLength = (MaxHolders * BuildingParty.LegalNameMaxLength) + MaxHolders - 1;

    private const char Separator = '\n';

    private MoneyAccount()
    {
        HolderNames = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public MoneyAccountKind Kind { get; private set; }

    /// <summary>Null for the cash box, as is everything else about the bank.</summary>
    public long? BankId { get; private set; }

    public string? BranchName { get; private set; }

    public string? BranchCode { get; private set; }

    /// <summary>The names the account is in, one in a line; empty for the cash box. See <see cref="Holders"/>.</summary>
    public string HolderNames { get; private set; }

    public IReadOnlyList<string> Holders => HolderNames.Split(Separator, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What the bank keeps from the opening and does not pay out; it is the holder's (R-0029).</summary>
    public Money Reserve { get; private set; }

    /// <summary>The bank balance on <see cref="ActiveFrom"/>.</summary>
    public Money OpeningBankBalance { get; private set; }

    /// <summary>The holder's own withdrawable money on that day (R-0029 FR-6); below zero when building money was
    /// missing already.</summary>
    public Money OpeningPersonalBalance { get; private set; }

    /// <summary>The building's part of the bank balance on that day.</summary>
    public Money OpeningBuildingBalance => OpeningBankBalance - Reserve - OpeningPersonalBalance;

    public DateOnly ActiveFrom { get; private set; }

    /// <summary>The day another account replaced this one; null while it is open.</summary>
    public DateOnly? ActiveTo { get; private set; }

    public bool IsOpen => ActiveTo is null;

    /// <summary>The cash box every building starts with.</summary>
    public static MoneyAccount CashBox(DateOnly from) => new() { Kind = MoneyAccountKind.CashBox, ActiveFrom = from };

    /// <summary>Cleans and checks what the manager entered. Wrong check digits are refused, unlike in the payment details
    /// of others, because people pay into this account (R-0029 FR-3). <paramref name="maxReserve"/> is the bank's, or
    /// null when the bank is not known, which the caller reports.</summary>
    public static Result<CheckedBankAccount> Check(BankAccountInput input, Money? maxReserve)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var numbers = new Dictionary<BankNumberKind, string>();
        Number(BankNumberKind.Account, input.AccountNumber, "accountNumber", required: true, null);
        Number(BankNumberKind.Iban, input.Iban, "iban", required: false, TreasuryErrors.IbanInvalid);
        Number(BankNumberKind.Card, input.CardNumber, "cardNumber", required: false, TreasuryErrors.CardInvalid);
        var branch = TextRules.OptionalText(input.BranchName, BranchNameMaxLength, "branchName", errors);
        var code = TextRules.OptionalText(input.BranchCode, BranchCodeMaxLength, "branchCode", errors);
        if (code is not null && !code.All(char.IsAsciiDigit))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "branchCode"));
        }

        var holders = (input.HolderNames ?? []).Where(h => !string.IsNullOrWhiteSpace(h)).ToList();
        if (holders.Count == 0)
        {
            errors.Add(new DomainError(TextRules.Required, "holderNames"));
        }
        else if (holders.Count > MaxHolders)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "holderNames"));
        }

        var names = holders.Select((h, i) => TextRules.RequiredText(h, BuildingParty.LegalNameMaxLength, $"holderNames[{i}]", errors).ReplaceLineEndings(" ")).ToList();
        InRange(input.Reserve, "reserve");
        InRange(input.BankBalance, "bankBalance");
        InRange(input.BuildingBalance, "buildingBalance");
        if (maxReserve is { } max && input.Reserve > max.Rials)
        {
            errors.Add(new DomainError(TreasuryErrors.ReserveTooLarge, "reserve"));
        }

        return errors.Count > 0
            ? Result.Failure<CheckedBankAccount>(errors)
            : new CheckedBankAccount(
                input.BankId,
                branch,
                code,
                string.Join(Separator, names),
                numbers,
                Money.FromRials(input.Reserve),
                Money.FromRials(input.BankBalance),
                Money.FromRials(input.BuildingBalance));

        void Number(BankNumberKind kind, string? text, string field, bool required, string? wrongDigits)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                if (required)
                {
                    errors.Add(new DomainError(TextRules.Required, field));
                }
            }
            else if (BankNumbers.Normalize(kind, text) is not { } number)
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, field));
            }
            else if (wrongDigits is not null && !BankNumbers.HasValidCheckDigits(kind, number))
            {
                errors.Add(new DomainError(wrongDigits, field));
            }
            else
            {
                numbers.Add(kind, number);
            }
        }

        void InRange(long rials, string field)
        {
            if (rials < 0 || rials > Ledger.JournalLine.MaxAmount.Rials)
            {
                errors.Add(new DomainError(PeopleErrors.OutOfRange, field));
            }
        }
    }

    public static MoneyAccount OpenBank(CheckedBankAccount account, DateOnly from)
    {
        var created = new MoneyAccount { Kind = MoneyAccountKind.Bank, ActiveFrom = from };
        created.Change(account);
        return created;
    }

    /// <summary>Changes the details of the open bank account; its numbers are saved beside it.</summary>
    public void Change(CheckedBankAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (Kind != MoneyAccountKind.Bank || !IsOpen)
        {
            throw new InvalidOperationException("Only an open bank account has details to change.");
        }

        (BankId, BranchName, BranchCode, HolderNames) = (account.BankId, account.BranchName, account.BranchCode, account.HolderNames);
        (Reserve, OpeningBankBalance) = (account.Reserve, account.BankBalance);
        OpeningPersonalBalance = account.BankBalance - account.Reserve - account.BuildingBalance;
    }

    /// <summary>The opening balances are those of the start day of the books (R-0029 FR-6, R-0032 FR-4), whatever day the
    /// account was entered on.</summary>
    public void StartOn(DateOnly day) => ActiveFrom = day;

    /// <summary>Corrects the building's part of the opening balance with the opening balances of the books (R-0032 FR-9), also
    /// after another account replaced this one. The rest is the holder's.</summary>
    public void CorrectOpeningBuildingBalance(Money part) => OpeningPersonalBalance = OpeningBankBalance - Reserve - part;

    /// <summary>Another bank account takes over on <paramref name="day"/>.</summary>
    public void Close(DateOnly day) => ActiveTo = day;
}

/// <summary>An account number, IBAN or card number of the building's bank account, at most one of each kind.</summary>
public sealed class MoneyAccountNumber : TrackedEntity, ITenantOwned
{
    private MoneyAccountNumber()
    {
        Value = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long MoneyAccountId { get; private set; }

    public BankNumberKind Kind { get; private set; }

    /// <summary>The normalised number.</summary>
    public string Value { get; private set; }

    public string Last4 => BankNumbers.Last4(Value);

    public static MoneyAccountNumber Of(long moneyAccountId, BankNumberKind kind, string number) =>
        new() { MoneyAccountId = moneyAccountId, Kind = kind, Value = number };

    public void Change(string number) => Value = number;
}
