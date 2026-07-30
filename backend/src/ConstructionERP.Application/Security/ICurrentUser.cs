namespace ConstructionERP.Application.Security;

/// <summary>
/// The principal executing the current operation.
/// </summary>
/// <remarks>
/// Deliberately free of any authentication mechanism: no ASP.NET Core Identity type, no
/// <c>ClaimsPrincipal</c>, no HTTP. Application code that needs to know "who is doing this"
/// depends on this contract; the composition root decides how it is satisfied. The HTTP
/// implementation lives in ConstructionERP.Api.
/// </remarks>
public interface ICurrentUser
{
    /// <summary>Whether an authenticated principal is attached to the current operation.</summary>
    bool IsAuthenticated { get; }

    /// <summary>The authenticated user's identifier, or <c>null</c> when anonymous.</summary>
    Guid? UserId { get; }

    /// <summary>The authenticated user's email address, or <c>null</c> when anonymous.</summary>
    string? Email { get; }

    /// <summary>Role names granted to the current principal. Empty when anonymous.</summary>
    IReadOnlyCollection<string> Roles { get; }

    /// <summary>Whether the current principal holds the named role.</summary>
    bool IsInRole(string role);
}
