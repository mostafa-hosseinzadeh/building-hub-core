using BuildingHub.Application.Ledger;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Infrastructure.Persistence;

/// <summary>The row locks of the ledger on each engine (docs/database/README.md, "Engine equivalents").</summary>
public sealed class LedgerLocks(BuildingHubDbContext db) : ILedgerLocks
{
    public async Task LockFiscalYearsAsync(CancellationToken cancellationToken)
    {
        var tenant = TenantInTransaction();
        var sql = db.Database.IsSqlServer()
            ? db.Database.SqlQuery<long>($"""SELECT "Id" AS "Value" FROM "Building"."Building" WITH (UPDLOCK, ROWLOCK) WHERE "TenantId" = {tenant}""")
            : db.Database.SqlQuery<long>($"""SELECT "Id" AS "Value" FROM "Building"."Building" WHERE "TenantId" = {tenant} FOR UPDATE""");
        await sql.ToListAsync(cancellationToken);
    }

    public async Task<long> TakeEntryNumberAsync(long fiscalYearId, CancellationToken cancellationToken)
    {
        var tenant = TenantInTransaction();
        var sql = db.Database.IsSqlServer()
            ? db.Database.SqlQuery<long>($"""
                UPDATE "Ledger"."EntryNumberCounter" SET "NextNumber" = "NextNumber" + 1
                OUTPUT deleted."NextNumber" AS "Value"
                WHERE "TenantId" = {tenant} AND "FiscalYearId" = {fiscalYearId}
                """)
            : db.Database.SqlQuery<long>($"""
                UPDATE "Ledger"."EntryNumberCounter" SET "NextNumber" = "NextNumber" + 1
                WHERE "TenantId" = {tenant} AND "FiscalYearId" = {fiscalYearId}
                RETURNING "NextNumber" - 1 AS "Value"
                """);
        return (await sql.ToListAsync(cancellationToken)).Single();
    }

    public async Task LockEntryNumbersAsync(long fiscalYearId, CancellationToken cancellationToken)
    {
        var tenant = TenantInTransaction();
        var sql = db.Database.IsSqlServer()
            ? db.Database.SqlQuery<long>($"""
                SELECT "NextNumber" AS "Value" FROM "Ledger"."EntryNumberCounter" WITH (UPDLOCK, ROWLOCK)
                WHERE "TenantId" = {tenant} AND "FiscalYearId" = {fiscalYearId}
                """)
            : db.Database.SqlQuery<long>($"""
                SELECT "NextNumber" AS "Value" FROM "Ledger"."EntryNumberCounter"
                WHERE "TenantId" = {tenant} AND "FiscalYearId" = {fiscalYearId} FOR UPDATE
                """);
        await sql.ToListAsync(cancellationToken);
    }

    private long TenantInTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The ledger is written inside a transaction, with the record that causes the entry.");
        }

        return db.CurrentTenantId ?? throw new InvalidOperationException("The ledger belongs to a building, and this request works in none.");
    }
}
