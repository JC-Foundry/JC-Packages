using System.Text.Json.Serialization;

namespace CAP.SSO.Enums;

// Persisted as int on SsoApplication, so values must keep their order. The names below are the wire form
// and are free to differ from them.
/// <summary>How an account for an SSO application comes into being.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UserRegistration>))]
public enum UserRegistration
{
    /// <summary>User is created by CAP operator and send confirmation/password reset email to complete account setup.</summary>
    [JsonStringEnumMemberName("cap_created")]
    CAP_Created,

    /// <summary>User is invited to register an account. Upon registration, account is disabled until CAP operator enables them.</summary>
    [JsonStringEnumMemberName("cap_invite")]
    CAP_Invite,

    /// <summary>Any user can register an account and be automatically granted access to the SSO application.</summary>
    [JsonStringEnumMemberName("standard_registration")]
    Standard_Registration
}