namespace JC.Communication.Email.Models.Options;

/// <summary>
/// Controls retrying emails that failed to send. Both kinds of retry are off by default.
/// </summary>
public class EmailRetryOptions
{
    /// <summary>Whether <c>EmailRetryJob</c> retries failed emails.</summary>
    public bool AutoRetriesEnabled { get; set; }

    /// <summary>Whether a retry can be started through <c>EmailRetryService</c>.</summary>
    public bool InitiateRetryAllowed { get; set; }

    /// <summary>
    /// Whether either kind of retry is on. When true, the body of a failed email is kept so it can be sent again,
    /// even under <see cref="EmailLoggingMode.ExcludeContent"/>.
    /// </summary>
    public bool RetriesEnabled => AutoRetriesEnabled || InitiateRetryAllowed;

    /// <summary>How many attempts may follow the first send before automatic retries stop. Defaults to 3.</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>
    /// How long after the first send automatic retries may continue. Defaults to 24 hours, as links in older
    /// emails may have expired.
    /// </summary>
    public TimeSpan AutoRetryMaxAge { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// How many days the body of an unsent email is kept under <see cref="EmailLoggingMode.ExcludeContent"/>.
    /// Defaults to 7.
    /// </summary>
    public int ContentRetentionDays { get; set; } = 7;
}
