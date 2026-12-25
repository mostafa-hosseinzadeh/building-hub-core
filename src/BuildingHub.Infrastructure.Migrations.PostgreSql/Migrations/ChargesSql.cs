namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the Charges migration (DBC-01).</summary>
internal static class ChargesSql
{
    /// <summary>Runs last.</summary>
    public const string Up = """
        -- What was issued, and what it was worked out from, never changes (R-0008 FR-8, FR-9).
        CREATE FUNCTION "Charges"."RefuseShareChange"() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'Issued shares never change.' USING ERRCODE = 'restrict_violation';
        END
        $$;
        CREATE TRIGGER "TR_ChargeLineShare_NoChange" BEFORE UPDATE OR DELETE OR TRUNCATE ON "Charges"."ChargeLineShare"
            FOR EACH STATEMENT EXECUTE FUNCTION "Charges"."RefuseShareChange"();
        """;

    /// <summary>Runs last on the way down: the trigger goes with its table, the function stays behind.</summary>
    public const string Down = """DROP FUNCTION "Charges"."RefuseShareChange"();""";
}
