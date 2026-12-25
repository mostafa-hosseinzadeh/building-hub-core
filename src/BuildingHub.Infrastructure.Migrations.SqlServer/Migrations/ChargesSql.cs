using BuildingHub.Infrastructure.Persistence;

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations;

/// <summary>Hand-written SQL of the Charges migration (DBC-01), the SQL Server form of the PostgreSQL migration's.</summary>
internal static class ChargesSql
{
    /// <summary>Runs last, and goes with its table on the way down. What was issued, and what it was worked out from, never
    /// changes (R-0008 FR-8, FR-9).</summary>
    public static string Up => $"""
        CREATE TRIGGER "Charges"."{SqlServerSafetyNets.ChargeLineShareNoChangeTrigger}" ON "Charges"."ChargeLineShare"
        AFTER UPDATE, DELETE AS
        BEGIN
            SET NOCOUNT ON;
            IF NOT EXISTS (SELECT 1 FROM deleted) RETURN;
            THROW {SqlServerSafetyNets.AppendOnlyError}, N'Issued shares never change.', 1;
        END
        """;
}
