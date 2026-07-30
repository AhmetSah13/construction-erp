using System.Net.Http.Json;
using System.Text.Json;
using ConstructionERP.Api.Authentication;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// The client-side half of the cookie plus antiforgery handshake, mirroring what the React
/// client does.
/// </summary>
internal static class AuthenticationTestExtensions
{
    /// <summary>
    /// Fetches a fresh antiforgery request token.
    /// </summary>
    /// <remarks>
    /// The token is bound to the current principal, so it must be re-fetched after the
    /// authenticated identity changes. Callers therefore always request a new one.
    /// </remarks>
    public static async Task<string> GetAntiforgeryTokenAsync(this HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/csrf", TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return document.RootElement.GetProperty("token").GetString()!;
    }

    /// <summary>Posts credentials with a valid antiforgery token.</summary>
    public static async Task<HttpResponseMessage> SignInAsync(
        this HttpClient client,
        string email,
        string password)
    {
        var token = await client.GetAntiforgeryTokenAsync();

        return await client.PostWithAntiforgeryAsync(
            "/api/auth/sign-in",
            new SignInRequest(email, password),
            token);
    }

    /// <summary>Posts sign-out with a token issued for the currently signed-in principal.</summary>
    public static async Task<HttpResponseMessage> SignOutAsync(this HttpClient client)
    {
        var token = await client.GetAntiforgeryTokenAsync();

        return await client.PostWithAntiforgeryAsync<object?>("/api/auth/sign-out", null, token);
    }

    public static async Task<HttpResponseMessage> PostWithAntiforgeryAsync<TBody>(
        this HttpClient client,
        string path,
        TBody body,
        string? antiforgeryToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (antiforgeryToken is not null)
        {
            request.Headers.Add(AuthenticationSetup.AntiforgeryHeaderName, antiforgeryToken);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
