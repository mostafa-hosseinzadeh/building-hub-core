namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the RulesAndDecisions migration (DBC-01).</summary>
internal static class RulesSql
{
    /// <summary>Runs last. The constraint goes with its table on the way down.</summary>
    public const string Up = """
        -- Versions of a rule never overlap (R-0006 FR-4). "EffectiveTo" is inclusive; null is open-ended.
        ALTER TABLE "Rules"."RuleVersion" ADD CONSTRAINT "EX_RuleVersion_NoOverlap"
            EXCLUDE USING gist (
                "RuleId" WITH =,
                daterange("EffectiveFrom", "EffectiveTo", '[]') WITH &&);
        """;
}
