namespace BuildingHub.Infrastructure.Persistence;

/// <summary>
/// Names shared by the SQL Server model and the T-SQL of its migrations (ADR 0017; docs/database/README.md). SQL
/// Server has no exclusion constraints, partial unique index on a constant or BEFORE triggers, so these rules are
/// triggers there. A trigger refuses a row by raising <see cref="ConstraintError"/> with the PostgreSQL constraint's
/// name as the message, so the application maps both engines to the same error.
/// </summary>
public static class SqlServerSafetyNets
{
    /// <summary>The error number a safety-net trigger raises; the message is the constraint's name.</summary>
    public const int ConstraintError = 51000;

    /// <summary>The error number raised when audit events would be changed or deleted.</summary>
    public const int AppendOnlyError = 51001;

    /// <summary>The application lock that orders the audit hash chain, as the advisory lock does on PostgreSQL.</summary>
    public const string AuditChainLock = "Audit.AuditEvent chain";

    public const string AuditEventChainTrigger = "TR_AuditEvent_Chain";
    public const string AuditEventNoChangeTrigger = "TR_AuditEvent_NoChange";
    public const string ApartmentAttributeValueNoOverlapTrigger = "TR_ApartmentAttributeValue_NoOverlap";
    public const string TenureNoOverlapTrigger = "TR_Tenure_NoOverlap";
    public const string HeadcountNoOverlapTrigger = "TR_Headcount_NoOverlap";
    public const string VacancyPeriodNoOverlapTrigger = "TR_VacancyPeriod_NoOverlap";
    public const string RoleAssignmentNoOverlapTrigger = "TR_RoleAssignment_NoOverlap";
}
