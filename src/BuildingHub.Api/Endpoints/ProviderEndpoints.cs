using BuildingHub.Api.Access;
using BuildingHub.Application.People;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;

namespace BuildingHub.Api.Endpoints;

/// <summary>Service providers and payment details (R-0027). The active manager changes them; payment details need a TOTP
/// code each time (FR-7) and show whole numbers to the active manager and the auditor only (FR-9).</summary>
internal static class ProviderEndpoints
{
    /// <summary>The service categories, which all buildings share: everyone signed in reads them and the administrator
    /// adds to them (FR-1).</summary>
    public static RouteGroupBuilder MapServiceCategoryEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/service-categories", async (ServiceCategories service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithTags("Providers")
            .WithName("ListServiceCategories");

        api.MapPost("/platform/service-categories", async (AddServiceCategoryRequest request, ServiceCategories service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Administration)
            .WithTags("Platform")
            .WithName("AddServiceCategory")
            .Produces<IReadOnlyList<ServiceCategoryItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        return api;
    }

    public static RouteGroupBuilder MapProviderEndpoints(this RouteGroupBuilder building)
    {
        var people = building.MapGroup("/people").WithTags("Providers");
        var providers = people.MapGroup("/providers");
        providers.MapGet("/", async (
                string? search,
                long? categoryId,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                ServiceProviders service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(search, categoryId, sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListProviders")
            .Produces<PagedList<ProviderSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        providers.MapGet("/{id:long}", async (long id, ServiceProviders service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("GetProvider")
            .Produces<ProviderDetails>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        providers.MapPost("/", async (SaveProviderRequest request, ServiceProviders service, CancellationToken cancellationToken) =>
                Problems.From(await service.SaveAsync(null, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("CreateProvider")
            .Produces<SaveProviderResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        providers.MapPost("/{id:long}/update", async (long id, SaveProviderRequest request, ServiceProviders service, CancellationToken cancellationToken) =>
                Problems.From(await service.SaveAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("UpdateProvider")
            .Produces<SaveProviderResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        MapProviderPaymentDetails(providers.MapGroup("/{providerId:long}/payment-details"));

        people.MapGet("/manager-payment-details", async (PaymentDetails service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListManagersAsync(cancellationToken)))
            .RequirePolicy(Policies.LedgerRead)
            .WithName("ListManagerPaymentDetails")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        MapOwnPaymentDetails(people.MapGroup("/manager-payment-details"));

        people.MapGet("/payment-detail-changes", async (PaymentDetails service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListChangesAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListPaymentDetailChanges")
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return building;
    }

    private static void MapProviderPaymentDetails(RouteGroupBuilder details)
    {
        details.MapPost("/", async (long providerId, SavePaymentDetailRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(providerId, request, cancellationToken)))
            .Changes("AddProviderPaymentDetail");
        details.MapPost("/{id:long}/update", async (long providerId, long id, SavePaymentDetailRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(providerId, id, request, cancellationToken)))
            .Changes("UpdateProviderPaymentDetail");
        details.MapPost("/{id:long}/default", async (long providerId, long id, PaymentDetailCodeRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.MakeDefaultAsync(providerId, id, request, cancellationToken)))
            .Changes("MakeProviderPaymentDetailDefault");
        details.MapPost("/{id:long}/delete", async (long providerId, long id, PaymentDetailCodeRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.DeleteAsync(providerId, id, request, cancellationToken)))
            .Changes("DeleteProviderPaymentDetail");
    }

    /// <summary>The signed-in manager's own, of their running term (FR-6).</summary>
    private static void MapOwnPaymentDetails(RouteGroupBuilder details)
    {
        details.MapPost("/", async (SavePaymentDetailRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(null, request, cancellationToken)))
            .Changes("AddManagerPaymentDetail");
        details.MapPost("/{id:long}/update", async (long id, SavePaymentDetailRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(null, id, request, cancellationToken)))
            .Changes("UpdateManagerPaymentDetail");
        details.MapPost("/{id:long}/default", async (long id, PaymentDetailCodeRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.MakeDefaultAsync(null, id, request, cancellationToken)))
            .Changes("MakeManagerPaymentDetailDefault");
        details.MapPost("/{id:long}/delete", async (long id, PaymentDetailCodeRequest request, PaymentDetails service, CancellationToken cancellationToken) =>
                Problems.From(await service.DeleteAsync(null, id, request, cancellationToken)))
            .Changes("DeleteManagerPaymentDetail");
    }

    /// <summary>What every change of payment details has in common; it answers the owner's details.</summary>
    private static void Changes(this RouteHandlerBuilder endpoint, string name) => endpoint
        .RequirePolicy(Policies.Management)
        .WithName(name)
        .Produces<IReadOnlyList<PaymentDetailItem>>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status423Locked);
}
