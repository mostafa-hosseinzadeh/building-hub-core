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
        { "BuildingHub.Web.Client", ["BuildingHub.Contracts"] },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public void Projects_depend_only_on_lower_layers(string project, string[] allowed)
    {
        var forbidden = Layers.Where(l => l != project && !allowed.Contains(l)).ToArray();

        // Compiled references catch dependencies even before a project has types.
        var referenced = Assemblies[project].GetReferencedAssemblies().Select(a => a.Name);
        Assert.DoesNotContain(referenced, forbidden.Contains);

        var rule = Types().That().ResideInAssembly(Assemblies[project])
            .Should().NotDependOnAny(Types().That().ResideInAssembly(Assemblies[forbidden[0]], [.. forbidden.Skip(1).Select(f => Assemblies[f])]))
            .WithoutRequiringPositiveResults();
        AssertRule(rule);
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
