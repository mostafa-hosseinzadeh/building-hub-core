using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations;

/// <summary>
/// Raw SQL for SQL Server migrations, run batch by batch through <c>EXEC</c>. EF Core wraps each batch of an idempotent
/// script (<c>migrations-sqlserver.sql</c> in the Windows package, R-0022 FR-7) in <c>IF NOT EXISTS (...) BEGIN ... END</c>,
/// where <c>CREATE TRIGGER</c> and statements that use a column added in the same batch are refused; inside
/// <c>EXEC</c> they compile when they run. Applying migrations directly runs them the same way.
/// </summary>
internal static partial class BatchSql
{
    /// <summary>Runs <paramref name="sql"/>, whose batches are separated by lines holding only <c>GO</c>.</summary>
    public static void SqlInBatches(this MigrationBuilder migrationBuilder, string sql)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var batch in GoLine().Split(sql).Select(b => b.Trim()).Where(b => b.Length > 0))
        {
            migrationBuilder.Sql($"EXEC(N'{batch.Replace("'", "''", StringComparison.Ordinal)}');");
        }
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoLine();
}
