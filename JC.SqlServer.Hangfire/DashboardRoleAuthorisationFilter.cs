using Hangfire.Annotations;
using Hangfire.Dashboard;

namespace JC.SqlServer.Hangfire;

/// <summary>
/// Limits the Hangfire dashboard to signed-in users holding at least one of the given roles.
/// </summary>
public class DashboardRoleAuthorisationFilter : IDashboardAuthorizationFilter
{
    private readonly string[] _roles;

    /// <summary>Creates a filter allowing users in any of the given roles.</summary>
    /// <param name="roles">The role names, matched as the application's role claims are.</param>
    /// <exception cref="ArgumentException">Thrown if no roles are given, or one is null or blank.</exception>
    public DashboardRoleAuthorisationFilter(params string[] roles)
    {
        if (roles.Length == 0 || roles.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("At least one role is required, and none may be blank.", nameof(roles));

        _roles = [.. roles];
    }

    /// <inheritdoc />
    public bool Authorize([NotNull] DashboardContext context)
    {
        var user = context.GetHttpContext().User;
        return user.Identity?.IsAuthenticated == true && _roles.Any(user.IsInRole);
    }
}
