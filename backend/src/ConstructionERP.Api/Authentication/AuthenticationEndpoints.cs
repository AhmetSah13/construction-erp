using ConstructionERP.Application.Security;
using ConstructionERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ConstructionERP.Api.Authentication;

/// <summary>
/// The four endpoints that make up the authentication surface. There is deliberately no
/// registration, password-reset or user-administration endpoint.
/// </summary>
public static class AuthenticationEndpoints
{
    public static IEndpointRouteBuilder MapAuthenticationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/auth").WithTags("Authentication");

        group.MapGet("/csrf", GetAntiforgeryToken)
            .AllowAnonymous()
            .WithName("GetAntiforgeryToken")
            .WithSummary("Issues the antiforgery cookie and returns the matching request token.");

        group.MapPost("/sign-in", SignInAsync)
            .AllowAnonymous()
            .WithName("SignIn")
            .WithSummary("Exchanges credentials for an HttpOnly authentication cookie.");

        group.MapPost("/sign-out", SignOutAsync)
            .WithName("SignOut")
            .WithSummary("Clears the authentication cookie.");

        group.MapGet("/me", GetCurrentUserAsync)
            .WithName("GetCurrentUser")
            .WithSummary("Returns the signed-in user and their roles.");

        return endpoints;
    }

    private static Ok<AntiforgeryTokenResponse> GetAntiforgeryToken(
        HttpContext context,
        IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);

        // The request token is bound to the antiforgery cookie of this browser; a shared cache
        // must never hand it to a different one.
        context.Response.Headers.CacheControl = "no-store, no-cache";

        return TypedResults.Ok(new AntiforgeryTokenResponse(
            tokens.RequestToken ?? string.Empty,
            AuthenticationSetup.AntiforgeryHeaderName));
    }

    private static async Task<Results<Ok<AuthenticatedUserResponse>, ValidationProblem, ProblemHttpResult>>
        SignInAsync(
            SignInRequest request,
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            errors["email"] = ["Email is required."];
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            errors["password"] = ["Password is required."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var user = await userManager.FindByEmailAsync(request.Email!);

        if (user is null)
        {
            return InvalidCredentials();
        }

        var result = await signInManager.PasswordSignInAsync(
            user,
            request.Password!,
            isPersistent: request.RememberMe,
            lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            return TypedResults.Problem(
                title: "Account locked.",
                detail: "Too many failed sign-in attempts. Try again later.",
                statusCode: StatusCodes.Status423Locked);
        }

        if (!result.Succeeded)
        {
            return InvalidCredentials();
        }

        return TypedResults.Ok(await BuildResponseAsync(user, userManager));
    }

    private static async Task<NoContent> SignOutAsync(SignInManager<ApplicationUser> signInManager)
    {
        await signInManager.SignOutAsync();

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AuthenticatedUserResponse>, UnauthorizedHttpResult>>
        GetCurrentUserAsync(ICurrentUser currentUser, UserManager<ApplicationUser> userManager)
    {
        if (currentUser.UserId is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());

        // The cookie can outlive the account it names; treat that as unauthenticated.
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await BuildResponseAsync(user, userManager));
    }

    private static async Task<AuthenticatedUserResponse> BuildResponseAsync(
        ApplicationUser user,
        UserManager<ApplicationUser> userManager)
    {
        var roles = await userManager.GetRolesAsync(user);

        return new AuthenticatedUserResponse(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            [.. roles]);
    }

    // Identical response whether the account is unknown or the password is wrong, so that the
    // endpoint cannot be used to enumerate registered email addresses.
    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem(
            title: "Invalid credentials.",
            detail: "The email address or password is incorrect.",
            statusCode: StatusCodes.Status401Unauthorized);
}
