namespace CAP.SSO.Endpoints;

/// <summary>
/// CAP's API: machine to machine, called by an application with the client credentials it already holds.
/// Every endpoint identifies the caller from its access token, so none of them takes a client id.
/// </summary>
public class ApiEndpoints
{
    // Its own prefix rather than a corner of either neighbouring surface: /sso/user is a human surface with
    // a shell and a cookie, and /connect is the specification's namespace, advertised by the discovery
    // document and not ours to extend.

    /// <summary>The prefix every API endpoint sits under. Reached with a client-credentials token.</summary>
    public const string SsoApiPathBase = "/sso/api";

    /// <summary>
    /// Free-text filter, shared by every endpoint that returns a list. Which fields it matches is the
    /// endpoint's own business, so check the one you are calling.
    /// </summary>
    public const string SearchParam = "search";

    /// <summary>The calling application itself, as CAP has it configured.</summary>
    public class ApplicationApi
    {
        /// <summary>
        /// How CAP is configured for the caller: its name, how accounts are created, and whether a second
        /// factor is required. Answers with <see cref="Models.ApplicationInfoDto"/>.
        /// </summary>
        public const string InfoPath = $"{SsoApiPathBase}/application";
    }

    /// <summary>The role catalogue an application publishes to CAP.</summary>
    public class RolesApi
    {
        // No client id on the route: the caller is identified by the token it presents, so a route
        // parameter would be an unauthenticated claim about who is calling.

        /// <summary>
        /// Where an application publishes its role catalogue. Send the full set every time: anything CAP
        /// holds that a publish does not name is flagged stale rather than removed, and an empty array is a
        /// valid publish meaning the application defines none. Answers with
        /// <see cref="Models.CatalogueSync"/>.
        /// </summary>
        public const string RoleCatalogueSyncPath = $"{SsoApiPathBase}/roles/sync";
    }

    /// <summary>The application's own members, as CAP holds them.</summary>
    public class UsersApi
    {
        /// <summary>
        /// Every member of the application, enabled or not, and the only way to get all of them.
        /// <see cref="SearchParam"/> applies here too. Answers with
        /// <see cref="Models.ApplicationUserDto"/> entries.
        /// </summary>
        public const string AllUsersPath = $"{SsoApiPathBase}/users/all";

        /// <summary>
        /// The application's members, live ones only unless <see cref="EnabledAccountsParam"/> says
        /// otherwise. Answers with <see cref="Models.ApplicationUserDto"/> entries.
        ///
        /// <see cref="SearchParam"/> matches an email or display name containing the term, or a user id
        /// exactly.
        /// </summary>
        public const string UsersPath = $"{SsoApiPathBase}/users";

        /// <summary>
        /// One member by id. Accepts <see cref="EnabledAccountsParam"/>, and answers 404 when the id is not
        /// a member of the calling application <b>or</b> the filter excludes them — so a suspended member
        /// reads as absent unless the filter is widened.
        /// </summary>
        public static string UserPath(string userId) => $"{UsersPath}/{userId}";

        /// <summary>
        /// Filters on enabled state. <c>true</c>, the default, returns members whose account and membership
        /// are both live; <c>false</c> returns the rest, so a disabled account or a suspended membership is
        /// enough to match. Send one or the other, never empty; for every member, call
        /// <see cref="AllUsersPath"/>.
        /// </summary>
        public const string EnabledAccountsParam = "enabledAccounts";
    }
}