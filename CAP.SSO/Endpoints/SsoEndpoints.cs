namespace CAP.SSO.Endpoints;

/// <summary>
/// CAP's account pages: where a user signs in and manages the account your application signs them in with.
/// Link to them with <see cref="ForApplication"/> so they brand as your application rather than as CAP.
/// </summary>
public class SsoEndpoints
{
    // Also the prefix the identity rule set and the account-type middleware match on, so a route added
    // outside it stops being judged by that set.

    /// <summary>
    /// The SSO account surface. Every route below sits under it, and it is served on the SSO host rather
    /// than your application's own.
    /// </summary>
    public const string SsoUserPath = "/sso/user";

    /// <summary>Where an unauthenticated user signs in.</summary>
    public const string SsoLoginPath = $"{SsoUserPath}/login";

    /// <summary>Ends the CAP session. POST only, so a link cannot sign a visitor out.</summary>
    public const string SsoLogoutPath = $"{SsoUserPath}/logout";

    /// <summary>Self-registration. Served only where the application's registration mode allows it.</summary>
    public const string SsoRegisterPath = $"{SsoUserPath}/register";

    /// <summary>Starts a password reset by emailing a link.</summary>
    public const string SsoForgotPasswordPath = $"{SsoUserPath}/forgot-password";

    /// <summary>
    /// The account home. Lists the applications the signed-in account can reach, and carries the tabs to
    /// profile, security and personal data.
    /// </summary>
    public const string SsoManagePath = $"{SsoUserPath}/manage";

    /// <summary>The account's own details: display name, email and phone.</summary>
    public const string SsoProfilePath = $"{SsoManagePath}/profile";

    // The self-service account pages. Named here rather than only in the identity rule set, because that
    // set both redirects to two of them literally and uses those routes as its loop guard — so a page
    // whose own route drifts from the string would send the user round in circles.

    /// <summary>Password and two-factor.</summary>
    public const string SsoSecurityPath = $"{SsoManagePath}/security";

    /// <summary>Download or delete the personal data CAP holds.</summary>
    public const string SsoPersonalDataPath = $"{SsoManagePath}/personal-data";

    /// <summary>Enrol an authenticator. Where a user is sent when two-factor is required of them.</summary>
    public const string SsoEnableAuthenticatorPath = $"{SsoSecurityPath}/enable-authenticator";

    /// <summary>The one-time codes, shown once after enrolling.</summary>
    public const string SsoRecoveryCodesPath = $"{SsoSecurityPath}/recovery-codes";

    /// <summary>Turn two-factor off. Refused while an application requires it.</summary>
    public const string SsoDisableTwoFactorPath = $"{SsoSecurityPath}/disable-2fa";

    /// <summary>Replace the authenticator, invalidating the old one.</summary>
    public const string SsoResetAuthenticatorPath = $"{SsoSecurityPath}/reset-authenticator";

    /// <summary>
    /// The forced set-password screen, reached while signed in. Distinct from
    /// <see cref="SsoNewPasswordPath"/>, which is the anonymous emailed-link target.
    /// </summary>
    public const string SsoForcedPasswordPath = $"{SsoSecurityPath}/new-password";

    // Emailed link targets. CAP builds them; a consumer never does.

    /// <summary>Confirms an email address from an emailed link.</summary>
    public const string SsoConfirmPath = $"{SsoUserPath}/confirm";

    /// <summary>Where a newly created account sets its first password.</summary>
    public const string SsoNewPasswordPath = $"{SsoUserPath}/new-password";

    /// <summary>Completes a password reset from an emailed link.</summary>
    public const string SsoResetPasswordPath = $"{SsoUserPath}/reset-password";

    /// <summary>Confirms a change of email address at the new address.</summary>
    public const string SsoConfirmEmailChangePath = $"{SsoUserPath}/confirm-email-change";

    // The identity rule set's own destinations.

    /// <summary>Where a refused sign-in lands: no membership, a suspended one, or a disabled account.</summary>
    public const string SsoDeniedPath = $"{SsoUserPath}/denied";

    /// <summary>Shown while an account is locked out after repeated failures.</summary>
    public const string SsoLockoutPath = $"{SsoUserPath}/lockout";

    /// <summary>The branded error page for the SSO surface.</summary>
    public const string SsoErrorPath = $"{SsoUserPath}/error";

    /// <summary>
    /// The query parameter naming where CAP sends a user once it is done with them: after signing in, and
    /// after confirming an address. Named here because CAP reads it and a consuming application writes it.
    ///
    /// The value must be absolute and on an origin the application registered with CAP, which is what CAP
    /// checks it against on arrival. It rides the confirmation email, so it survives the user opening that
    /// later, or on another device. An authorize request does not: it is bound to the browser that started
    /// it and expires in minutes, so it is never what belongs here.
    /// </summary>
    public const string ReturnUrlParameter = "returnUrl";

    /// <summary>
    /// One of the routes above with a client id appended, so the page brands itself as that application
    /// rather than as CAP. This is the form to link to from an application's own site.
    /// </summary>
    public static string ForApplication(string route, string clientId) => $"{route}/{clientId}";
}
