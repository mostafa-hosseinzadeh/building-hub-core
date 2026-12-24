using BuildingHub.Api.Access;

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
        api.MapTenancyEndpoints();
        api.MapMessagingEndpoints();
        api.MapSupportEndpoints();
        api.MapBillingEndpoints();
        api.MapFileEndpoints();
        api.MapServiceCategoryEndpoints();
        api.MapBankEndpoints();

        // Everything of one building is reached under its route (ADR 0020, R-0023 FR-3).
        var building = api.MapGroup($"/buildings/{{{BuildingScopeMiddleware.RouteParameter}}}").WithMetadata(new BuildingScopeMetadata());
        building.MapBuildingEndpoints();
        building.MapPeopleEndpoints();
        building.MapProviderEndpoints();
        building.MapBuildingAccessEndpoints();
        building.MapBuildingSupportEndpoints();
        building.MapBuildingBillingEndpoints();
        building.MapLedgerEndpoints();
        building.MapRuleEndpoints();
        building.MapCostCategoryEndpoints();
        building.MapChargeEndpoints();
        building.MapTreasuryEndpoints();
        building.MapBuildingFileEndpoints();
        return app;
    }
}
