using System.Text.Json.Serialization;

namespace JC.Github.Models.Responses;

/// <summary>GitHub's response when a GitHub App requests an installation access token.</summary>
internal class InstallationTokenResponse
{
    [JsonPropertyName("token")]
    public required string Token { get; set; }

    [JsonPropertyName("expires_at")]
    public required DateTimeOffset ExpiresAt { get; set; }
}
