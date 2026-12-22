using JC.Identity.Shared.Authentication;
using OpenIddict.Abstractions;

namespace CAP.SSO.Models;

/// <summary>
/// The protocol vocabulary CAP issues and JC.CAP reads. Every value is defined <b>by reference</b> to
/// OpenIddict's own constant rather than restated as a literal, so none of them can drift from the wire.
///
/// What this file adds is the <b>subset</b>: <c>OpenIddictConstants</c> names dozens, and these are the
/// ones CAP actually uses. Anything absent here, CAP does not issue.
/// </summary>
public static class OIDC
{
    /// <summary>What a client may ask for. Anything outside this set is refused at the authorize endpoint.</summary>
    public static class Scopes
    {
        /// <summary>Required on every sign-in. Its absence is what makes a request plain OAuth, not OIDC.</summary>
        public const string OpenId = OpenIddictConstants.Scopes.OpenId;

        /// <summary>Releases the user's name and username.</summary>
        public const string Profile = OpenIddictConstants.Scopes.Profile;

        /// <summary>Releases the user's email address.</summary>
        public const string Email = OpenIddictConstants.Scopes.Email;

        /// <summary>The user's role assignments for the requesting application, and no other.</summary>
        public const string Roles = OpenIddictConstants.Scopes.Roles;

        /// <summary>
        /// Refresh tokens. CAP re-checks the application, the account and its membership on every refresh,
        /// so access withdrawn in CAP ends the session at the next refresh rather than at token expiry.
        /// </summary>
        public const string OfflineAccess = OpenIddictConstants.Scopes.OfflineAccess;

        /// <summary>
        /// The JC identity block a JC.CAP application needs to populate <c>IUserInfo</c>.
        ///
        /// Self-sufficient: it releases <see cref="Claims.Email"/> and <see cref="Claims.Name"/> as well, so
        /// an application cannot half-populate itself by forgetting <see cref="Profile"/>.
        /// </summary>
        public const string CapIdentity = "cap_identity";

        /// <summary>
        /// Reaching CAP's API under <see cref="Endpoints.ApiEndpoints.SsoApiPathBase"/>. Carried by a
        /// client-credentials token, so it authorises an <b>application</b> rather than a person.
        /// </summary>
        /// <remarks>
        /// Request it on the client-credentials flow only. A user's token must never carry it:
        /// <see cref="CapIdentity"/> rides a user's token and only reads, where this one acts as the
        /// application itself.
        /// </remarks>
        public const string CapApi = "cap_api";
    }

    /// <summary>What CAP stamps on a token.</summary>
    public static class Claims
    {
        /// <summary>
        /// The user's CAP account id, stable for the life of the account. JC.CAP keys its <c>IUserInfo</c>
        /// off this, so the application's own audit trail names the real end user.
        /// </summary>
        public const string Subject = OpenIddictConstants.Claims.Subject;

        /// <summary>The person's full name. See <see cref="PreferredUsername"/> for the username.</summary>
        public const string Name = OpenIddictConstants.Claims.Name;

        /// <summary>The user's email address, which in CAP is also their username.</summary>
        public const string Email = OpenIddictConstants.Claims.Email;

        /// <summary>
        /// One claim per role the user holds in the requesting application, carrying the bare role key as
        /// published. Not namespaced by application: a token has exactly one audience, which is already in
        /// <see cref="Audience"/>.
        /// </summary>
        public const string Role = OpenIddictConstants.Claims.Role;

        /// <summary>The <c>SsoApplication.ClientId</c> the token was issued for.</summary>
        public const string Audience = OpenIddictConstants.Claims.Audience;

        /// <summary>
        /// The username, which in CAP is the email address. Separate from <see cref="Name"/> because the two
        /// words disagree across the stacks: OIDC's <c>name</c> is the person's full name, ASP.NET
        /// Identity's is the username. Point your handler's NameClaimType at this one.
        /// </summary>
        public const string PreferredUsername = OpenIddictConstants.Claims.PreferredUsername;
    }

    /// <summary>
    /// The JC identity block, released under <see cref="Scopes.CapIdentity"/>. Defined by reference to
    /// <see cref="DefaultClaims"/>, which is what JC's projection reads back, so a rename upstream is a
    /// compile error here rather than a claim that silently stops populating.
    ///
    /// A subset of <see cref="DefaultClaims"/>, and <see cref="All"/> is the whole of it. Deliberately
    /// absent: <c>tenant_id</c>, which CAP does not project; <c>require_password_change</c>, always false by
    /// the time a token is issued; and the lockout claims, which are credential state a client cannot act
    /// on.
    /// </summary>
    public static class UserClaims
    {
        /// <summary>Load-bearing. <c>IUserInfo.IsEnabled</c> defaults to FALSE, so an absent claim reads as
        /// a disabled account and the consuming application locks out its own users.</summary>
        public const string IsEnabled = DefaultClaims.IsEnabled;

        /// <summary>Same trap as <see cref="IsEnabled"/>: absent reads as unconfirmed.</summary>
        public const string EmailConfirmed = DefaultClaims.EmailConfirmed;

        /// <summary>The person's full name.</summary>
        public const string DisplayName = DefaultClaims.DisplayName;

        /// <summary>Absent where the account holds no number.</summary>
        public const string PhoneNumber = DefaultClaims.PhoneNumber;

        /// <summary>Sent only alongside <see cref="PhoneNumber"/>, which it says nothing without.</summary>
        public const string PhoneNumberConfirmed = DefaultClaims.PhoneNumberConfirmed;

        /// <summary>Whether the account holds an authenticator. Enrolment is account-wide, not per application.</summary>
        public const string TwoFactorEnabled = DefaultClaims.TwoFactorEnabled;

        /// <summary>When they last signed in to CAP, not to your application.</summary>
        public const string LastLoginUtc = DefaultClaims.LastLoginUtc;

        /// <summary>When the CAP account was created.</summary>
        public const string RegistrationUtc = DefaultClaims.RegistrationUtc;

        // One list, so what CAP stamps and what CAP gates cannot disagree. Without it a claim added above
        // would fall through the destination switch and ship on the access token to a client that never
        // asked for CapIdentity.

        /// <summary>Every claim this block releases.</summary>
        public static readonly string[] All =
        [
            IsEnabled, EmailConfirmed, DisplayName, PhoneNumber,
            PhoneNumberConfirmed, TwoFactorEnabled, LastLoginUtc, RegistrationUtc
        ];
    }

    /// <summary>
    /// What JC.CAP configures its projection with. Only three of <c>IUserInfo</c>'s fields are read from a
    /// configurable claim type; the rest are the fixed <see cref="DefaultClaims"/> names. The defaults are
    /// the long <c>ClaimTypes.*</c> URIs, so without these three the identifier, email and roles all fall
    /// back to the unknown-user constants against a perfectly good token.
    /// </summary>
    public static class Projection
    {
        /// <summary>Populates <c>IUserInfo.UserId</c>, which keys your application's audit trail.</summary>
        public const string UserIdClaimType = Claims.Subject;

        /// <summary>Populates <c>IUserInfo.Email</c>.</summary>
        public const string EmailClaimType = Claims.Email;

        /// <summary>
        /// Populates <c>IUserInfo.Roles</c>. Set it on the authentication handler as well, or
        /// <c>[Authorize(Roles = ...)]</c> and <c>User.IsInRole</c> refuse a token that carries the role.
        /// </summary>
        public const string RoleClaimType = Claims.Role;

        /// <summary>Not part of the projection options: it reads <c>Identity.Name</c>, so this is the
        /// handler's NameClaimType rather than something the projection can be told.</summary>
        public const string NameClaimType = Claims.PreferredUsername;
    }

    /// <summary>The grants CAP issues to an application signing a user in.</summary>
    public static class GrantTypes
    {
        /// <summary>The sign-in itself, exchanged at the token endpoint for tokens.</summary>
        public const string AuthorizationCode = OpenIddictConstants.GrantTypes.AuthorizationCode;

        /// <summary>Renews a session. CAP re-checks every gate on each refresh.</summary>
        public const string RefreshToken = OpenIddictConstants.GrantTypes.RefreshToken;
    }

    /// <summary>Authorization code with PKCE, and nothing else: no implicit, no hybrid, no password grant.</summary>
    public static class Flow
    {
        /// <summary>The only response type CAP accepts.</summary>
        public const string ResponseType = OpenIddictConstants.ResponseTypes.Code;

        /// <summary>The only challenge method CAP accepts.</summary>
        public const string CodeChallengeMethod = OpenIddictConstants.CodeChallengeMethods.Sha256;

        /// <summary>
        /// <b>Not accepted.</b> Named here only so CAP can remove it from what the server advertises: it
        /// sends the verifier unhashed, which would make requiring PKCE largely decorative.
        /// </summary>
        public const string CodeChallengeMethodPlain = OpenIddictConstants.CodeChallengeMethods.Plain;
    }
}
