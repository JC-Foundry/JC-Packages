namespace CAP.SSO.Models;

/// <summary>
/// The configuration CAP and a JC.CAP client read from the same place, so neither can hardcode a value the
/// other later moves. The routes live in <see cref="Endpoints.SsoEndpoints"/> and
/// <see cref="Endpoints.ProtocolEndpoints"/>.
/// </summary>
public class CapDictionary
{
    /// <summary>The configuration section CAP's settings live under.</summary>
    public const string ConfigSection = "SSO";

    /// <summary>
    /// The SSO host as an absolute URL, and CAP's OIDC authority — the origin a client points its discovery
    /// lookup at, and the one URL that must never change once an application is talking to CAP.
    /// </summary>
    public const string BaseUrlKey = $"{ConfigSection}:BaseUrl";
}