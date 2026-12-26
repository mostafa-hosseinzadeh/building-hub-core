using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Web.Client.Features.Treasury;
using Bunit;
using static BuildingHub.Web.Client.Tests.TreasurySamples;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>Bank, cash and the manager's account in the client (R-0012 FR-2, FR-4; R-0029 FR-1, FR-4, FR-6; R-0027 FR-6;
/// prototypes/m3/money.html, manager-account.html). Synthetic data only.</summary>
public sealed class MoneyPagesTests : FormTestContext
{
    private const string Treasury = $"{InBuilding}treasury";
    private const string Approvals = $"{InBuilding}access/approvals";

    private IRenderedComponent<MoneyPage> Money()
    {
        var page = Render<MoneyPage>();
        page.WaitForAssertion(() => Assert.Contains("Share of each fund", page.Markup, StringComparison.Ordinal));
        return page;
    }

    [Fact]
    public async Task Cash_is_deposited_fund_by_fund_and_never_more_than_there_is()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {Treasury}/transfers/cash-deposit", Deposit);
        var page = Money();

        await ClickAsync(page, "Deposit cash");
        await AmountAsync(page, "Amount (rials)", "7000000");
        await ClickAsync(page, "Record");
        Assert.Contains("More than the 6,500,000 rials in the cash box.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts($"{Treasury}/transfers/cash-deposit"));
        await AmountAsync(page, "Amount (rials)", "6500000");
        await ClickAsync(page, "Record");

        var post = Assert.Single(Api.Posts($"{Treasury}/transfers/cash-deposit"));
        Assert.NotNull(post.IdempotencyKey);
        Assert.Contains("\"amounts\":[{\"fund\":\"ResidentOperating\",\"amount\":6500000}]", post.Body, StringComparison.Ordinal);
        Assert.Contains("8,200,000 rials were deposited.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0007.FR-8")]
    public async Task Money_moves_between_funds_only_with_a_decision()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {Treasury}/transfers/between-funds", Deposit with { Kind = TransferKind.BetweenFunds, DecisionId = 5 });
        var page = Money();

        await ClickAsync(page, "Move between funds");
        await AmountAsync(page, "Amount (rials)", "1000000");
        await ClickAsync(page, "Record");
        Assert.Contains("Money cannot move between funds without a decision.", page.Markup, StringComparison.Ordinal);
        Assert.Empty(Api.Posts($"{Treasury}/transfers/between-funds"));
        await ChooseAsync<long>(page, "Decision", id => id == 5);
        await ClickAsync(page, "Record");

        Assert.Contains("\"decisionId\":5,\"from\":\"Reserve\",\"to\":\"Owner\",\"amount\":1000000,\"heldIn\":\"Bank\"", Assert.Single(Api.Posts($"{Treasury}/transfers/between-funds")).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_deposit_is_reversed_but_the_move_to_a_new_account_is_not()
    {
        await SignInAsync(1, Role.Manager);
        var replacement = Deposit with { Id = 73, Kind = TransferKind.AccountReplacement };
        Api.WithTreasury().Json($"GET {Treasury}/transfers", new PagedList<TransferItem>([Deposit, replacement], 1, 20, 2))
           .Json($"POST {Treasury}/transfers/71/reverse", Deposit with { Reversal = new(74, Day, "Never happened.") });
        var page = Money();
        Assert.Single(page.FindAll("td.row-actions button"));

        await page.Find("td.row-actions button").ClickAsync(new());
        await TypeAreaAsync(page, "Reason", "Never happened.");
        await ClickAsync(page, "Reverse");

        Assert.Single(Api.Posts($"{Treasury}/transfers/71/reverse"));
        Assert.Contains("The record was reversed.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("sample-tower/journal/74", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_first_bank_account_asks_whose_money_is_in_it_r0029_fr6()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"GET {Treasury}/money", TreasurySamples.Money with { BankAccount = null })
           .Json($"POST {Treasury}/bank-accounts", new[] { BankAccount });
        var page = Money();
        Assert.False(HasButton(page, "Deposit cash"));

        await ClickAsync(page, "Add bank account");
        await ChooseAsync<long>(page, "Bank", id => id == 1);
        await TypeAsync(page, "Account number", "0100200301");
        await TypeAsync(page, "Name", "Sample User");
        await AmountAsync(page, "Balance shown by the bank (rials)", "111000000");
        await AmountAsync(page, "The building's part (rials)", "100000000");
        await AmountAsync(page, "Kept by the bank (rials)", "1000000");
        Assert.Contains("The rest, 10,000,000 rials, is the holder's own money", page.Markup, StringComparison.Ordinal);
        await ClickAsync(page, "Save");
        Assert.Empty(Api.Posts($"{Treasury}/bank-accounts"));
        await TypeAsync(page, "The app's six-digit code", "123456");
        await ClickAsync(page, "Save");

        Assert.Contains("\"holderNames\":[\"Sample User\"],\"iban\":null,\"cardNumber\":null,\"reserve\":1000000,\"bankBalance\":111000000,\"buildingBalance\":100000000,\"totpCode\":\"123456\"",
            Assert.Single(Api.Posts($"{Treasury}/bank-accounts")).Body, StringComparison.Ordinal);
        Assert.Contains("The bank account was added.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0021.AC-12")]
    public async Task Replacing_the_bank_account_is_approved_in_the_bot_and_its_errors_reach_their_fields()
    {
        ApprovalInBot = true;
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury()
           .Json($"POST {Approvals}", new ApprovalResponse(9, ApprovalState.Waiting, DateTimeOffset.UtcNow.AddMinutes(5)))
           .Json($"GET {Approvals}/9", new ApprovalResponse(9, ApprovalState.Approved, DateTimeOffset.UtcNow.AddMinutes(5)))
           .Problem($"POST {Treasury}/bank-accounts/21/replace", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("account.iban", "treasury.iban_invalid"));
        var page = Money();

        await ClickAsync(page, "Replace bank account");
        await ClickAsync(page, "Approve in the bot");
        Assert.Empty(Api.Posts(Approvals));
        Assert.Contains("Required.", page.Markup, StringComparison.Ordinal);
        await ChooseAsync<long>(page, "Bank", id => id == 1);
        await TypeAsync(page, "Account number", "0100200402");
        await TypeAsync(page, "IBAN (optional)", "IR00");
        await TypeAsync(page, "Name", "Sample User");
        await AmountAsync(page, "Balance shown by the bank (rials)", "100000000");
        await ClickAsync(page, "Approve in the bot");

        Assert.Equal("{\"action\":\"ReplaceBankAccount\",\"targetId\":21}", Assert.Single(Api.Posts(Approvals)).Body);
        var post = Assert.Single(Api.Posts($"{Treasury}/bank-accounts/21/replace"));
        Assert.NotNull(post.IdempotencyKey);
        Assert.Contains("\"buildingBalance\":100000000,\"totpCode\":null,\"approvalId\":9", post.Body, StringComparison.Ordinal);
        Assert.Contains("The IBAN is not correct.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_auditor_sees_blocks_and_changes_of_the_bank_account_without_actions()
    {
        await SignInWithBlocksAsync(Role.Auditor);
        Api.WithTreasury(BlockA).Json($"GET {Treasury}/bank-account-changes", new BankAccountChange[] { new(Moment, Moment.AddDays(30), "Sample User", BankAccountAction.Changed, 21, [], [], ["branchName", "reserve"]) });

        var page = Money();

        Assert.Contains("Changed: branch name, amount kept by the bank.", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Block A", page.Find("tr.group").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("main fluent-button, td.row-actions button"));
        Assert.False(HasButton(page, "Deposit cash"));
        Assert.False(HasButton(page, "Edit bank account"));
    }

    private IRenderedComponent<ManagerAccountPage> Account()
    {
        var page = Render<ManagerAccountPage>();
        page.WaitForAssertion(() => Assert.Contains("Sample User", page.Markup, StringComparison.Ordinal));
        return page;
    }

    [Fact]
    [Trait("AC", "R-0012.AC-1")]
    public async Task The_manager_is_reimbursed_from_the_fund_that_owes_them()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {Treasury}/reimbursements", new ReimbursementDetails(92, 81, "Sample User", Day, 2_000_000, [new(FundCode.ResidentOperating, 2_000_000)], MoneyAccountKind.Bank, null, string.Empty, 93, null));
        var page = Account();
        Assert.Contains("Garage pipe", page.FindAll("tbody tr")[1].TextContent, StringComparison.Ordinal);

        await ClickAsync(page, "Record reimbursement");
        await AmountAsync(page, "Amount (rials)", "3000000");
        await ClickAsync(page, "Record");
        Assert.Contains("More than the 2,000,000 rials owed.", page.Markup, StringComparison.Ordinal);
        await AmountAsync(page, "Amount (rials)", "2000000");
        await ClickAsync(page, "Record");

        Assert.Contains("\"amounts\":[{\"fund\":\"ResidentOperating\",\"amount\":2000000}],\"paidFrom\":\"Bank\",\"managementTermId\":81,\"paymentDetailId\":11", Assert.Single(Api.Posts($"{Treasury}/reimbursements")).Body, StringComparison.Ordinal);
        Assert.Contains("The reimbursement of 2,000,000 rials was recorded.", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reimbursement_is_reversed_from_its_line()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"POST {Treasury}/reimbursements/91/reverse", new ReimbursementDetails(91, 81, "Sample User", Day, 1_000_000, [], MoneyAccountKind.Bank, null, string.Empty, 83, new(94, Day, "Wrong.")));
        var page = Account();

        await page.FindAll("td.row-actions button").First(b => b.TextContent.Trim() == "Reverse").ClickAsync(new());
        Assert.Contains("1,000,000 rials are owed to the manager again.", page.Markup, StringComparison.Ordinal);
        await TypeAreaAsync(page, "Reason", "Wrong.");
        await ClickAsync(page, "Reverse");

        Assert.Single(Api.Posts($"{Treasury}/reimbursements/91/reverse"));
        Assert.Contains("sample-tower/journal/94", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_manager_records_their_own_details_first_r0027_fr6()
    {
        await SignInAsync(1, Role.Manager);
        Api.WithTreasury().Json($"GET {Treasury}/manager-accounts", new[] { Own with { HasPaymentDetails = false, Lines = [], Owed = 0, OwedByFund = [] } })
           .Json($"GET {InBuilding}people/manager-payment-details", new[] { OwnDetails with { PaymentDetails = [] } })
           .Json($"POST {InBuilding}people/manager-payment-details", new[] { Default });
        var page = Account();
        Assert.Contains("Record your own payment details first.", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Record reimbursement"));

        await ClickAsync(page, "Add payment details");
        await TypeAsync(page, "IBAN", Iban);
        await TypeAsync(page, "The app's six-digit code", "123456");
        await ClickAsync(page, "Save");

        Assert.Contains($"\"number\":\"{Iban}\"", Assert.Single(Api.Posts($"{InBuilding}people/manager-payment-details")).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_past_manager_reads_only_their_own_account_without_actions()
    {
        await SignInAsync(1, Role.PastManager);
        Api.WithTreasury().Json($"GET {Treasury}/manager-accounts", new[] { Own with { EndedAt = Moment } })
           .Json($"GET {InBuilding}people/manager-payment-details", new[] { OwnDetails with { EndedAt = Moment, PaymentDetails = [Default with { Number = null }] } });

        var page = Account();

        Assert.Contains("•••• 0301", page.Markup, StringComparison.Ordinal);
        Assert.False(HasButton(page, "Record reimbursement"));
        Assert.False(HasButton(page, "Add payment details"));
        Assert.Empty(page.FindAll("td.row-actions"));
        Assert.DoesNotContain(Api.Requests, r => r.Path.EndsWith("payment-detail-changes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_past_manager_with_several_terms_sees_an_account_for_each()
    {
        await SignInAsync(1, Role.PastManager);
        Api.WithTreasury().Json($"GET {Treasury}/manager-accounts", new[] { Own with { EndedAt = Moment }, Own with { ManagementTermId = 70, EndedAt = Moment, Owed = 700_000 } })
           .Json($"GET {InBuilding}people/manager-payment-details", new[] { OwnDetails with { EndedAt = Moment } });

        var page = Account();

        Assert.Equal(["term-81", "term-70"], page.FindAll("section h2").Select(h => h.Id));
        Assert.Contains("700,000", page.FindAll("section")[1].TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("td.row-actions"));
    }
}
