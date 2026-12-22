using System.Text.Json.Serialization;

namespace CAP.SSO.Enums;

/// <summary>
/// Why CAP refused an API call, for a client that has to decide what to do about it. A string on the wire,
/// so a value added later is readable rather than a number whose meaning depends on declaration order.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ApiErrorReason>))]
public enum ApiErrorReason
{
    /// <summary>
    /// The token does not carry <c>cap_api</c>. Request that scope in the client's configuration.
    /// </summary>
    [JsonStringEnumMemberName("invalid_scope")]
    InvalidScope,

    /// <summary>
    /// CAP is not currently serving this application. Nothing the client can correct and retrying will not
    /// help; it needs a CAP operator.
    /// </summary>
    [JsonStringEnumMemberName("application_unavailable")]
    ApplicationUnavailable
}