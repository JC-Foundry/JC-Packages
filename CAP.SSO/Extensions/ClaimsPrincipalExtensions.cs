using System.Security.Claims;
using CAP.SSO.Models;

namespace CAP.SSO.Extensions;

/// <summary>
/// CAP's role claims, read by naming the claim type rather than relying on the handler's
/// <see cref="OIDC.Projection.RoleClaimType"/> having been configured.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// Every role key CAP issued for the application this token was addressed to, as published in its
    /// catalogue. Empty when the <see cref="OIDC.Scopes.Roles"/> scope was not granted.
    /// </summary>
    public static IReadOnlyList<string> GetCapRoles(this ClaimsPrincipal? principal)
        => principal is null
            ? []
            : principal.FindAll(OIDC.Claims.Role)
                .Select(claim => claim.Value)
                .ToList().AsReadOnly();

    /// <summary>
    /// Whether this token carries a role. Ordinal and case-sensitive, and CAP keeps the casing a key was
    /// first published with, so match on the catalogue rather than on your own source.
    /// </summary>
    public static bool HasCapRole(this ClaimsPrincipal? principal, string? role)
    {
        if (principal is null || string.IsNullOrEmpty(role)) return false;

        foreach (var claim in principal.FindAll(OIDC.Claims.Role))
            if (string.Equals(claim.Value, role, StringComparison.Ordinal))
                return true;

        return false;
    }
}
