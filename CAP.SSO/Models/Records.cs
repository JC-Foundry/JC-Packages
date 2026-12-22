using System.Text.Json.Serialization;
using CAP.SSO.Enums;

namespace CAP.SSO.Models;

/// <summary>
/// What a publish did: the 200 body of <see cref="Endpoints.ApiEndpoints.RolesApi.RoleCatalogueSyncPath"/>.
///
/// <see cref="MarkedStale"/> counts roles CAP holds that this publish did not name. They keep their
/// assignments and are flagged for an operator rather than removed, so nobody loses access to a renamed
/// role without someone deciding to take it.
///
/// <see cref="Recased"/> maps a key you published to the form CAP holds, for the keys where the two
/// differ. CAP trims a key and matches it case-insensitively, but keeps the form one was first published
/// with, and every role check downstream is case-sensitive, so the stored form is the one to match on.
/// </summary>
public record CatalogueSync(
    [property: JsonPropertyName("created")]
    int Created,
    [property: JsonPropertyName("updated")]
    int Updated,
    [property: JsonPropertyName("unchanged")]
    int Unchanged,
    [property: JsonPropertyName("marked_stale")]
    int MarkedStale,
    [property: JsonPropertyName("recased")]
    IReadOnlyDictionary<string, string> Recased)
{
    /// <summary>The counts as one line, for a log or a console. Not serialised.</summary>
    [JsonIgnore]
    public string Display => $"Created: {Created}, Updated: {Updated}, Unchanged: {Unchanged}, Marked Stale: {MarkedStale}, Recased: {Recased.Count}";
};

/// <summary>
/// CAP's own error responses under <see cref="Endpoints.ApiEndpoints.SsoApiPathBase"/>. Errors the
/// framework raises keep their standard shapes instead: a bad parameter answers with ProblemDetails, and
/// the protocol endpoints answer with OIDC's.
///
/// <see cref="Error"/> is prose for a human reading a log and must not be matched on;
/// <see cref="Reason"/> is the machine half. It is omitted entirely where there is nothing to say, so a
/// body carrying no reason is a fault rather than a refusal.
/// </summary>
public record ApiError(
    string Error,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ApiErrorReason? Reason = null);