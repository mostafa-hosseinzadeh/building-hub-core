using BuildingHub.Api.Access;
using BuildingHub.Application.People;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Tenancy;

namespace BuildingHub.Api.Endpoints;

/// <summary>People, tenures, headcounts and vacancy (R-0002). The active manager writes; reads follow the user's data
/// scope (R-0004 FR-4 to FR-6).</summary>
internal static class PeopleEndpoints
{
    public static RouteGroupBuilder MapPeopleEndpoints(this RouteGroupBuilder api)
    {
        var people = api.MapGroup("/people").WithTags("People");
        MapParties(people.MapGroup("/parties"));
        MapTenures(people.MapGroup("/tenures"));
        MapHeadcounts(people.MapGroup("/headcounts"));
        MapVacancies(people.MapGroup("/vacancies"));

        people.MapGet("/occupancy", async (long apartmentId, DateOnly from, DateOnly to, Occupancy service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(apartmentId, from, to, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("GetOccupancy")
            .Produces<OccupancyResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return people;
    }

    private static void MapParties(RouteGroupBuilder parties)
    {
        parties.MapGet("/", async (
                string? search,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                Parties service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(search, sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("ListParties")
            .Produces<PagedList<PartySummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        parties.MapGet("/{id:long}", async (long id, Parties service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("GetParty")
            .Produces<PartySummary>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        parties.MapPost("/", async (SavePartyRequest request, Parties service, CancellationToken cancellationToken) =>
                Problems.From(await service.CreateAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("CreateParty")
            .Produces<SavePartyResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        parties.MapPost("/{id:long}/update", async (long id, SavePartyRequest request, Parties service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("UpdateParty")
            .Produces<SavePartyResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        parties.MapPost("/{id:long}/merge", async (long id, MergePartiesRequest request, Parties service, CancellationToken cancellationToken) =>
                Problems.From(await service.MergeAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("MergeParties")
            .Produces<PartySummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        // A record as an invitation (ADR 0021 points 4 and 6; R-0023 FR-7).
        parties.MapGet("/{id:long}/invitation", async (long id, PartyInvitations service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("GetPartyInvitation")
            .Produces<PartyInvitationResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        parties.MapPost("/{id:long}/invite-again", async (long id, PartyInvitations service, CancellationToken cancellationToken) =>
                Problems.From(await service.InviteAgainAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("InviteAgain")
            .Produces<PartyInvitationResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        parties.MapPost("/{id:long}/confirm-link", async (long id, PartyInvitations service, CancellationToken cancellationToken) =>
                Problems.From(await service.ConfirmAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("ConfirmLink")
            .Produces<PartyInvitationResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        parties.MapPost("/{id:long}/release-number", async (long id, ReleaseNumberRequest request, PartyInvitations service, CancellationToken cancellationToken) =>
                Problems.From(await service.ReleaseNumberAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("ReleaseNumber")
            .Produces<PartyInvitationResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        parties.MapPost("/lookup", async (MobileLookupRequest request, Parties service, CancellationToken cancellationToken) =>
                Problems.From(await service.LookUpAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("LookUpMobile")
            .Produces<MobileLookupResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static void MapTenures(RouteGroupBuilder tenures)
    {
        tenures.MapGet("/", async (
                long? apartmentId,
                long? partyId,
                TenureKind? kind,
                DateOnly? activeOn,
                string? sort,
                string? dir,
                int? page,
                int? pageSize,
                Tenures service,
                CancellationToken cancellationToken) =>
                Problems.From(await service.ListAsync(apartmentId, partyId, kind, activeOn, sort, dir, page, pageSize, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("ListTenures")
            .Produces<PagedList<TenureSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        tenures.MapGet("/{id:long}", async (long id, Tenures service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("GetTenure")
            .Produces<TenureSummary>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        tenures.MapPost("/", async (CreateTenureRequest request, Tenures service, CancellationToken cancellationToken) =>
                Problems.From(await service.CreateAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("CreateTenure")
            .Produces<CreateTenureResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tenures.MapPost("/{id:long}/update", async (long id, UpdateTenureRequest request, Tenures service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("UpdateTenure")
            .Produces<TenureSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tenures.MapPost("/{id:long}/end", async (long id, EndTenureRequest request, Tenures service, CancellationToken cancellationToken) =>
                Problems.From(await service.EndAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("EndTenure")
            .Produces<TenureSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapHeadcounts(RouteGroupBuilder headcounts)
    {
        headcounts.MapGet("/", async (long apartmentId, Occupancy service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListHeadcountsAsync(apartmentId, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("ListHeadcounts")
            .Produces<IReadOnlyList<HeadcountItem>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        headcounts.MapPost("/", async (CreateHeadcountRequest request, Occupancy service, CancellationToken cancellationToken) =>
                Problems.From(await service.CreateHeadcountAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("CreateHeadcount")
            .Produces<HeadcountItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        headcounts.MapPost("/{id:long}/update", async (long id, UpdateHeadcountRequest request, Occupancy service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateHeadcountAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("UpdateHeadcount")
            .Produces<HeadcountItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        headcounts.MapPost("/{id:long}/delete", async (long id, Occupancy service, CancellationToken cancellationToken) =>
                Problems.From(await service.DeleteHeadcountAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("DeleteHeadcount")
            .Produces<HeadcountItem>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static void MapVacancies(RouteGroupBuilder vacancies)
    {
        vacancies.MapGet("/", async (long apartmentId, Occupancy service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListVacanciesAsync(apartmentId, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("ListVacancies")
            .Produces<IReadOnlyList<VacancyItem>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        vacancies.MapPost("/", async (CreateVacancyRequest request, Occupancy service, CancellationToken cancellationToken) =>
                Problems.From(await service.CreateVacancyAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("CreateVacancy")
            .Produces<VacancyItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        vacancies.MapPost("/{id:long}/update", async (long id, UpdateVacancyRequest request, Occupancy service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateVacancyAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("UpdateVacancy")
            .Produces<VacancyItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        vacancies.MapPost("/{id:long}/delete", async (long id, Occupancy service, CancellationToken cancellationToken) =>
                Problems.From(await service.DeleteVacancyAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("DeleteVacancy")
            .Produces<VacancyItem>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
