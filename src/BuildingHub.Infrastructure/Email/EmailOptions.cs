namespace BuildingHub.Infrastructure.Email;

public enum SmtpSecurity
{
    /// <summary>Plain connection upgraded with STARTTLS, required (usually port 587).</summary>
    StartTls,

    /// <summary>TLS from the start (usually port 465).</summary>
    SslOnConnect,

    /// <summary>No encryption: only for a relay on the same host or in tests.</summary>
    None,
}

/// <summary>Configuration section <c>Email</c> (docs/deployment/README.md), shared by password reset and alerts. Email
/// is off until <c>Email:From</c> and <c>Email:Smtp:Host</c> are set; password reset by email also needs
/// <c>App:PublicBaseUrl</c> for the link.</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>The sender address, for example <c>BuildingHub &lt;noreply@example.org&gt;</c>.</summary>
    public string? From { get; set; }

    public SmtpOptions Smtp { get; set; } = new();

    public bool IsConfigured => !string.IsNullOrWhiteSpace(From) && !string.IsNullOrWhiteSpace(Smtp.Host);
}

public sealed class SmtpOptions
{
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;

    public string? UserName { get; set; }

    /// <summary>A secret: environment variable or Docker secret only.</summary>
    public string? Password { get; set; }
}
