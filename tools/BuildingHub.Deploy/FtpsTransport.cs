using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using FluentFTP;
using FluentFTP.Exceptions;

namespace BuildingHub.Deploy;

/// <summary>
/// FTPS with explicit TLS (plan section 3, risk K22). The client asks for TLS before it sends the user name, so a
/// server without TLS gets no password; data connections are encrypted too. The host's certificate must pass normal
/// validation, or match the pinned fingerprint of the site file.
/// </summary>
internal sealed class FtpsTransport : IDeployTransport
{
    private readonly SiteSettings _site;
    private readonly AsyncFtpClient _client;

    public FtpsTransport(SiteSettings site, string password)
    {
        _site = site;
        _client = new AsyncFtpClient(site.Host, site.User, password, site.Port, new FtpConfig
        {
            EncryptionMode = FtpEncryptionMode.Explicit,
            DataConnectionEncryption = true,
            ValidateAnyCertificate = false,
            SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            ConnectTimeout = 20_000,
            ReadTimeout = 30_000,
            DataConnectionConnectTimeout = 20_000,
            DataConnectionReadTimeout = 60_000,
            RetryAttempts = 1,
        });
        _client.ValidateCertificate += Validate;
    }

    /// <summary>Why the last certificate was refused, for the error message.</summary>
    private string? _refusal;

    private void Validate(FluentFTP.Client.BaseClient.BaseFtpClient control, FtpSslValidationEventArgs e)
    {
        if (_site.CertificateSha256 is { } pinned)
        {
            var actual = e.Certificate is null ? "" : Convert.ToHexString(SHA256.HashData(e.Certificate.GetRawCertData()));
            e.Accept = CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(actual),
                System.Text.Encoding.ASCII.GetBytes(SiteSettings.NormalizedFingerprint(pinned)));
            _refusal = e.Accept ? null : $"its SHA-256 fingerprint is {actual}, not the one in the site file";
        }
        else
        {
            e.Accept = e.PolicyErrors == SslPolicyErrors.None;
            _refusal = e.Accept ? null : $"{e.PolicyErrors}; for a self-signed certificate put its fingerprint in certificateSha256";
        }
    }

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _client.Connect(cancellationToken);
        }
        catch (FtpAuthenticationException e)
        {
            throw new DeployException($"The host refused the login ({e.Message.Trim()}); check the user name, the password and remoteRoot.", e);
        }
        catch (FtpSecurityNotAvailableException e)
        {
            throw new DeployException("The host does not offer FTPS (explicit TLS); plain FTP is refused, nothing was sent.", e);
        }
        catch (Exception e) when (_refusal is not null && e is AuthenticationException or FtpInvalidCertificateException or IOException)
        {
            throw new DeployException($"The host's certificate failed validation: {_refusal}. Nothing was sent.", e);
        }
        catch (Exception e) when (e is FtpException or IOException or System.Net.Sockets.SocketException or TimeoutException or AuthenticationException)
        {
            throw new DeployException($"Cannot connect to {_site.Host}:{_site.Port}: {e.Message}", e);
        }
    }

    public async Task<byte[]?> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        var remote = Remote(path);
        return await _client.FileExists(remote, cancellationToken)
            ? await _client.DownloadBytes(remote, cancellationToken)
            : null;
    }

    public async Task UploadAsync(string path, Stream content, CancellationToken cancellationToken)
    {
        var status = await _client.UploadStream(content, Remote(path), FtpRemoteExists.Overwrite, createRemoteDir: true, token: cancellationToken);
        if (status != FtpStatus.Success)
        {
            throw new DeployException($"Uploading {path} failed ({status}).");
        }
    }

    public async Task MoveAsync(string from, string to, CancellationToken cancellationToken)
    {
        if (!await _client.MoveFile(Remote(from), Remote(to), FtpRemoteExists.Overwrite, cancellationToken))
        {
            throw new DeployException($"Renaming {from} to {to} failed.");
        }
    }

    public async Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        var remote = Remote(path);
        if (await _client.FileExists(remote, cancellationToken))
        {
            await _client.DeleteFile(remote, cancellationToken);
        }
    }

    private string Remote(string path) => $"{_site.RemoteRoot.TrimEnd('/')}/{path}";

    public async ValueTask DisposeAsync()
    {
        _client.ValidateCertificate -= Validate;
        await _client.DisposeAsync();
    }
}
