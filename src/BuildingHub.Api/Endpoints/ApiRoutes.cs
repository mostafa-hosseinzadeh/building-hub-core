namespace BuildingHub.Api.Endpoints;

/// <summary>Every API route starts with <see cref="Prefix"/> (API-03); only GET and POST are used (API-02).</summary>
internal static class ApiRoutes
{
    public const string Prefix = "/api/buildinghub/v1";

    public static IEndpointRouteBuilder MapBuildingHubApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup(Prefix);
        api.MapSystemEndpoints();
        api.MapAccessEndpoints();
        api.MapAccountEndpoints();
        api.MapBuildingEndpoints();
        api.MapPeopleEndpoints();
        return app;
    }
}
