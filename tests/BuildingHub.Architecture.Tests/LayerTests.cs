using System.Reflection;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;

namespace BuildingHub.Architecture.Tests;

/// <summary>Layer directions from docs/architecture/README.md (MONO-01) and banned APIs.</summary>
public sealed class LayerTests
{
    private static readonly string[] Layers =
    [
        "BuildingHub.Domain",
        "BuildingHub.Contracts",
        "BuildingHub.Application",
        "BuildingHub.Infrastructure",
        "BuildingHub.Infrastructure.Migrations.PostgreSql",
        "BuildingHub.Infrastructure.Migrations.SqlServer",
        "BuildingHub.Api",
        "BuildingHub.Web.Client",
    ];

    private static readonly Dictionary<string, Assembly> Assemblies =
        Layers.ToDictionary(n => n, n => Assembly.Load(new AssemblyName(n)));

    private static readonly ArchUnitNET.Domain.Architecture Model =
        new ArchLoader().LoadAssemblies([.. Assemblies.Values]).Build();

    /// <summary>For each project, the projects it may depend on.</summary>
    public static TheoryData<string, string[]> Allowed => new()
    {
        { "BuildingHub.Domain", [] },
        { "BuildingHub.Contracts", [] },
        { "BuildingHub.Application", ["BuildingHub.Domain", "BuildingHub.Contracts"] },
        { "BuildingHub.Infrastructure", ["BuildingHub.Domain", "BuildingHub.Contracts", "BuildingHub.Application"] },
        { "BuildingHub.Infrastructure.Migrations.PostgreSql", ["BuildingHub.Domain", "BuildingHub.Contracts", "BuildingHub.Application", "BuildingHub.Infrastructure"] },
        { "BuildingHub.Infrastructure.Migrations.SqlServer", ["BuildingHub.Domain", "BuildingHub.Contracts", "BuildingHub.Application", "BuildingHub.Infrastructure"] },
        { "BuildingHub.Web.Client", ["BuildingHub.Contracts"] },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public void Projects_depend_only_on_lower_layers(string project, string[] allowed)
    {
        // Using a type from another project needs a compiled reference to its assembly, so the references are
        // the complete list of project dependencies. (A type-level ArchUnit rule cannot be used here: the client
        // compiles the calendar source files too, so the same type names exist in two assemblies.)
        var forbidden = Layers.Where(l => l != project && !allowed.Contains(l)).ToArray();
        var referenced = Assemblies[project].GetReferencedAssemblies().Select(a => a.Name);

        Assert.DoesNotContain(referenced, forbidden.Contains);
    }

    /// <summary>The projects that may hold engine-specific code (ADR 0017).</summary>
    private static readonly string[] EngineProjects =
    [
        "BuildingHub.Infrastructure",
        "BuildingHub.Infrastructure.Migrations.PostgreSql",
        "BuildingHub.Infrastructure.Migrations.SqlServer",
    ];

    /// <summary>The database drivers and EF Core providers, by assembly name.</summary>
    private static readonly string[] EngineAssemblies =
    [
        "Npgsql",
        "Npgsql.EntityFrameworkCore.PostgreSQL",
        "Microsoft.Data.SqlClient",
        "Microsoft.EntityFrameworkCore.SqlServer",
    ];

    public static TheoryData<string> EngineNeutralProjects => [.. Layers.Except(EngineProjects)];

    [Theory]
    [MemberData(nameof(EngineNeutralProjects))]
    public void Database_engine_types_stay_in_infrastructure(string project)
    {
        var referenced = Assemblies[project].GetReferencedAssemblies().Select(a => a.Name);

        Assert.DoesNotContain(referenced, EngineAssemblies.Contains);
    }

    [Fact]
    public void PersianCalendar_is_not_used_in_production_code()
    {
        // Allowed only in tests/BuildingHub.Domain.Tests and build/tools (ADR 0009).
        var rule = Types().That().ResideInAssembly(Assemblies.Values.First(), [.. Assemblies.Values.Skip(1)])
            .Should().NotDependOnAnyTypesThat().HaveFullName(typeof(System.Globalization.PersianCalendar).FullName!)
            .WithoutRequiringPositiveResults();
        AssertRule(rule);
    }

    private static void AssertRule(ArchRule<ArchUnitNET.Domain.IType> rule)
    {
        var failures = rule.Evaluate(Model).Where(r => !r.Passed).Select(r => r.Description).ToList();
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
