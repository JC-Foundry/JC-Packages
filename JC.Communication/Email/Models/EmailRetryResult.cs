namespace JC.Communication.Email.Models;

/// <summary>
/// The outcome of retrying an email.
/// </summary>
/// <param name="Status">What happened.</param>
/// <param name="SendResult">The send result, or null when nothing was sent.</param>
public sealed record EmailRetryResult(EmailRetryStatus Status, EmailSendResult? SendResult = null)
{
    /// <summary>Whether the email was sent by this retry.</summary>
    public bool Succeeded => Status == EmailRetryStatus.Sent;
}

/// <summary>
/// What happened when an email was retried.
/// </summary>
public enum EmailRetryStatus
{
    /// <summary>The email was sent.</summary>
    Sent,

    /// <summary>The email was tried again and failed.</summary>
    Failed,

    /// <summary>Retries of this kind are turned off, or automatic retries have run out.</summary>
    NotAllowed,

    /// <summary>No email log has this ID.</summary>
    NotFound,

    /// <summary>The email has already been sent.</summary>
    AlreadySent,

    /// <summary>The email is being retried right now.</summary>
    InProgress,

    /// <summary>The body was never stored, or has since been deleted.</summary>
    ContentUnavailable,

    /// <summary>The email had attachments, whose content is never stored.</summary>
    HasAttachments,

    /// <summary>The email fails validation, so would fail every time.</summary>
    Invalid
}
