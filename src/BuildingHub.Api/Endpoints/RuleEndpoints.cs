using BuildingHub.Api.Access;
using BuildingHub.Application.Rules;
using BuildingHub.Contracts.Rules;

namespace BuildingHub.Api.Endpoints;

/// <summary>A building's decisions and rules (R-0006), under <c>/buildings/{route}/decisions</c> and <c>/rules</c>. Its
/// manager changes them; every member reads the rules in force.</summary>
internal static class RuleEndpoints
{
    public static RouteGroupBuilder MapRuleEndpoints(this RouteGroupBuilder building)
    {
        MapDecisions(building.MapGroup("/decisions").WithTags("Rules"));
        MapRules(building.MapGroup("/rules").WithTags("Rules"));
        return building;
    }

    private static void MapDecisions(RouteGroupBuilder decisions)
    {
        decisions.MapGet("/", async (Decisions service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListDecisions");

        decisions.MapGet("/{id:long}", async (long id, Decisions service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("GetDecision")
            .Produces<DecisionDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        decisions.MapPost("/", async (RecordDecisionRequest request, Decisions service, CancellationToken cancellationToken) =>
                Problems.From(await service.RecordAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("RecordDecision")
            .Produces<DecisionDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        decisions.MapPost("/{id:long}/update", async (long id, UpdateDecisionRequest request, Decisions service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("UpdateDecision")
            .Produces<DecisionDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        decisions.MapPost("/{id:long}/files", async (long id, AddDecisionFilesRequest request, Decisions service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddFilesAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("AddDecisionFiles")
            .Produces<DecisionDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static void MapRules(RouteGroupBuilder rules)
    {
        rules.MapGet("/in-force", async (BuildingRules service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.InForceAsync(cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("GetRulesInForce");

        rules.MapGet("/", async (BuildingRules service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("ListRules");

        rules.MapGet("/{id:long}", async (long id, BuildingRules service, CancellationToken cancellationToken) =>
                Problems.From(await service.GetAsync(id, cancellationToken)))
            .RequirePolicy(Policies.ManagementRead)
            .WithName("GetRule")
            .Produces<RuleItem>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        rules.MapPost("/", async (AddRuleRequest request, BuildingRules service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddAsync(request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("AddRule")
            .Produces<RuleItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        rules.MapPost("/{id:long}/versions", async (long id, SaveRuleVersionRequest request, BuildingRules service, CancellationToken cancellationToken) =>
                Problems.From(await service.AddVersionAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("AddRuleVersion")
            .Produces<RuleItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        rules.MapPost("/{id:long}/versions/{versionId:long}/update", async (
                long id, long versionId, SaveRuleVersionRequest request, BuildingRules service, CancellationToken cancellationToken) =>
                Problems.From(await service.UpdateVersionAsync(id, versionId, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("UpdateRuleVersion")
            .Produces<RuleItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        rules.MapPost("/{id:long}/versions/{versionId:long}/delete", async (long id, long versionId, BuildingRules service, CancellationToken cancellationToken) =>
                Problems.From(await service.RemoveVersionAsync(id, versionId, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("DeleteRuleVersion")
            .Produces<IReadOnlyList<RuleItem>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        rules.MapPost("/{id:long}/end", async (long id, EndRuleRequest request, BuildingRules service, CancellationToken cancellationToken) =>
                Problems.From(await service.EndAsync(id, request, cancellationToken)))
            .RequirePolicy(Policies.Management)
            .WithName("EndRule")
            .Produces<RuleItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
