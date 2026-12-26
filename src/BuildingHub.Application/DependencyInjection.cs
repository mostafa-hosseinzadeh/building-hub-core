using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using BuildingHub.Application.People;
using BuildingHub.Application.Support;
using BuildingHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddBuildingHubApplication(this IServiceCollection services)
    {
        services.AddScoped<TenantScope>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantScope>());
        services.AddScoped<AuditLog>();
        services.AddScoped<UserRoles>();
        services.AddScoped<DataScopes>();
        services.AddScoped<Accounts>();
        services.AddScoped<RoleAssignments>();
        services.AddScoped<ManualVerification>();
        services.AddScoped<OneTimeLinks>();
        services.AddScoped<BotActor>();
        services.AddScoped<MessengerChannels>();
        services.AddScoped<PlatformBot>();
        services.AddScoped<Outbox>();
        services.AddScoped<BotSettings>();
        services.AddScoped<MobileVerification>();
        services.AddScoped<PersonMerges>();
        services.AddScoped<NewBuildings>();
        services.AddScoped<Memberships>();
        services.AddScoped<Invitations>();
        services.AddScoped<PartyInvitations>();
        services.AddScoped<Installation>();
        services.AddScoped<CreateBuilding>();
        services.AddScoped<BuildingRoutes>();
        services.AddScoped<PlatformBuildings>();
        services.AddScoped<PlatformSettingsService>();
        services.AddScoped<BuildingSettings>();
        services.AddScoped<Blocks>();
        services.AddScoped<Apartments>();
        services.AddScoped<Parties>();
        services.AddScoped<ServiceCategories>();
        services.AddScoped<ServiceProviders>();
        services.AddScoped<PaymentDetails>();
        services.AddScoped<Tenures>();
        services.AddScoped<Occupancy>();
        services.AddScoped<SupportNotices>();
        services.AddScoped<Files.StoredFiles>();
        services.AddScoped<Tickets>();
        services.AddScoped<Feedbacks>();
        services.AddScoped<Billing.BillingStatus>();
        services.AddScoped<Billing.Subscriptions>();
        services.AddScoped<Billing.SubscriptionReceipts>();
        services.AddScoped<Billing.SubscriptionReminders>();
        services.AddScoped<Ledger.FiscalYears>();
        services.AddScoped<Ledger.LedgerPostingService>();
        services.AddScoped<Ledger.TrialBalances>();
        services.AddScoped<Ledger.LedgerAccounts>();
        services.AddScoped<Ledger.FiscalYearOperations>();
        services.AddScoped<Ledger.StartOfBooks>();
        services.AddScoped<Ledger.OwnOpenings>();
        services.AddScoped<Ledger.Journal>();
        services.AddScoped<Ledger.LedgerConsistency>();
        services.AddScoped<Rules.Decisions>();
        services.AddScoped<Charges.CostCategories>();
        services.AddScoped<Charges.ChargeCalculator>();
        services.AddScoped<Charges.ChargeLines>();
        services.AddScoped<Charges.ChargeBatches>();
        services.AddScoped<Charges.RecurringCharges>();
        services.AddScoped<Treasury.TreasuryPosting>();
        services.AddScoped<Treasury.BankAccounts>();
        services.AddScoped<Treasury.MoneyOverviews>();
        services.AddScoped<Treasury.Transfers>();
        services.AddScoped<Treasury.Expenses>();
        services.AddScoped<Treasury.OtherIncomes>();
        services.AddScoped<Treasury.ManagerAccounts>();
        services.AddScoped<Rules.BuildingRules>();
        services.AddScoped<Idempotency>();
        services.AddScoped<TotpStepUp>();
        services.AddScoped<Approvals>();
        return services;
    }
}
