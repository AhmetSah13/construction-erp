using ConstructionERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace ConstructionERP.Api.Authentication;

/// <summary>
/// Cookie authentication, antiforgery and the default authorization policy.
/// </summary>
/// <remarks>
/// The browser and the API share one origin (Vite proxies <c>/api</c> in development, Nginx
/// serves both in production), so the session lives in an <c>HttpOnly</c> cookie. No token is
/// ever handed to JavaScript.
/// </remarks>
public static class AuthenticationSetup
{
    /// <summary>Header the SPA must use to return the antiforgery request token.</summary>
    public const string AntiforgeryHeaderName = "X-CSRF-TOKEN";

    /// <summary>Cookie holding the authenticated session.</summary>
    private const string AuthenticationCookieName = "cerp.auth";

    /// <summary>Cookie holding the antiforgery cookie token.</summary>
    private const string AntiforgeryCookieName = "cerp.csrf";

    public static IServiceCollection AddCookieAuthentication(
        this IServiceCollection services,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(environment);

        // Development runs plain HTTP on localhost so that no development HTTPS certificate is
        // required. Everywhere else the cookies are Secure-only and carry the __Host- prefix,
        // which a browser accepts only when the cookie is Secure, host-only and path "/".
        var requireHttps = !environment.IsDevelopment();
        var cookiePrefix = requireHttps ? "__Host-" : string.Empty;
        var securePolicy = requireHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.None;

        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            // Registers the application, external and two-factor Identity cookie schemes.
            // SignInManager signs out of all of them, so all of them must exist.
            .AddIdentityCookies();

        // SignInManager lives in the ASP.NET Core shared framework, so it is registered by the
        // web project rather than by Infrastructure, which uses AddIdentityCore only.
        new IdentityBuilder(typeof(ApplicationUser), typeof(ApplicationRole), services)
            .AddSignInManager();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = cookiePrefix + AuthenticationCookieName;
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = securePolicy;
            // The API is only ever called from its own origin, so Strict costs nothing and
            // removes cross-site request forgery via top-level navigation entirely.
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.IsEssential = true;

            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;

            // This is an API: answer with a status code instead of redirecting to an HTML
            // login page that does not exist.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };

            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddAntiforgery(options =>
        {
            options.HeaderName = AntiforgeryHeaderName;
            options.Cookie.Name = cookiePrefix + AntiforgeryCookieName;
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = securePolicy;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.IsEssential = true;
        });

        // Endpoints are protected by default; anonymous access is an explicit, visible opt-in
        // on the few endpoints that need it (CLAUDE.md "Security").
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build());

        return services;
    }
}
