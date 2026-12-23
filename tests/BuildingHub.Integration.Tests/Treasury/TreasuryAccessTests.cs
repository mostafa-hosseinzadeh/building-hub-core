using System.Net;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.Treasury.TreasuryData;

namespace BuildingHub.Integration.Tests.Treasury;

/// <summary>Who reads and changes the building's money, per role (R-0004 FR-3).</summary>
public sealed class TreasuryAccessTests(DatabaseFixture database)
{
    private static readonly string[] Reads = [Accounts, TreasuryRoot + "/money", TreasuryRoot + "/bank-account-changes", Transfers, ExpensesPath, IncomePath, TreasuryRoot + "/manager-accounts", Categories];

    [Fact]
    public async Task The_manager_changes_the_auditor_and_the_administrator_read_and_others_see_nothing()
    {
        await using var host = await StartAsync(database);
        using var manager = await ManagerAsync(host);
        await OwnDetailsAsync(host, manager);
        await ReceiveAsync(manager, 5_000, MoneyAccountKind.CashBox);
        var expense = await RecordAsync(manager, await NewExpenseAsync(manager, 100, PaidFrom.Manager));
        await StaffAccounts.CreateAsync(host, "auditor", Role.Auditor);
        await StaffAccounts.CreateAsync(host, "plainuser", null);
        using var auditor = await StaffAccounts.SignInAsync(host, "auditor", StaffAccounts.Password);
        using var admin = await StaffAccounts.SignInAsync(host, "admin", SetupData.AdminPassword);
        using var plain = await StaffAccounts.SignInAsync(host, "plainuser", StaffAccounts.Password);
        using var anonymous = host.CreateClient();

        foreach (var path in Reads.Append($"{ExpensesPath}/{expense.Expense.Id}"))
        {
            foreach (var (client, status) in new[]
            {
                (manager, HttpStatusCode.OK), (auditor, HttpStatusCode.OK), (admin, HttpStatusCode.OK), (plain, HttpStatusCode.NotFound), (anonymous, HttpStatusCode.Unauthorized),
            })
            {
                using var response = await client.GetAsync(path);
                Assert.True(status == response.StatusCode, $"{path}: {(int)response.StatusCode}");
            }
        }

        var reverse = new ReverseRecordRequest(Today, "Wrong");
        var account = await AccountAsync(host, manager);
        foreach (var (path, body) in new (string, object)[]
        {
            (Accounts, account),
            (Accounts + "/1/update", account),
            (Accounts + "/1/replace", new ReplaceBankAccountRequest(Today, account)),
            (Transfers + "/cash-deposit", new DepositCashRequest(Today, [new(FundCode.ResidentOperating, 100)])),
            (Transfers + "/between-funds", new MoveBetweenFundsRequest(Today, 1, FundCode.Owner, FundCode.Reserve, 1, MoneyAccountKind.Bank)),
            (Transfers + "/1/reverse", reverse),
            (ExpensesPath, await NewExpenseAsync(manager, 100)),
            ($"{ExpensesPath}/{expense.Expense.Id}/reverse", reverse),
            ($"{ExpensesPath}/{expense.Expense.Id}/files", new AddRecordFilesRequest([])),
            (IncomePath + "/1/reverse", reverse),
            (Reimbursements, new ReimburseManagerRequest(Today, [new(FundCode.ResidentOperating, 100)], MoneyAccountKind.CashBox)),
            (Categories + "/1/deactivate", new { }),
        })
        {
            await AssertRefusedAsync(await auditor.PostAsync(path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Forbidden, "access.forbidden_role");
            await AssertRefusedAsync(await admin.PostAsync(path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.Forbidden, "tenancy.building_read_only");
            await AssertRefusedAsync(await plain.PostAsync(path, body, idempotencyKey: Guid.NewGuid()), HttpStatusCode.NotFound, "tenancy.building_not_found");
        }

        // The manager is paid back in cash, to no account, and only the manager and the auditor see full numbers.
        var paid = await manager.PostOkAsync<ReimbursementDetails>(
            Reimbursements, new ReimburseManagerRequest(Today, [new(FundCode.ResidentOperating, 100)], MoneyAccountKind.CashBox), Guid.NewGuid());
        Assert.Null(paid.PaidTo);
        Assert.Equal(paid.Id, (await auditor.GetOkAsync<ReimbursementDetails>($"{Reimbursements}/{paid.Id}")).Id);
    }
}
