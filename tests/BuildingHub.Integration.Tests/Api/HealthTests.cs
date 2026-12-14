using System.Net;
using BuildingHub.Api.Hosting;
using BuildingHub.Integration.Tests.Infrastructure;

namespace BuildingHub.Integration.Tests.Api;

public sealed class HealthTests(DatabaseFixture database)
{
    [Fact]
    public async Task Ready_is_503_when_the_database_is_down_and_live_stays_200()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableDatabase);
        using var client = factory.CreateClient();
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync(new Uri("/health/ready", UriKind.Relative), token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/health/live", UriKind.Relative), token)).StatusCode);
    }

    [Fact]
    public async Task Ready_is_200_with_a_migrated_database()
    {
        await using var factory = new ApiFactory(await database.CreateDatabaseAsync(), database.Settings());
        await DatabaseMigrator.MigrateAsync(factory.Services, TestContext.Current.CancellationToken);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
