using System.Net;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Errors;
using BuildingHub.Web.Client.Api;

namespace BuildingHub.Web.Client.Tests.Api;

/// <summary>Retries, problems and the antiforgery header of the typed API client (FE-13; docs/api/README.md).</summary>
public sealed class ApiClientTests : IDisposable
{
    private readonly FakeApi _api = new();
    private readonly HttpClient _http;
    private readonly ApiClient _client;

    public ApiClientTests()
    {
        _http = new HttpClient(_api) { BaseAddress = new Uri("https://building.test/") };
        _client = new ApiClient(_http) { BuildingRoute = "sample-tower" };
    }

    [Fact]
    public async Task A_read_is_tried_again_after_a_temporary_failure()
    {
        var calls = 0;
        _api.On("GET buildings/sample-tower", _ => ++calls < 2
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : FakeApi.Respond(ClientTestContext.SampleBuilding));

        var result = await _client.GetBuildingAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task A_write_is_never_repeated()
    {
        _api.On("POST buildings/sample-tower/settings", _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var result = await _client.SaveBuildingSettingsAsync(new UpdateBuildingSettingsRequest(
            "Sample Tower", null, null, new DateOnly(2026, 3, 21), CurrencyUnit.Irt, DigitStyle.Western));

        Assert.False(result.IsSuccess);
        Assert.Single(_api.Posts("buildings/sample-tower/settings"));
    }

    [Fact]
    public async Task A_post_carries_the_antiforgery_token_of_the_session()
    {
        _api.Json("GET access/session", new SessionResponse(false, null, null, [], [], false, false, "token-1", null, false))
            .Json("POST access/session/login", new LoginResponse(LoginOutcome.SignedIn));

        await _client.GetSessionAsync(TestContext.Current.CancellationToken);
        await _client.LoginAsync(new LoginRequest("09120000001", "a long password"));

        Assert.Equal("token-1", Assert.Single(_api.Posts("access/session/login")).Csrf);
    }

    [Fact]
    public async Task A_problem_keeps_its_code_field_errors_and_correlation_id()
    {
        _api.Problem("POST buildings/sample-tower/apartments", HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest, ("area", ErrorCodes.MustBePositive));

        var result = await _client.CreateApartmentAsync(new CreateApartmentRequest("5", null, null, 0, 0, 0, 1m, new DateOnly(2026, 3, 21)));

        var problem = Assert.IsType<ApiProblem>(result.Problem);
        Assert.Equal(400, problem.Status);
        Assert.Equal(ErrorCodes.InvalidRequest, problem.Code);
        Assert.Equal(ErrorCodes.MustBePositive, problem.FieldCode("area"));
        Assert.Equal("c0ffee", problem.CorrelationId);
    }

    [Fact]
    public async Task A_response_that_is_not_a_problem_becomes_a_client_problem()
    {
        _api.On("GET buildings/sample-tower", _ => new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("<html>") });

        var result = await _client.GetBuildingAsync(TestContext.Current.CancellationToken);

        Assert.Equal(500, result.Problem!.Status);
        Assert.False(string.IsNullOrEmpty(result.Problem.Code));
    }

    public void Dispose()
    {
        _http.Dispose();
        _api.Dispose();
    }
}
