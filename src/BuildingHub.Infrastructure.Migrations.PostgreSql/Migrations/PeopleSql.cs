namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations;

/// <summary>Hand-written SQL of the People migration (DBC-01): rules the EF model cannot express. btree_gist was
/// created by the Apartments migration.</summary>
internal static class PeopleSql
{
    public const string Up = """
        -- Tenures of one kind never overlap for an apartment (R-0002 FR-8). "ToDate" is inclusive; null is open-ended.
        ALTER TABLE "People"."Tenure" ADD CONSTRAINT "EX_Tenure_NoOverlap"
            EXCLUDE USING gist (
                "ApartmentId" WITH =,
                "Kind" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);

        -- Headcount periods never overlap for an apartment (R-0002 FR-8).
        ALTER TABLE "People"."Headcount" ADD CONSTRAINT "EX_Headcount_NoOverlap"
            EXCLUDE USING gist (
                "ApartmentId" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);

        -- Explicit vacancy periods never overlap for an apartment (R-0002 FR-6).
        ALTER TABLE "People"."VacancyPeriod" ADD CONSTRAINT "EX_VacancyPeriod_NoOverlap"
            EXCLUDE USING gist (
                "ApartmentId" WITH =,
                daterange("FromDate", "ToDate", '[]') WITH &&);
        """;

    public const string Down = """
        ALTER TABLE "People"."VacancyPeriod" DROP CONSTRAINT "EX_VacancyPeriod_NoOverlap";
        ALTER TABLE "People"."Headcount" DROP CONSTRAINT "EX_Headcount_NoOverlap";
        ALTER TABLE "People"."Tenure" DROP CONSTRAINT "EX_Tenure_NoOverlap";
        """;
}
