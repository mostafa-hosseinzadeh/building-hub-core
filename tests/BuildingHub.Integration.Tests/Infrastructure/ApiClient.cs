using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Files;

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>Calls the API like the client does: reads the session for the antiforgery token and sends it on POSTs.</summary>
public sealed class ApiClient(HttpClient http) : IDisposable
{
    private const string Prefix = "/api/buildinghub/v1/";
    private string? _antiforgeryToken;

    public HttpClient Http => http;

    public async Task<SessionResponse> GetSessionAsync()
    {
        var session = await http.GetFromJsonAsync<SessionResponse>(Prefix + "access/session", TestContext.Current.CancellationToken);
        _antiforgeryToken = session!.AntiforgeryToken;
        return session;
    }

    public async Task<HttpResponseMessage> PostAsync(string path, object? body, bool withAntiforgery = true, Guid? idempotencyKey = null)
    {
        if (withAntiforgery && _antiforgeryToken is null)
        {
            await GetSessionAsync();
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, Prefix + path) { Content = JsonContent.Create(body) };
        if (withAntiforgery)
        {
            request.Headers.Add("X-CSRF", _antiforgeryToken);
        }

        if (idempotencyKey is { } key)
        {
            request.Headers.Add("Idempotency-Key", key.ToString());
        }

        var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return response;
    }

    /// <summary>Uploads <paramref name="content"/> as a form's <c>file</c>, as a browser does.</summary>
    public async Task<HttpResponseMessage> UploadAsync(byte[] content, string name, bool withAntiforgery = true)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name } };
        return await UploadFormAsync(form, withAntiforgery);
    }

    /// <summary>Posts a form as it is, for one that is not well formed.</summary>
    public async Task<HttpResponseMessage> UploadFormAsync(HttpContent form, bool withAntiforgery = true)
    {
        if (_antiforgeryToken is null)
        {
            await GetSessionAsync();
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, Prefix + "files") { Content = form };
        if (withAntiforgery)
        {
            request.Headers.Add("X-CSRF", _antiforgeryToken);
        }

        return await http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<FileItem> UploadOkAsync(byte[] content, string name)
    {
        using var response = await UploadAsync(content, name);
        Assert.True(response.IsSuccessStatusCode, $"files: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return (await response.Content.ReadFromJsonAsync<FileItem>(TestContext.Current.CancellationToken))!;
    }

    public Task<HttpResponseMessage> GetAsync(string path) =>
        http.GetAsync(new Uri(Prefix + path, UriKind.Relative), TestContext.Current.CancellationToken);

    public async Task<T> GetOkAsync<T>(string path)
    {
        using var response = await GetAsync(path);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    public async Task<T> PostOkAsync<T>(string path, object? body, Guid? idempotencyKey = null)
    {
        using var response = await PostAsync(path, body, idempotencyKey: idempotencyKey);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Signs in with a password and refreshes the antiforgery token for the new identity.</summary>
    public async Task<LoginOutcome> LoginAsync(string login, string password)
    {
        var response = await PostOkAsync<LoginResponse>("access/session/login", new LoginRequest(login, password));
        await GetSessionAsync();
        return response.Outcome;
    }

    /// <summary>Signs out and refreshes the antiforgery token for the anonymous identity.</summary>
    public async Task LogoutAsync()
    {
        using var response = await PostAsync("access/session/logout", null);
        response.EnsureSuccessStatusCode();
        await GetSessionAsync();
    }

    public static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(status == response.StatusCode, $"expected {(int)status}, got {(int)response.StatusCode}: {body}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonDocument.Parse(body).RootElement.Clone();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem;
    }

    public void Dispose() => http.Dispose();
}
