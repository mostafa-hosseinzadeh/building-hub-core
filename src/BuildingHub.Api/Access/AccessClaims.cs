namespace BuildingHub.Api.Access;

internal static class AccessClaims
{
    /// <summary>Present with value <see cref="EnrolmentRequired"/> while a privileged user has not enrolled TOTP.</summary>
    public const string Totp = "bh:totp";
    public const string EnrolmentRequired = "enrolment-required";
    public const string DisplayName = "bh:name";
}
