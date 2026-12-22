namespace CAP.SSO.Endpoints;

/// <summary>
/// CAP's OIDC endpoints. Prefer the discovery document over these constants: it is what a client is meant
/// to read, and it stays right if an endpoint ever moves.
/// </summary>
public class ProtocolEndpoints
{
    // Under a prefix, on the same host as the account pages. OIDC does not specify these: a client reads
    // them from the discovery document, which is what makes them ours to name.

    /// <summary>The prefix every endpoint below sits under.</summary>
    public const string ConnectPath = "/connect";

    /// <summary>Where a sign-in begins, and where CAP returns an authorization code.</summary>
    public const string AuthorizePath = $"{ConnectPath}/authorize";

    /// <summary>Exchanges a code or a refresh token for tokens, and serves the client-credentials grant.</summary>
    public const string TokenPath = $"{ConnectPath}/token";

    /// <summary>The signed-in user's claims, read live rather than echoed from the token.</summary>
    public const string UserInfoPath = $"{ConnectPath}/userinfo";

    /// <summary>RP-initiated logout. Named for what it does rather than <c>/logout</c>, which is ambiguous.</summary>
    public const string EndSessionPath = $"{ConnectPath}/end-session";

    // Fixed by the spec relative to the issuer origin, so these sit at the root and cannot move under the
    // prefix: a client has to find the discovery document without first discovering it.

    /// <summary>The discovery document. Point your client's authority at the origin holding it.</summary>
    public const string DiscoveryPath = "/.well-known/openid-configuration";

    /// <summary>The signing keys a client validates CAP's tokens against.</summary>
    public const string JwksPath = "/.well-known/jwks";

    /// <summary>Every path the protocol surface serves.</summary>
    public static readonly string[] ConnectPaths =
    [
        AuthorizePath, TokenPath, UserInfoPath, EndSessionPath, DiscoveryPath, JwksPath
    ];
}
