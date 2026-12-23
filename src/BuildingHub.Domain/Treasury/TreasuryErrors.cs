namespace BuildingHub.Domain.Treasury;

public static class TreasuryErrors
{
    /// <summary>The building has an active bank account already; replace it instead (R-0012 FR-4, AC-2).</summary>
    public const string OneActiveBankAccount = "treasury.one_active_bank_account";

    /// <summary>The building has no bank account yet, so nothing is paid from or into the bank (R-0029 FR-5).</summary>
    public const string BankAccountRequired = "treasury.bank_account_required";

    /// <summary>The bank account was replaced, so it no longer changes.</summary>
    public const string BankAccountClosed = "treasury.bank_account_closed";

    /// <summary>The IBAN's check digits are wrong (R-0029 FR-3, AC-3).</summary>
    public const string IbanInvalid = "treasury.iban_invalid";

    /// <summary>The card number's check digit is wrong (R-0029 FR-3).</summary>
    public const string CardInvalid = "treasury.card_invalid";

    /// <summary>The reserve is above the bank's largest one (R-0029 FR-2, AC-4).</summary>
    public const string ReserveTooLarge = "treasury.reserve_too_large";

    /// <summary>The manager has no payment details of their own for their term (R-0027 FR-6, AC-4).</summary>
    public const string ManagerPaymentDetailsRequired = "treasury.manager_payment_details_required";

    /// <summary>More than the building owes the manager from the fund (R-0012 FR-2).</summary>
    public const string MoreThanOwed = "treasury.more_than_owed";

    /// <summary>The manager was paid back for the expense already: reverse the reimbursement first.</summary>
    public const string ExpenseReimbursed = "treasury.expense_reimbursed";

    /// <summary>The fund has less than that in the account the money leaves.</summary>
    public const string BalanceTooLow = "treasury.balance_too_low";

    /// <summary>The move of money to a new bank account is not reversed: replace the account again.</summary>
    public const string TransferNotReversible = "treasury.transfer_not_reversible";
}
