using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace CAP.SSO.Models;

/// <summary>A member of the calling application, as CAP holds them.</summary>
public class ApplicationUserDto
{
    /// <summary>CAP's account id, and the <c>sub</c> claim a token carries. Stable for the life of the account.</summary>
    [Required]
    [MaxLength(255)]
    [JsonPropertyName("user_id")]
    public required string UserId { get; set; }

    /// <summary>The username, which in CAP is the email address.</summary>
    [Required]
    [JsonPropertyName("username")]
    public required string Username { get; set; }

    /// <summary>The account's email address.</summary>
    [Required]
    [JsonPropertyName("email")]
    public required string Email { get; set; }

    /// <summary>Whether the address has been confirmed. An unconfirmed account cannot sign in.</summary>
    [JsonPropertyName("email_confirmed")]
    public bool EmailConfirmed { get; set; }

    /// <summary>The person's full name. Null where they have not set one.</summary>
    [JsonPropertyName("display_name")]
    public string? DisplayName { get; set; }

    /// <summary>Null where none is held.</summary>
    [JsonPropertyName("phone_number")]
    public string? PhoneNumber { get; set; }

    /// <summary>Meaningless without <see cref="PhoneNumber"/>, which CAP sends only together.</summary>
    [JsonPropertyName("phone_number_confirmed")]
    public bool PhoneNumberConfirmed { get; set; }

    /// <summary>When they last signed in to CAP, not to your application. Null if they never have.</summary>
    [JsonPropertyName("last_login_utc")]
    public DateTime? LastLoginUtc { get; set; }

    /// <summary>When the account was created.</summary>
    [JsonPropertyName("registration_utc")]
    public DateTime? RegistrationUtc { get; set; }

    /// <summary>The account as a whole. Their membership of your application is a separate switch.</summary>
    [JsonPropertyName("is_enabled")]
    public bool IsEnabled { get; set; }

    /// <summary>Enrolment is account-wide, so this is true once they hold an authenticator at all.</summary>
    [JsonPropertyName("two_factor_enabled")]
    public bool TwoFactorEnabled { get; set; }

    /// <summary>
    /// The role keys they hold in your application and no other, matching what a token carries. Empty
    /// where they hold none.
    /// </summary>
    [JsonPropertyName("roles")]
    public string[] Roles { get; set; } = [];
}
