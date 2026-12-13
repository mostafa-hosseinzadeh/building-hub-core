namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the Apartments migration (DBC-01): rules the EF model cannot express.</summary>
internal static class ApartmentsSql
{
    public const string Up = """
        -- Exclusion constraints on date ranges need equality on plain columns inside a GiST index. btree_gist is a
        -- trusted extension, so the database owner can create it without superuser rights.
        CREATE EXTENSION IF NOT EXISTS btree_gist;

        -- Values of one apartment attribute never overlap (R-0001 FR-3). "EffectiveTo" is inclusive; null is open-ended.
        ALTER TABLE "Building"."ApartmentAttributeValue" ADD CONSTRAINT "EX_ApartmentAttributeValue_NoOverlap"
            EXCLUDE USING gist (
                "ApartmentId" WITH =,
                "Attribute" WITH =,
                daterange("EffectiveFrom", "EffectiveTo", '[]') WITH &&);
        """;

    // The extension stays: dropping it would fail or break other objects that use it.
    public const string Down = """
        ALTER TABLE "Building"."ApartmentAttributeValue" DROP CONSTRAINT "EX_ApartmentAttributeValue_NoOverlap";
        """;
}
