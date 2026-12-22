using System.Text.Json.Serialization;
using CAP.SSO.Enums;

namespace CAP.SSO.Models;

/// <summary>
/// How CAP is configured for the calling application: the body of
/// <see cref="Endpoints.ApiEndpoints.ApplicationApi.InfoPath"/>.
/// </summary>
public class ApplicationInfoDto
{
    /// <summary>Echoed back, so a client can confirm which application its credentials resolved to.</summary>
    [JsonPropertyName("client_id")]
    public required string ClientId { get; set; }

    /// <summary>The name a CAP operator gave this application.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    /// <summary>
    /// How an account comes into being. Offer a registration link only on
    /// <see cref="UserRegistration.Standard_Registration"/>; CAP refuses self-registration otherwise.
    /// </summary>
    [JsonPropertyName("registration")]
    public UserRegistration Registration { get; set; }

    /// <summary>Whether CAP requires a second factor of this application's users.</summary>
    [JsonPropertyName("enforce_two_factor")]
    public bool EnforceTwoFactor { get; set; }
}
