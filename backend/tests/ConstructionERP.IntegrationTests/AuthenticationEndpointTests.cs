using System.Net;
using System.Text.Json;
using ConstructionERP.Api.Authentication;
using ConstructionERP.Application.Security;
using ConstructionERP.IntegrationTests.Infrastructure;

namespace ConstructionERP.IntegrationTests;

[Collection(ApiCollectionDefinition.Name)]
public sealed class AuthenticationEndpointTests(PostgresDatabaseFixture database)
{
    [Fact]
    public async Task HealthEndpoints_RemainAnonymous_UnderTheFallbackPolicy()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        using var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task AntiforgeryToken_IsIssuedAnonymously_AndIsNotCached()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/auth/csrf", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("token").GetString()));
        Assert.Equal(
            AuthenticationSetup.AntiforgeryHeaderName,
            document.RootElement.GetProperty("headerName").GetString());
    }

    [Fact]
    public async Task ProtectedEndpoint_RejectsUnauthenticatedRequests()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_RejectsRequestsWithoutAnAntiforgeryToken()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.PostWithAntiforgeryAsync(
            "/api/auth/sign-in",
            new SignInRequest(PostgresDatabaseFixture.AdministratorEmail, PostgresDatabaseFixture.AdministratorPassword),
            antiforgeryToken: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(AuthenticationCookiesOf(response));
    }

    [Fact]
    public async Task SignIn_RejectsRequestsWithAnInvalidAntiforgeryToken()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        // A well-formed token from a different token set: the antiforgery cookie is present
        // but the request token does not match it.
        var token = await client.GetAntiforgeryTokenAsync();
        var tampered = Tamper(token);

        using var response = await client.PostWithAntiforgeryAsync(
            "/api/auth/sign-in",
            new SignInRequest(PostgresDatabaseFixture.AdministratorEmail, PostgresDatabaseFixture.AdministratorPassword),
            tampered);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(AuthenticationCookiesOf(response));
    }

    [Fact]
    public async Task SignIn_ReturnsValidationProblem_WhenCredentialsAreMissing()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        var token = await client.GetAntiforgeryTokenAsync();

        using var response = await client.PostWithAntiforgeryAsync(
            "/api/auth/sign-in",
            new SignInRequest(Email: "  ", Password: null),
            token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var errors = document.RootElement.GetProperty("errors");

        Assert.True(errors.TryGetProperty("email", out _));
        Assert.True(errors.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task SignIn_RejectsInvalidCredentials_WithoutIssuingACookie()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail,
            "Definitely-Not-The-Pw-9");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(AuthenticationCookiesOf(response));
    }

    [Fact]
    public async Task SignIn_RejectsUnknownAccounts_WithTheSameResponseAsAWrongPassword()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var unknown = await client.SignInAsync("nobody@construction-erp.test", "Definitely-Not-The-Pw-9");
        using var wrongPassword = await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail,
            "Definitely-Not-The-Pw-9");

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);

        // Everything except the per-request trace identifier must be identical, or the endpoint
        // would tell an attacker which email addresses are registered.
        Assert.Equal(
            await ProblemWithoutTraceIdAsync(wrongPassword),
            await ProblemWithoutTraceIdAsync(unknown));
    }

    [Fact]
    public async Task SignIn_IssuesAnHttpOnlyAuthenticationCookie_ForValidCredentials()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail,
            PostgresDatabaseFixture.AdministratorPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cookie = Assert.Single(AuthenticationCookiesOf(response));

        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);

        // Development runs plain HTTP on localhost, so the cookie must not be Secure-only.
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Me_ReturnsTheAuthenticatedUser_AfterSignIn()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var signIn = await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail,
            PostgresDatabaseFixture.AdministratorPassword);

        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);

        using var response = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var root = document.RootElement;

        Assert.NotEqual(Guid.Empty, root.GetProperty("id").GetGuid());
        Assert.Equal(PostgresDatabaseFixture.AdministratorEmail, root.GetProperty("email").GetString());
        Assert.Equal(PostgresDatabaseFixture.AdministratorDisplayName, root.GetProperty("displayName").GetString());
        Assert.Contains(
            ApplicationRoles.Administrator,
            root.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
    }

    [Fact]
    public async Task Me_NeverReturnsThePasswordHash()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var signIn = await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail,
            PostgresDatabaseFixture.AdministratorPassword);

        signIn.EnsureSuccessStatusCode();

        using var response = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SignOut_RequiresAuthentication()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        var token = await client.GetAntiforgeryTokenAsync();

        using var response = await client.PostWithAntiforgeryAsync<object?>("/api/auth/sign-out", null, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SignOut_EndsTheAuthenticatedSession()
    {
        using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var signIn = await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail,
            PostgresDatabaseFixture.AdministratorPassword);

        signIn.EnsureSuccessStatusCode();

        using var signOut = await client.SignOutAsync();

        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);

        using var afterSignOut = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, afterSignOut.StatusCode);
    }

    private static async Task<string> ProblemWithoutTraceIdAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return string.Join(
            '|',
            document.RootElement
                .EnumerateObject()
                .Where(property => !string.Equals(property.Name, "traceId", StringComparison.Ordinal))
                .OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => $"{property.Name}={property.Value}"));
    }

    private static List<string> AuthenticationCookiesOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? [.. cookies.Where(cookie =>
                cookie.StartsWith("cerp.auth=", StringComparison.Ordinal)
                && !cookie.StartsWith("cerp.auth=;", StringComparison.Ordinal))]
            : [];

    // Flips one character of the base64url request token so that it stays well-formed but no
    // longer matches the antiforgery cookie.
    private static string Tamper(string token)
    {
        var characters = token.ToCharArray();
        var index = characters.Length / 2;

        characters[index] = characters[index] == 'A' ? 'B' : 'A';

        return new string(characters);
    }
}
