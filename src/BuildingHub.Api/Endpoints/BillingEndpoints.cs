using System.Globalization;
using BuildingHub.Api.Access;
using BuildingHub.Application.Billing;
using BuildingHub.Contracts.Billing;
using BuildingHub.Contracts.Common;

namespace BuildingHub.Api.Endpoints;

/// <summary>Building subscriptions (R-0026): the manager's subscription page, claims and receipts in their building,
/// and the administrator's settings, prices, buildings and claims outside any building.</summary>
internal static class BillingEndpoints
{
    /// <summary>The administrator's billing desk (R-0026 FR-1 to FR-3, FR-5).</summary>
    public static RouteGroupBuilder MapBillingEndpoints(this RouteGroupBuilder api)
    {
        var billing = api.MapGroup("/platform/billing").WithTags("Platform");

        billing.MapGet("/settings", async (Subscriptions service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.GetSettingsAsync(cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("GetBillingSettings")
            .Produces<BillingSettingsResponse>();

        billing.MapPost("/settings", async (UpdateBillingSettingsRequest request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateSettingsAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("UpdateBillingSettings")
            .Produces<BillingSettingsResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        billing.MapPost("/prices", async (SetSubscriptionPriceRequest request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetPriceAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("SetSubscriptionPrice")
            .Produces<BillingSettingsResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        billing.MapGet("/buildings/{id:long}", async (long id, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetBuildingAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("GetBuildingSubscription")
            .Produces<BuildingSubscriptionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        billing.MapPost("/buildings/{id:long}/requirement", async (long id, SetSubscriptionRequirementRequest request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetRequirementAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("SetSubscriptionRequirement")
            .Produces<BuildingSubscriptionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        billing.MapPost("/buildings/{id:long}/trial", async (long id, SetTrialEndRequest request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.SetTrialEndAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("SetTrialEnd")
            .Produces<BuildingSubscriptionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        billing.MapGet("/claims", async (string? state, long? buildingId, int? page, int? pageSize, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.ListClaimsAsync(state, buildingId, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("ListSubscriptionClaims")
            .Produces<PagedList<SubscriptionClaimItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        billing.MapPost("/claims/{id:long}/accept", async (long id, SubscriptionClaimDecisionRequest? request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.AcceptAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("AcceptSubscriptionClaim")
            .Produces<SubscriptionClaimItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        billing.MapPost("/claims/{id:long}/reject", async (long id, SubscriptionClaimDecisionRequest request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.RejectAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("RejectSubscriptionClaim")
            .Produces<SubscriptionClaimItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        billing.MapPost("/claims/{id:long}/request-information", async (long id, SubscriptionClaimDecisionRequest request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.RequestInformationAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithName("RequestSubscriptionClaimInformation")
            .Produces<SubscriptionClaimItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return billing;
    }

    /// <summary>The active manager's subscription (R-0026 FR-4, FR-6, FR-9). Open while the subscription is unpaid.</summary>
    public static RouteGroupBuilder MapBuildingBillingEndpoints(this RouteGroupBuilder building)
    {
        var billing = building.MapGroup("/billing").WithTags("Billing").WithMetadata(new AllowedWhenUnpaidMetadata());

        billing.MapGet("/subscription", async (Subscriptions service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.GetAsync(cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("GetSubscription")
            .Produces<SubscriptionResponse>();

        billing.MapPost("/claims", async (RegisterSubscriptionClaimRequest request, Subscriptions service, CancellationToken cancellationToken) =>
                Problems.From(await service.RegisterClaimAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("RegisterSubscriptionClaim")
            .Produces<SubscriptionClaimItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        billing.MapGet("/periods/{id:long}/receipt", async (long id, string? language, SubscriptionReceipts receipts, CancellationToken cancellationToken) =>
            {
                var rendered = await receipts.RenderAsync(id, language, cancellationToken);
                return rendered.IsSuccess
                    ? (IResult)TypedResults.File(rendered.Value, "application/pdf", string.Create(CultureInfo.InvariantCulture, $"subscription-receipt-{id}.pdf"))
                    : Problems.From(rendered.Errors);
            })
            .RequirePolicy(Policies.Management)
            .WithName("GetSubscriptionReceipt")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return billing;
    }
}
