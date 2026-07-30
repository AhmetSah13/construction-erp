using System.Security.Claims;
using ConstructionERP.Application.Security;

namespace ConstructionERP.Api.Authentication;

/// <summary>
/// Satisfies <see cref="ICurrentUser"/> from the claims principal of the current HTTP request.
/// </summary>
/// <remarks>
/// The claim types are the ASP.NET Core Identity defaults
/// (<see cref="IdentityOptions.ClaimsIdentity"/>), which the cookie handler restores on every
/// request.
/// </remarks>
internal sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : null;

    public string? Email => Principal?.FindFirstValue(ClaimTypes.Email);

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(ClaimTypes.Role).Select(claim => claim.Value).ToArray() ?? [];

    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;
}
