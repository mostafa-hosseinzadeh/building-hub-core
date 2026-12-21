using System.Data.Common;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>What each engine raises when a safety net refuses a direct write (ADR 0017).</summary>
public static class DatabaseErrors
{
    /// <summary>An exclusion constraint on PostgreSQL, the overlap trigger on SQL Server.</summary>
    public static void AssertOverlap(DbException error, string constraint)
    {
        switch (error)
        {
            case PostgresException postgres:
                Assert.Equal(PostgresErrorCodes.ExclusionViolation, postgres.SqlState);
                Assert.Equal(constraint, postgres.ConstraintName);
                break;
            case SqlException sql:
                Assert.Equal(SqlServerSafetyNets.ConstraintError, sql.Number);
                Assert.Equal(constraint, sql.Message);
                break;
            default:
                Assert.Fail($"unexpected {error.GetType().Name}: {error.Message}");
                break;
        }
    }

    /// <summary>A rule kept by a trigger that names it like a CHECK constraint.</summary>
    public static void AssertRule(DbException error, string rule)
    {
        switch (error)
        {
            case PostgresException postgres:
                Assert.Equal((PostgresErrorCodes.CheckViolation, rule), (postgres.SqlState, postgres.ConstraintName));
                break;
            case SqlException sql:
                Assert.Equal((SqlServerSafetyNets.ConstraintError, rule), (sql.Number, sql.Message));
                break;
            default:
                Assert.Fail($"unexpected {error.GetType().Name}: {error.Message}");
                break;
        }
    }

    /// <summary>The append-only trigger, or on SQL Server the foreign key that stops TRUNCATE.</summary>
    public static void AssertAppendOnly(DbException error)
    {
        const int TruncateReferencedTable = 4712;
        switch (error)
        {
            case PostgresException postgres:
                Assert.Equal(PostgresErrorCodes.RestrictViolation, postgres.SqlState);
                break;
            case SqlException sql:
                Assert.Contains(sql.Number, new[] { SqlServerSafetyNets.AppendOnlyError, TruncateReferencedTable });
                break;
            default:
                Assert.Fail($"unexpected {error.GetType().Name}: {error.Message}");
                break;
        }
    }
}
