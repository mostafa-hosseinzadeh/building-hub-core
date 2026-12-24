using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using BuildingHub.Infrastructure.Access;
using BuildingHub.Infrastructure.Email;
using BuildingHub.Infrastructure.Messaging;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBuildingHubInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<BuildingHubDbContext>((provider, options) =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            options.UseBuildingHubDatabase(GetConnectionString(configuration), DatabaseOptions.GetProvider(configuration));
        });
        services.AddScoped<IAppDb>(provider => provider.GetRequiredService<BuildingHubDbContext>());
        services.AddScoped<Application.Ledger.ILedgerLocks, Persistence.LedgerLocks>();
        services.AddScoped<IUserAccounts, UserAccountService>();
        services.AddScoped<PasswordResetEmails>();
        services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.Section);
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<EmailOutbox>();
        services.AddScoped<IEmailNotices, EmailNotices>();
        services.AddHostedService<EmailOutboxWorker>();
        services.AddSingleton<IBotSecrets, DataProtectionBotSecrets>();
        services.AddSingleton<Application.People.IBankNumberProtector, Security.BankNumberProtector>();
        services.AddSingleton<Application.Ledger.ILedgerSealKeys, Security.LedgerSealKeys>();
        services.AddSingleton<Application.Ledger.ILedgerSealHeads, Logs.LedgerSealHeadsFile>();
        services.AddSingleton<ISiteLinks, SiteLinks>();
        services.AddSingleton<BotHttpClients>();
        services.AddScoped<IMessengerChannel, BaleChannel>();
        services.AddHostedService<OutboxWorker>();
        services.AddHostedService<PollingWorker>();
        services.AddSingleton<Jobs.JobsOptions>();
        services.AddSingleton<Jobs.StartupState>();
        services.AddSingleton<Jobs.JobRunner>();
        services.AddSingleton<Jobs.JobCatchUp>();
        services.AddScoped<Jobs.JobsQueries>();
        services.AddHostedService<Jobs.InProcessJobTimer>();
        services.AddHostedService<Jobs.JobCatchUpAtStart>();
        services.AddScoped<Application.Jobs.IJob, Application.Jobs.SubscriptionCheckJob>();
        services.AddScoped<Application.Jobs.IJob, Application.Jobs.ReceivedUpdatesCleanupJob>();
        services.AddScoped<Application.Jobs.IJob, Application.Jobs.LedgerConsistencyJob>();
        services.AddScoped<Application.Jobs.IJob, Application.Ledger.LedgerSealJob>();
        services.AddScoped<Application.Jobs.IJob, Application.Jobs.IdempotencyCleanupJob>();
        services.AddScoped<Application.Jobs.IJob, Application.Files.UnusedFilesCleanupJob>();
        services.AddScoped<Application.Jobs.IJob, Application.People.BankIdentifierEncryptionJob>();
        services.AddScoped<Application.Jobs.IJob, Jobs.JobRunsCleanupJob>();
        services.AddSingleton<Files.FileStorageOptions>();
        services.AddSingleton<Application.Files.IFileStore>(provider => provider.GetRequiredService<Files.FileStorageOptions>() is { S3: { } s3 }
            ? new Files.S3FileStore(s3)
            : new Files.LocalFileStore(provider.GetRequiredService<Files.FileStorageOptions>().LocalPath));
        services.AddSingleton<Application.Files.IImageCleaner, Files.SkiaImageCleaner>();
        services.AddSingleton<Application.Statements.IStatementRenderer, Statements.SkiaStatementRenderer>();
        services.AddSingleton(TimeProvider.System);
        services.AddDataProtection().SetApplicationName("BuildingHub");
        services.AddSingleton<DataProtectionKeyStore>();
        services.AddOptions<KeyManagementOptions>().Configure<DataProtectionKeyStore>((options, store) => options.XmlRepository = store);
        return services;
    }

    /// <summary>The database connection string; missing configuration stops the app at start-up (CONF rules).</summary>
    public static string GetConnectionString(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName);
        return string.IsNullOrWhiteSpace(connectionString)
            ? throw new InvalidOperationException(
                $"ConnectionStrings:{DatabaseOptions.ConnectionStringName} is required (environment variable ConnectionStrings__{DatabaseOptions.ConnectionStringName}).")
            : connectionString;
    }
}
