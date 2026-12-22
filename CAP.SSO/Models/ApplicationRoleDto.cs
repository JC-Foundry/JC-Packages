using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace CAP.SSO.Models;

/// <summary>One role in the catalogue an application publishes to CAP.</summary>
public class ApplicationRoleDto
{
    /// <summary>
    /// The identity: what a token carries and your code tests. Compared case-insensitively on publish, but
    /// CAP keeps the casing it was first published with, so treat the stored form as authoritative.
    /// </summary>
    [Required]
    [MaxLength(128)]
    [JsonPropertyName("key")]
    public required string Key { get; set; }

    /// <summary>What an operator sees when assigning the role. Free to change between publishes.</summary>
    [Required]
    [MaxLength(256)]
    [JsonPropertyName("display_name")]
    public required string DisplayName { get; set; }

    /// <summary>Optional note telling an operator what the role grants.</summary>
    [MaxLength(512)]
    [JsonPropertyName("description")]
    public string? Description { get; set; }
}
