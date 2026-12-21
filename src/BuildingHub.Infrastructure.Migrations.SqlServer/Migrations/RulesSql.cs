using BuildingHub.Infrastructure.Persistence;

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations;

/// <summary>Hand-written SQL of the RulesAndDecisions migration (DBC-01), the SQL Server form of the PostgreSQL
/// migration's.</summary>
internal static class RulesSql
{
    /// <summary>Versions of a rule never overlap (R-0006 FR-4). Runs last; the trigger goes with its table on the way
    /// down.</summary>
    public static string Up => SafetyNetsSql.Overlap(
        "Rules", "RuleVersion", SqlServerSafetyNets.RuleVersionNoOverlapTrigger, "EX_RuleVersion_NoOverlap", ["RuleId"], "EffectiveFrom", "EffectiveTo");
}
