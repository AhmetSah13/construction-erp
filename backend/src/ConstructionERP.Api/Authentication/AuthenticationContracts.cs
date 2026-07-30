namespace ConstructionERP.Api.Authentication;

/// <summary>Credentials submitted to <c>POST /api/auth/sign-in</c>.</summary>
/// <param name="Email">Email address, which is also the sign-in user name.</param>
/// <param name="Password">The account password.</param>
/// <param name="RememberMe">
/// Whether the session survives closing the browser. When <c>false</c> the authentication
/// cookie is a session cookie.
/// </param>
public sealed record SignInRequest(string? Email, string? Password, bool RememberMe = false);

/// <summary>The signed-in principal, as returned by sign-in and <c>GET /api/auth/me</c>.</summary>
public sealed record AuthenticatedUserResponse(
    Guid Id,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles);

/// <summary>The antiforgery request token and the header it must be returned in.</summary>
public sealed record AntiforgeryTokenResponse(string Token, string HeaderName);
