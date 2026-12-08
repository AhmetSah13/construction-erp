using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ConstructionERP.Api.Authentication;
using ConstructionERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Sends business requests the way the React client does: same-origin, cookie-authenticated,
/// and with a fresh antiforgery token on every unsafe request.
/// </summary>
internal static class ApiClientExtensions
{
    /// <summary>
    /// Matches the API's serializer: camelCase names and enums as their names.
    /// </summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Creates a client already signed in as the seeded administrator.</summary>
    public static async Task<HttpClient> CreateAdministratorClientAsync(this ApiFactory factory)
    {
        var client = factory.CreateClient();

        using var response = await client.SignInAsync(
            PostgresDatabaseFixture.AdministratorEmail,
            PostgresDatabaseFixture.AdministratorPassword);

        response.EnsureSuccessStatusCode();

        return client;
    }

    /// <summary>
    /// Creates (once) an active user who holds no role, and returns a client signed in as them.
    /// Used to prove that an authenticated user without the permission is refused.
    /// </summary>
    public static async Task<HttpClient> CreateUnprivilegedClientAsync(this ApiFactory factory)
    {
        const string email = "no.role.user@construction-erp.test";
        const string password = "Integration-Test-Pw-2";

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            if (await users.FindByEmailAsync(email) is null)
            {
                var created = await users.CreateAsync(
                    new ApplicationUser
                    {
                        UserName = email,
                        Email = email,
                        EmailConfirmed = true,
                        DisplayName = "No Role User",
                    },
                    password);
                if (!created.Succeeded)
                {
                    throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
                }
            }
        }

        var client = factory.CreateClient();
        using var response = await client.SignInAsync(email, password);
        response.EnsureSuccessStatusCode();
        return client;
    }

    public static Task<HttpResponseMessage> PostJsonAsync<TBody>(
        this HttpClient client,
        string path,
        TBody body) =>
        client.SendJsonAsync(HttpMethod.Post, path, body);

    public static Task<HttpResponseMessage> PutJsonAsync<TBody>(
        this HttpClient client,
        string path,
        TBody body) =>
        client.SendJsonAsync(HttpMethod.Put, path, body);

    /// <summary>Sends an unsafe request with no body, such as the archive endpoints.</summary>
    public static Task<HttpResponseMessage> PostEmptyAsync(this HttpClient client, string path) =>
        client.SendJsonAsync<object?>(HttpMethod.Post, path, null);

    /// <summary>
    /// Uploads a CSV file the way the import UI does: a single <c>file</c> form part, plus any
    /// other form fields the endpoint expects (such as <c>openingDate</c> or <c>note</c>).
    /// </summary>
    public static async Task<HttpResponseMessage> PostCsvAsync(
        this HttpClient client,
        string path,
        string csvContent,
        string fileName = "import.csv",
        IReadOnlyDictionary<string, string>? formFields = null)
    {
        var token = await client.GetAntiforgeryTokenAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        var content = new MultipartFormDataContent
        {
            { new StringContent(csvContent, System.Text.Encoding.UTF8, "text/csv"), "file", fileName },
        };

        if (formFields is not null)
        {
            foreach (var (key, value) in formFields)
            {
                content.Add(new StringContent(value), key);
            }
        }

        request.Content = content;
        request.Headers.Add(AuthenticationSetup.AntiforgeryHeaderName, token);

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        return JsonSerializer.Deserialize<T>(body, Json)
               ?? throw new InvalidOperationException($"Could not read a {typeof(T).Name} from: {body}");
    }

    /// <summary>Reads the <c>detail</c>, <c>title</c> and <c>errors</c> of a problem document.</summary>
    public static async Task<ProblemDocument> ReadProblemAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        return JsonSerializer.Deserialize<ProblemDocument>(body, Json)
               ?? throw new InvalidOperationException($"Could not read a problem document from: {body}");
    }

    private static async Task<HttpResponseMessage> SendJsonAsync<TBody>(
        this HttpClient client,
        HttpMethod method,
        string path,
        TBody body)
    {
        // Re-fetched every time: the token is bound to the current principal, and a stale one
        // would fail for a reason that has nothing to do with the test.
        var token = await client.GetAntiforgeryTokenAsync();

        using var request = new HttpRequestMessage(method, path);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        request.Headers.Add(AuthenticationSetup.AntiforgeryHeaderName, token);

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}

/// <summary>The parts of an RFC 9457 response the tests assert on.</summary>
internal sealed record ProblemDocument(
    string? Title,
    string? Detail,
    int? Status,
    Dictionary<string, string[]>? Errors,
    string? Code);
