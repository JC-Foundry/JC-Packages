using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Flurl.Http;
using JC.Github.Helpers;
using JC.Github.Models.Options;
using JC.Github.Models.Responses;

namespace JC.Github.Services;

/// <summary>
/// Supplies GitHub App installation tokens, cached in memory and renewed shortly before they expire.
/// </summary>
/// <param name="options">Options providing API URL, version, and user agent.</param>
/// <param name="appId">The App ID or client ID, used as the JWT issuer.</param>
/// <param name="installationId">The installation to request tokens for.</param>
/// <param name="privateKey">The App's private key.</param>
internal class GithubAppTokenProvider(GithubOptions options, string appId, string installationId, RSA privateKey)
{
    private static readonly TimeSpan RenewBeforeExpiry = TimeSpan.FromMinutes(5);

    // GitHub rejects a JWT that expires more than 10 minutes ahead, and advises backdating for clock drift.
    private static readonly TimeSpan JwtLifetime = TimeSpan.FromMinutes(9);
    private static readonly TimeSpan JwtBackdate = TimeSpan.FromSeconds(60);

    private static readonly string JwtHeader = Encode("""{"alg":"RS256","typ":"JWT"}""");

    private readonly FlurlClient _client = GitHelper.CreateClient(options);
    private readonly SemaphoreSlim _renewLock = new(1, 1);
    private volatile InstallationTokenResponse? _cached;

    /// <summary>Gets a usable installation token, requesting a new one if needed.</summary>
    public async Task<string> GetTokenAsync()
    {
        if (_cached is { } current && IsUsable(current)) return current.Token;

        await _renewLock.WaitAsync();
        try
        {
            // Another caller may have renewed it while this one waited.
            if (_cached is { } renewed && IsUsable(renewed)) return renewed.Token;

            var response = await _client
                .Request("app", "installations", installationId, "access_tokens")
                .WithOAuthBearerToken(CreateJwt())
                .PostAsync()
                .ReceiveJson<InstallationTokenResponse>();

            _cached = response;
            return response.Token;
        }
        finally
        {
            _renewLock.Release();
        }
    }

    /// <summary>Discards a token GitHub has rejected, unless it has already been replaced.</summary>
    /// <param name="token">The rejected token.</param>
    public async Task InvalidateAsync(string token)
    {
        await _renewLock.WaitAsync();
        try
        {
            if (_cached?.Token == token) _cached = null;
        }
        finally
        {
            _renewLock.Release();
        }
    }

    private static bool IsUsable(InstallationTokenResponse token)
        => DateTimeOffset.UtcNow < token.ExpiresAt - RenewBeforeExpiry;

    private string CreateJwt()
    {
        var now = DateTimeOffset.UtcNow;
        var payload = Encode(JsonSerializer.Serialize(new
        {
            iat = now.Subtract(JwtBackdate).ToUnixTimeSeconds(),
            exp = now.Add(JwtLifetime).ToUnixTimeSeconds(),
            iss = appId
        }));

        var unsigned = $"{JwtHeader}.{payload}";
        var signature = privateKey.SignData(
            Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        return $"{unsigned}.{Base64Url.EncodeToString(signature)}";
    }

    private static string Encode(string value) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(value));
}
