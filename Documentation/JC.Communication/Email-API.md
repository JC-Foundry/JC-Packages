# JC.Communication: Email — API reference

Complete reference for all public types in the email module. See [Email setup](Email-Setup.md) for registration and [Email guide](Email-Guide.md) for usage examples.

> **Note:** Registration extensions (`IServiceCollection`, `IServiceProvider`, `IApplicationBuilder`) and options classes (`EmailOptions`, `MicrosoftOptions`, `SmtpRelayOptions`) are documented in [Email setup](Email-Setup.md), not here.

---

# Models

## EmailLog

**Namespace:** `JC.Communication.Logging.Models.Email`

**Extends:** `LogModel`

Persisted log entry for an outbound email. Contains sender and subject metadata with navigation properties to recipients, content, and send results. Immutable once created — only creation and hard deletion are permitted.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Id` | `string` | `Guid.NewGuid().ToString()` | get; private set; | Unique identifier for the email log entry. |
| `FromAddress` | `string` | — | get; set; | The sender's email address. Required. Max length 256. |
| `Subject` | `string` | — | get; set; | The email subject line. Required. Max length 1024. |
| `EmailRecipientLogs` | `ICollection<EmailRecipientLog>` | — | get; set; | Navigation property to the recipients associated with this email. |
| `EmailContentLog` | `EmailContentLog?` | — | get; set; | Navigation property to the email body content log. Only populated when `FullLog` is used. |
| `EmailSentLogs` | `ICollection<EmailSentLog>` | — | get; set; | Navigation property to the send attempt results. |

Inherits `CreatedById` and `CreatedUtc` from `BaseCreateModel` via `LogModel`.

---

## EmailRecipientLog

**Namespace:** `JC.Communication.Logging.Models.Email`

**Extends:** `LogModel`

Persisted log entry for an email recipient, categorised by `RecipientLogType`. Immutable once created.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Id` | `string` | `Guid.NewGuid().ToString()` | get; private set; | Unique identifier for the recipient log entry. |
| `EmailLogId` | `string` | — | get; set; | Foreign key to the parent `EmailLog`. |
| `EmailLog` | `EmailLog` | — | get; set; | Navigation property to the parent email log entry. |
| `Address` | `string` | — | get; set; | The recipient's email address. Required. Max length 256. |
| `DisplayName` | `string?` | — | get; set; | The recipient's display name, if provided. |
| `RecipientLogType` | `RecipientLogType` | `To` | get; set; | The type of recipient (To, CC, or BCC). Required. |

### Constructors

#### EmailRecipientLog()

Parameterless constructor for EF Core.

#### EmailRecipientLog(EmailRecipient recipient)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `recipient` | `EmailRecipient` | — | The email recipient to log. |

Sets `Address` and `DisplayName` from the recipient.

#### EmailRecipientLog(string emailLogId, EmailRecipient recipient)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `emailLogId` | `string` | — | The parent email log ID. |
| `recipient` | `EmailRecipient` | — | The email recipient to log. |

Sets `EmailLogId`, `Address`, and `DisplayName`.

#### EmailRecipientLog(EmailRecipient recipient, RecipientLogType logType)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `recipient` | `EmailRecipient` | — | The email recipient to log. |
| `logType` | `RecipientLogType` | — | The recipient type (To, CC, or BCC). |

Sets `Address`, `DisplayName`, and `RecipientLogType`.

#### EmailRecipientLog(string emailLogId, EmailRecipient recipient, RecipientLogType logType)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `emailLogId` | `string` | — | The parent email log ID. |
| `recipient` | `EmailRecipient` | — | The email recipient to log. |
| `logType` | `RecipientLogType` | — | The recipient type (To, CC, or BCC). |

Sets `EmailLogId`, `Address`, `DisplayName`, and `RecipientLogType`.

---

## EmailContentLog

**Namespace:** `JC.Communication.Logging.Models.Email`

**Extends:** `LogModel`

Persisted log entry for email body content. Only created when `FullLog` is used, or while a failed email can still be retried. One-to-one relationship with `EmailLog`. Immutable once created.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Id` | `string` | `Guid.NewGuid().ToString()` | get; private set; | Unique identifier for the content log entry. |
| `EmailLogId` | `string` | — | get; set; | Foreign key to the parent `EmailLog`. |
| `EmailLog` | `EmailLog` | — | get; set; | Navigation property to the parent email log entry. |
| `PlainBody` | `string` | — | get; set; | The plain text body of the email. Required. |
| `HtmlBodyRaw` | `string?` | — | get; set; | The raw HTML body. `null` if the HTML body was identical to the plain body. |
| `HtmlBody` | `string` | — | get (not mapped) | Resolved HTML body. Returns `HtmlBodyRaw` if set, otherwise falls back to `PlainBody`. Not persisted to the database. |

---

## EmailAttachmentLog

**Namespace:** `JC.Communication.Logging.Models.Email`

**Extends:** `LogModel`

Persisted log entry describing a file attached to an outbound email. Many-to-one relationship with `EmailLog` — one row per attachment.

Records metadata only. **Attachment content is never persisted**, under any `EmailLoggingMode`. Because the row carries no content, these entries are written under `ExcludeContent` as well as `FullLog`, unlike `EmailContentLog`.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Id` | `string` | `Guid.NewGuid().ToString()` | get; private set; | Unique identifier for the attachment log entry. |
| `EmailLogId` | `string` | — | get; set; | Foreign key to the parent `EmailLog`. Indexed, non-unique. |
| `EmailLog` | `EmailLog` | — | get; set; | Navigation property to the parent email log entry. |
| `FileName` | `string` | — | get; set; | The file name the attachment was sent under. Required, max length 512. |
| `ContentType` | `string` | — | get; set; | The resolved MIME type the attachment was sent as. Required, max length 256. |
| `SizeBytes` | `long` | — | get; set; | Size in bytes, before transfer encoding was applied. |

---

## EmailSentLog

**Namespace:** `JC.Communication.Logging.Models.Email`

**Extends:** `LogModel`

Persisted log entry for an email send attempt result. Linked to an `EmailLog`. Multiple entries per email log support retry scenarios. Immutable once created.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Id` | `string` | `Guid.NewGuid().ToString()` | get; private set; | Unique identifier for the send result log entry. |
| `EmailLogId` | `string` | — | get; set; | Foreign key to the parent `EmailLog`. |
| `EmailLog` | `EmailLog` | — | get; set; | Navigation property to the parent email log entry. |
| `Succeeded` | `bool` | — | get; set; | Whether the send attempt succeeded. |
| `Provider` | `EmailProvider` | — | get; set; | The email provider that handled the send attempt. Required. |
| `SentAtUtc` | `DateTime` | — | get; set; | UTC timestamp of the send attempt. Required. |
| `ServerResponse` | `string?` | — | get; set; | The SMTP server response string on success. `null` on failure or if not available. |
| `ErrorMessage` | `string?` | — | get; set; | The error message if the send failed. `null` on success. |

### Constructors

#### EmailSentLog()

Parameterless constructor for EF Core.

#### EmailSentLog(EmailSendResult result)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `result` | `EmailSendResult` | — | The send result to log. |

Copies `Succeeded`, `Provider`, `SentAtUtc`, `ServerResponse`, and `ErrorMessage` from the result.

#### EmailSentLog(string emailLogId, EmailSendResult result)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `emailLogId` | `string` | — | The parent email log ID. |
| `result` | `EmailSendResult` | — | The send result to log. |

Sets `EmailLogId` and copies all properties from the result.

---

## EmailMessage

**Namespace:** `JC.Communication.Email.Models`

Represents a single outbound email message with sender, recipients, subject, and body content. Sealed class — cannot be inherited.

### Constants

| Constant | Type | Value | Description |
|----------|------|-------|-------------|
| `NoSubject` | `string` | `"NO SUBJECT"` | Default subject used when no subject is provided or the subject is empty. |

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `FromAddress` | `string` | — | get | The sender's email address. |
| `ToAddresses` | `List<EmailRecipient>` | — | get | The primary recipients. Must contain at least one recipient. |
| `CcAddresses` | `List<EmailRecipient>` | `[]` | get | Carbon copy recipients. |
| `BccAddresses` | `List<EmailRecipient>` | `[]` | get | Blind carbon copy recipients. |
| `Subject` | `string` | — | get | The email subject line. Defaults to `NoSubject` if the provided subject is null or empty. |
| `PlainBody` | `string` | — | get | The plain text body of the email. |
| `HtmlBody` | `string` | — | get | The HTML body. Defaults to `PlainBody` if not explicitly provided or if the provided value is null or empty. |
| `Attachments` | `IReadOnlyList<EmailAttachment>` | `[]` | get | The files attached to the email. Populated via `WithAttachment` and `WithAttachments`. |

### Constructors

#### EmailMessage(string from, string plainBody, string? subject = null, params IEnumerable\<EmailRecipient\> toAddresses)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `from` | `string` | — | The sender's email address. |
| `plainBody` | `string` | — | The plain text body. Also used as the HTML body. |
| `subject` | `string?` | `null` | The subject line. Defaults to `NoSubject` if null or empty. |
| `toAddresses` | `params IEnumerable<EmailRecipient>` | — | One or more recipients. |

Creates an email message with a plain text body. `HtmlBody` is set to the same value as `PlainBody`. Throws `ArgumentException` if no recipients are provided.

#### EmailMessage(string from, string htmlBody, string plainBody, string? subject = null, params IEnumerable\<EmailRecipient\> toAddresses)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `from` | `string` | — | The sender's email address. |
| `htmlBody` | `string` | — | The HTML body content. Falls back to `plainBody` if null or empty. |
| `plainBody` | `string` | — | The plain text body content. |
| `subject` | `string?` | `null` | The subject line. Defaults to `NoSubject` if null or empty. |
| `toAddresses` | `params IEnumerable<EmailRecipient>` | — | One or more recipients. |

Creates an email message with separate HTML and plain text bodies. Chains to the plain-body constructor, then sets `HtmlBody` to `htmlBody` if it is not null or empty, otherwise keeps `PlainBody`. Throws `ArgumentException` if no recipients are provided.

#### EmailMessage(string from, string htmlBody, string plainBody, string subject, IEnumerable\<EmailRecipient\> toAddresses, IEnumerable\<EmailRecipient\> ccAddresses, IEnumerable\<EmailRecipient\> bccAddresses)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `from` | `string` | — | The sender's email address. |
| `htmlBody` | `string` | — | The HTML body content. Falls back to `plainBody` if null or empty. |
| `plainBody` | `string` | — | The plain text body content. |
| `subject` | `string` | — | The subject line. |
| `toAddresses` | `IEnumerable<EmailRecipient>` | — | The primary recipients. |
| `ccAddresses` | `IEnumerable<EmailRecipient>` | — | Carbon copy recipients. |
| `bccAddresses` | `IEnumerable<EmailRecipient>` | — | Blind carbon copy recipients. |

Creates an email message with separate HTML and plain text bodies, including CC and BCC recipients. Chains to the two-body constructor, then populates `CcAddresses` and `BccAddresses`. Throws `ArgumentException` if no primary recipients are provided.

### Methods

#### WithAttachment(EmailAttachment attachment)

**Returns:** `EmailMessage`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `attachment` | `EmailAttachment` | — | The attachment to add. |

Appends the attachment and returns the same message instance, so calls can be chained.

#### WithAttachment(string fileName, byte[] content, string? contentType = null)

**Returns:** `EmailMessage`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `fileName` | `string` | — | The file name shown to the recipient, including its extension. |
| `content` | `byte[]` | — | The raw file content. |
| `contentType` | `string?` | `null` | MIME type. Inferred from `fileName` when omitted. |

Constructs an `EmailAttachment` from the arguments and appends it. Returns the same message instance.

#### WithAttachments(IEnumerable\<EmailAttachment\> attachments)

**Returns:** `EmailMessage`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `attachments` | `IEnumerable<EmailAttachment>` | — | The attachments to add. |

Appends all supplied attachments and returns the same message instance.

#### ValidateEmailMessage(long maxTotalAttachmentBytes = 0)

**Returns:** `string?`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `maxTotalAttachmentBytes` | `long` | `0` | Combined attachment size allowed, in bytes. Zero or negative disables the check. The built-in providers pass `EmailOptions.MaxTotalAttachmentBytes`. |

Validates the email message and returns all errors as a newline-separated string, or `null` if the message is valid. Checks are performed in order:

1. `FromAddress` is required — must not be empty or whitespace.
2. `FromAddress` must contain `@`.
3. `PlainBody` is required — must not be empty or whitespace.
4. All recipient addresses (To, CC, BCC) must not be empty/whitespace and must contain `@`. Invalid addresses are listed in the error.
5. Duplicate addresses across To, CC, and BCC are detected using case-insensitive comparison. Duplicates are listed in the error.
6. Each attachment must have a non-blank file name, non-empty content, and a file name free of `/`, `\` and `..`.
7. The combined attachment size must not exceed `maxTotalAttachmentBytes`, when that is greater than zero.

All errors are collected and returned together. Catches `NullReferenceException` internally as a safety net for null address collections.

#### ToSafeLog()

**Returns:** `(EmailLog Log, List<EmailRecipientLog> Recipients)`

Creates log entities excluding email body content. Builds an `EmailLog` with `FromAddress` and `Subject`, and an `EmailRecipientLog` for each recipient in To, CC, and BCC with the appropriate `RecipientLogType`.

#### ToFullLog()

**Returns:** `(EmailLog Log, List<EmailRecipientLog> Recipients, EmailContentLog ContentLog)`

Creates log entities including email body content. Extends `ToSafeLog` with an `EmailContentLog` containing the plain body. The HTML body (`HtmlBodyRaw`) is only stored when it differs from the plain body — if they are equal, `HtmlBodyRaw` is set to `null`.

#### ToAttachmentLogs(string emailLogId)

**Returns:** `List<EmailAttachmentLog>`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `emailLogId` | `string` | — | Identifier of the `EmailLog` these attachments belong to. |

Creates one `EmailAttachmentLog` per attachment, carrying the file name, `ResolvedContentType` and `SizeBytes`. Returns an empty list when the message has no attachments. Metadata only — attachment content is never included, so this is safe to call under any `EmailLoggingMode`.

This is a separate call rather than an addition to the `ToSafeLog`/`ToFullLog` tuples, which keeps those signatures unchanged for existing callers.

---

## EmailAttachment

**Namespace:** `JC.Communication.Email.Models`

Sealed record. A single file attached to an outbound email.

Content is held in memory as `byte[]` and owned by the `EmailMessage`, so it stays valid across validation, sending and logging. There is no stream or file-path variant — read the bytes and pass them in.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `FileName` | `string` | — | get; init; | The file name shown to the recipient, including its extension. |
| `Content` | `byte[]` | — | get; init; | The raw file content. |
| `ContentType` | `string?` | `null` | get; init; | Explicit MIME type. When null, the type is inferred from `FileName`. |
| `SizeBytes` | `long` | — | get | `Content.LongLength`. The size before transfer encoding is applied. |
| `ResolvedContentType` | `string` | — | get | `ContentType` when supplied, otherwise the type inferred from `FileName` via MimeKit, falling back to `application/octet-stream` for unrecognised extensions. |

### Constructors

#### EmailAttachment(string FileName, byte[] Content, string? ContentType = null)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `FileName` | `string` | — | The file name shown to the recipient, including its extension. |
| `Content` | `byte[]` | — | The raw file content. |
| `ContentType` | `string?` | `null` | Optional MIME type. Inferred from `FileName` when omitted. |

---

## EmailRecipient

**Namespace:** `JC.Communication.Email.Models`

Record representing an email recipient with an address and optional display name.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Address` | `string` | — | get; init | The recipient's email address. |
| `DisplayName` | `string?` | `null` | get; init | Optional display name. When set, the email is rendered as `"DisplayName" <Address>`. When `null`, the address is used as the display name. |

---

## EmailSendResult

**Namespace:** `JC.Communication.Email.Models`

Represents the result of an email send attempt.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Succeeded` | `bool` | `true` | get | Whether the email was sent successfully. |
| `Provider` | `EmailProvider` | — | get | The email provider that handled the send attempt. |
| `SentAtUtc` | `DateTime` | `DateTime.UtcNow` | get | UTC timestamp of the send attempt. |
| `ServerResponse` | `string?` | `null` | get | The SMTP server response string on success. `null` on failure or for the console provider. |
| `ErrorMessage` | `string?` | `null` | get | The error description on failure. `null` on success. |

### Constructors

#### EmailSendResult(EmailProvider provider, string? messageId = null)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `provider` | `EmailProvider` | — | The provider that handled the send. |
| `messageId` | `string?` | `null` | Optional SMTP server response string. Stored as `ServerResponse`. |

Creates a successful send result. `SentAtUtc` defaults to `DateTime.UtcNow`.

#### EmailSendResult(DateTime sentAtUtc, EmailProvider provider, string? messageId = null)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `sentAtUtc` | `DateTime` | — | The UTC timestamp of the send. |
| `provider` | `EmailProvider` | — | The provider that handled the send. |
| `messageId` | `string?` | `null` | Optional SMTP server response string. Stored as `ServerResponse`. |

Creates a successful send result with an explicit timestamp.

#### EmailSendResult(string errorMsg, EmailProvider provider, string? messageId = null)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `errorMsg` | `string` | — | The error message describing the failure. |
| `provider` | `EmailProvider` | — | The provider that handled the attempt. |
| `messageId` | `string?` | `null` | Optional SMTP server response string. Stored as `ServerResponse`. |

Creates a failed send result. Sets `Succeeded` to `false` and `ErrorMessage` to `errorMsg`. `SentAtUtc` defaults to `DateTime.UtcNow`.

#### EmailSendResult(string errorMsg, DateTime sentAtUtc, EmailProvider provider, string? messageId = null)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `errorMsg` | `string` | — | The error message describing the failure. |
| `sentAtUtc` | `DateTime` | — | The UTC timestamp of the send attempt. |
| `provider` | `EmailProvider` | — | The provider that handled the attempt. |
| `messageId` | `string?` | `null` | Optional SMTP server response string. Stored as `ServerResponse`. |

Creates a failed send result with an explicit timestamp. Sets `Succeeded` to `false` and `ErrorMessage` to `errorMsg`.

---

## EmailRetryResult

**Namespace:** `JC.Communication.Email.Models`

Sealed record describing the outcome of retrying an email.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `Status` | `EmailRetryStatus` | — | get; init; | What happened. |
| `SendResult` | `EmailSendResult?` | `null` | get; init; | The send result, or `null` when nothing was sent. |
| `Succeeded` | `bool` | — | get | Whether the email was sent by this retry. |

### Constructors

#### EmailRetryResult(EmailRetryStatus Status, EmailSendResult? SendResult = null)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `Status` | `EmailRetryStatus` | — | What happened. |
| `SendResult` | `EmailSendResult?` | `null` | The send result, when an attempt was made. |

---

## EmailBranding

**Namespace:** `JC.Communication.Email.Models`

Brand name and colour palette for the email body builder. Consumed by `EmailBodyBuilder` and `AccountEmail` to render the branded HTML shell. Configured application-wide via `EmailOptions.DefaultBranding` and resolved at runtime through `DefaultEmailBranding`.

### Properties

| Property | Type | Default | Access | Description |
|----------|------|---------|--------|-------------|
| `BrandName` | `string` | — | get; set; | The brand/application name shown in the header bar and the first line of the plain-text body. Trimmed by the constructor. |
| `BrandStart` | `string` | `"#0d6efd"` | get; set; | Gradient start colour for the header bar and CTA buttons. |
| `BrandEnd` | `string` | `"#0dcaf0"` | get; set; | Gradient end colour for the header bar and CTA buttons. |
| `HeaderCaption` | `string` | `"#eaf6f9"` | get; set; | Colour of the caption text shown under the brand name. |
| `PageBg` | `string` | `"#f0f2f5"` | get; set; | Outer page background colour. |
| `CardBg` | `string` | `"#ffffff"` | get; set; | Email card background colour. |
| `TextColour` | `string` | `"#1f2933"` | get; set; | Main body text colour. |
| `SubtleColour` | `string` | `"#52606d"` | get; set; | Colour for emphasis paragraphs and quote text. |
| `MutedColour` | `string` | `"#7b8794"` | get; set; | Colour for footer, reference, and fallback-link text. |
| `RuleColour` | `string` | `"#d9dee3"` | get; set; | Divider line colour. |
| `QuoteBg` | `string` | `"#f5f7fa"` | get; set; | Blockquote background colour. |
| `QuoteBorder` | `string` | `"#c8d0d8"` | get; set; | Blockquote left-border colour. |
| `PlainRule` | `string` | `"----------------------------------------"` | get; set; | Divider and quote fence used in the plain-text body. |

### Constructors

#### EmailBranding(string brandName)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `brandName` | `string` | — | The brand/application name. Trimmed and assigned to `BrandName`. |

Creates a branding instance with the given name and the default palette. Override individual palette colours via object initialiser.

#### EmailBranding(EmailBranding branding)

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `branding` | `EmailBranding` | — | The instance to copy. |

Copy constructor. Copies `BrandName` and every palette property from `branding` into a new instance.

---

# Enums

## EmailProvider

**Namespace:** `JC.Communication.Email.Models`

Enum determining which email provider implementation is used.

| Member | Value | Description |
|--------|-------|-------------|
| `Console` | `-1` | Outputs email content to the application logger. Intended for development and testing. Always outputs the email body regardless of the logging mode. |
| `Microsoft` | `0` | Sends email via Microsoft 365 / Exchange Online using OAuth2 (MSAL) SMTP relay. The from address must correspond to a mailbox the Azure AD app has "Send As" permission for. |
| `SmtpRelay` | `1` | Sends email via a third-party SMTP relay using username/password or API key authentication. |
| `DirectSmtp` | `2` | Sends email directly via SMTP without authentication. |

---

## EmailLoggingMode

**Namespace:** `JC.Communication.Email.Models.Options`

Enum controlling how email send attempts are logged to the database.

| Member | Value | Description |
|--------|-------|-------------|
| `None` | `0` | No logging. Email send attempts are not persisted. Required when using the non-generic `AddEmail` overload. |
| `ExcludeContent` | `1` | Logs metadata only — sender, recipients, subject, and send result. Does not store email body content, except for failed emails while retries are on. |
| `FullLog` | `2` | Logs all email data including body content. |

---

## EmailRetryStatus

**Namespace:** `JC.Communication.Email.Models`

Enum describing what happened when an email was retried.

| Member | Value | Description |
|--------|-------|-------------|
| `Sent` | `0` | The email was sent. |
| `Failed` | `1` | The email was tried again and failed. |
| `NotAllowed` | `2` | Retries of this kind are turned off, or automatic retries have run out. |
| `NotFound` | `3` | No email log has this ID. |
| `AlreadySent` | `4` | The email has already been sent. |
| `InProgress` | `5` | The email is being retried right now. |
| `ContentUnavailable` | `6` | The body was never stored, or has since been deleted. |
| `HasAttachments` | `7` | The email had attachments, whose content is never stored. |
| `Invalid` | `8` | The email fails validation, so would fail every time. |

---

## RecipientLogType

**Namespace:** `JC.Communication.Logging.Models.Email`

Enum indicating the type of email recipient for logging purposes.

| Member | Value | Description |
|--------|-------|-------------|
| `To` | `0` | A primary (To) recipient. |
| `Cc` | `1` | A carbon copy (CC) recipient. |
| `Bcc` | `2` | A blind carbon copy (BCC) recipient. |

---

# Services

## IEmailService

**Namespace:** `JC.Communication.Email.Services`

Provides email sending capabilities. Inject via `IEmailService`. The concrete implementation is determined by the configured `EmailProvider` at registration.

### Methods

#### SendAsync(IEnumerable\<EmailRecipient\> recipients, string subject, string plainBody, string? htmlBody = null, IEnumerable\<EmailRecipient\>? ccRecipients = null, IEnumerable\<EmailRecipient\>? bccRecipients = null, IEnumerable\<EmailAttachment\>? attachments = null)

**Returns:** `Task<EmailSendResult>`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `recipients` | `IEnumerable<EmailRecipient>` | — | The primary recipients of the email. |
| `subject` | `string` | — | The email subject line. |
| `plainBody` | `string` | — | The plain text body. |
| `htmlBody` | `string?` | `null` | Optional HTML body. When `null`, the HTML body defaults to `plainBody` via the `EmailMessage` constructor. |
| `ccRecipients` | `IEnumerable<EmailRecipient>?` | `null` | Optional carbon copy recipients. |
| `bccRecipients` | `IEnumerable<EmailRecipient>?` | `null` | Optional blind carbon copy recipients. |
| `attachments` | `IEnumerable<EmailAttachment>?` | `null` | Optional files to attach to the email. |

Sends an email using the default from address read from `Communication:Email:DefaultFromAddress` configuration. Constructs an `EmailMessage` internally, applies any attachments, and delegates to the `SendAsync(EmailMessage, CancellationToken)` overload. Throws `InvalidOperationException` if the default from address is not configured.

---

#### SendAsync(EmailMessage message, CancellationToken cancellationToken = default)

**Returns:** `Task<EmailSendResult>`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `message` | `EmailMessage` | — | The fully constructed email message to send. |
| `cancellationToken` | `CancellationToken` | `default` | Optional cancellation token. |

Validates the message via `EmailMessage.ValidateEmailMessage(EmailOptions.MaxTotalAttachmentBytes)` before attempting to send. If validation fails, returns a failed `EmailSendResult` with the validation errors as the error message and logs the attempt. If validation passes, sends the email via the configured provider and logs the result. Both successful and failed attempts are logged.

Attachments are added to the MIME body by the shared message builder, so all three SMTP providers carry them. The `Console` provider never builds a MIME message and therefore cannot deliver attachments — it logs their names, types and sizes instead.

---

## EmailLogService

**Namespace:** `JC.Communication.Logging.Services`

Handles persistence of email send attempts to the database. Inject via `EmailLogService`. Respects the configured `EmailLoggingMode`.

### Methods

#### LogAsync(EmailMessage message, EmailSendResult result, CancellationToken cancellationToken = default)

**Returns:** `Task`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `message` | `EmailMessage` | — | The email message that was sent or attempted. |
| `result` | `EmailSendResult` | — | The result of the send attempt. |
| `cancellationToken` | `CancellationToken` | `default` | Optional cancellation token. |

Persists an email send attempt to the database within a transaction. Returns immediately without persisting if `EmailLoggingMode` is `None`, or if the message is a retry, which `EmailRetryService` records against the original log.

When `ExcludeContent` is configured, creates an `EmailLog` (via `EmailMessage.ToSafeLog`), associated `EmailRecipientLog` entries, and an `EmailSentLog`. When `FullLog` is configured, additionally creates an `EmailContentLog` (via `EmailMessage.ToFullLog`). `ExcludeContent` does the same for a failed email when retries are on, unless it has attachments or fails validation.

Under both modes, one `EmailAttachmentLog` per attachment is created via `EmailMessage.ToAttachmentLogs`. These hold metadata only, so they are not gated behind `FullLog` the way body content is.

All entities are added with `saveNow: false` and saved in a single `SaveChangesAsync` call within a transaction. If the transaction fails, the error is logged to the application logger and the transaction is rolled back. The exception is not thrown — a failed log write does not affect the email send result.

---

## EmailRetryService

**Namespace:** `JC.Communication.Email.Services`

Retries emails that failed to send, using whichever `IEmailService` is registered. Inject via `EmailRetryService`. Each attempt adds an `EmailSentLog` to the original `EmailLog`.

### Methods

#### RetryAsync(string emailLogId, CancellationToken cancellationToken = default)

**Returns:** `Task<EmailRetryResult>`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `emailLogId` | `string` | — | The ID of the `EmailLog` to retry. |
| `cancellationToken` | `CancellationToken` | `default` | Optional cancellation token. |

Retries a failed email from the application's own database. Returns `NotAllowed` unless `EmailRetryOptions.InitiateRetryAllowed` is on. Ignores `MaxRetries` and `AutoRetryMaxAge`. Under `ExcludeContent`, a successful retry deletes the stored body.

If the result cannot be saved, the error is logged and the send result is still returned.

---

#### RetryAsync\<TContext\>(string emailLogId, CancellationToken cancellationToken = default)

**Returns:** `Task<EmailRetryResult>`

**Constraint:** `TContext : DbContext`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `emailLogId` | `string` | — | The ID of the `EmailLog` to retry. |
| `cancellationToken` | `CancellationToken` | `default` | Optional cancellation token. |

As above, for an email logged in another application's database. Sends with this application's provider, and leaves the stored body for the owning application to delete.

---

# Helpers

## EmailBodyBuilder

**Namespace:** `JC.Communication.Email.Helpers`

Builds matching plain-text and HTML email bodies from one set of section calls. Sections are declared once and rendered to both formats, so the two never drift. The HTML is wrapped in a branded, table-based, inline-styled shell for maximum email-client compatibility. All caller text is HTML-encoded internally, so call sites cannot leak unescaped input. Instances are created via the static `Create` factory methods, not a public constructor.

### Methods

#### Create(EmailBranding brandingStyle, string? caption = null)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `brandingStyle` | `EmailBranding` | — | The brand name and colour palette applied to the rendered shell. |
| `caption` | `string?` | `null` | Optional per-email subtitle shown under the brand name in the header. |

Static factory. Creates a builder using the supplied branding.

#### Create(string brandName, string? caption = null)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `brandName` | `string` | — | The brand name. A new `EmailBranding` with the default palette is used. |
| `caption` | `string?` | `null` | Optional per-email subtitle shown under the brand name in the header. |

Static factory. Creates a builder with a new `EmailBranding(brandName)` and the default palette.

#### Paragraph(string text, bool emphasis = false)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `text` | `string` | — | Paragraph text. Blank lines split into separate paragraphs; single newlines become line breaks. |
| `emphasis` | `bool` | `false` | When `true`, renders as a bold, muted label. |

Appends a body paragraph to both bodies. Returns the builder for chaining.

#### Quote(string text)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `text` | `string` | — | The quoted text. |

Appends a quoted block — a styled `<blockquote>` in HTML, a dash-fenced block in plain text.

#### Button(string text, string url)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `text` | `string` | — | The button label. |
| `url` | `string` | — | The link target. |

Appends a call-to-action button — a gradient button with a plain-text fallback link beneath in HTML, and `text: url` in plain text.

#### Divider()

**Returns:** `EmailBodyBuilder`

Appends a horizontal rule — an `<hr>` in HTML, a dashed line in plain text.

#### SignOff(string text)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `text` | `string` | — | The closing line. |

Appends a spaced closing line.

#### Reference(string code)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `code` | `string` | — | The reference code. |

Appends a short, muted reference line rendered as `Reference: {code}`.

#### Footer(string text)

**Returns:** `EmailBodyBuilder`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `text` | `string` | — | The footer note. |

Appends a small, muted footer note.

#### Build()

**Returns:** `(string Html, string Plain)`

Renders the accumulated sections into matching HTML and plain-text bodies. The HTML is wrapped in the branded shell (a gradient header with the brand name and optional caption, then the body); the plain text is led by the brand name and optional caption. The return order — `Html` then `Plain` — matches the `EmailMessage(from, htmlBody, plainBody, ...)` constructor argument order.

---

## AccountEmail

**Namespace:** `JC.Communication.Email.Helpers`

Static helper providing ready-made plain and HTML bodies for the ASP.NET Identity account flows, composed via `EmailBodyBuilder` so each shares the branded shell. Every method returns `(string Html, string Plain)` and has two overloads: one taking an `EmailBranding`, and one taking a brand-name string that uses the default palette.

### Methods

#### ConfirmAccount(EmailBranding branding, string callbackUrl)
#### ConfirmAccount(string brandName, string callbackUrl)

**Returns:** `(string Html, string Plain)`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `branding` / `brandName` | `EmailBranding` / `string` | — | Branding for the rendered shell, or a brand name that uses the default palette. |
| `callbackUrl` | `string` | — | The Identity-generated confirmation link. |

Builds the account email-confirmation body (caption "Confirm your account") with a confirmation button and footer.

#### ResetPassword(EmailBranding branding, string callbackUrl)
#### ResetPassword(string brandName, string callbackUrl)

**Returns:** `(string Html, string Plain)`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `branding` / `brandName` | `EmailBranding` / `string` | — | Branding for the rendered shell, or a brand name that uses the default palette. |
| `callbackUrl` | `string` | — | The Identity-generated password-reset link. |

Builds the password-reset body (caption "Reset your password") with a reset button and footer.

#### ConfirmEmailChange(EmailBranding branding, string callbackUrl)
#### ConfirmEmailChange(string brandName, string callbackUrl)

**Returns:** `(string Html, string Plain)`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `branding` / `brandName` | `EmailBranding` / `string` | — | Branding for the rendered shell, or a brand name that uses the default palette. |
| `callbackUrl` | `string` | — | The Identity-generated email-change confirmation link, sent to the new address. |

Builds the email-change confirmation body (caption "Confirm your new email") with a confirmation button and footer.

---

## DefaultEmailBranding

**Namespace:** `JC.Communication.Email.Helpers`

Injectable singleton wrapping the application's configured `EmailBranding` (from `EmailOptions.DefaultBranding`). Registered automatically by both `AddEmail` overloads. Inject it to obtain the configured branding for `EmailBodyBuilder` and `AccountEmail`.

### Methods

#### Get()

**Returns:** `EmailBranding`

Returns a fresh copy of the configured branding on each call (via the `EmailBranding` copy constructor), so callers can mutate the result for a single email without affecting the shared instance.

---

# Data

## EmailLogCleanupJob\<TContext\>

**Namespace:** `JC.Communication.Email.Services`

**Constraint:** `TContext : DbContext`

Background job that cleans up old email logs in `TContext`'s database based on the configured retention settings. Implements `IBackgroundJob`. A non-generic `EmailLogCleanupJob` is also provided that targets your default context; use the generic form (e.g. `EmailLogCleanupJob<AppDbContext>`) to target a specific managed context.

### Methods

#### ExecuteAsync(CancellationToken cancellationToken = default)

**Returns:** `Task`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `cancellationToken` | `CancellationToken` | `default` | Optional cancellation token. |

Executes the email log cleanup. Does nothing if `EnableEmailLogCleanupJob` is `false`. Queries all `EmailLog` records with `CreatedUtc` older than the cutoff date (current UTC minus `EmailLogRetentionMonths`), along with their related `EmailRecipientLog`, `EmailContentLog`, and `EmailSentLog` records. If `MinimumRetentionRecords` is greater than zero and greater than or equal to the matching log count, the cleanup is skipped entirely. When `EmailLogCleanupChunkingValue` is greater than zero, the deletion set is limited to that many records. The minimum retention records are preserved by skipping the most recent records after ordering by descending `CreatedUtc`. Deletes the email logs and all related records in a single transaction via hard delete.

---

## EmailRetryJob\<TContext\>

**Namespace:** `JC.Communication.Email.Services`

**Constraint:** `TContext : DbContext`

Background job that retries failed emails in `TContext`'s database, then deletes stored bodies that are no longer needed. Implements `IBackgroundJob`. A non-generic `EmailRetryJob` targets your default context.

### Methods

#### ExecuteAsync(CancellationToken cancellationToken = default)

**Returns:** `Task`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `cancellationToken` | `CancellationToken` | `default` | Optional cancellation token. |

When `AutoRetriesEnabled` is on, retries up to 50 emails, oldest first, that are within `MaxRetries` and `AutoRetryMaxAge`. Stops early, and skips the clean-up, if a result cannot be saved.

Then, under `ExcludeContent`, deletes up to 500 bodies of failed emails that have since been sent, are older than `ContentRetentionDays`, or can no longer be retried. This runs even when both kinds of retry are off.

---

## IEmailDbContext

**Namespace:** `JC.Communication.Logging.Data`

Database context interface for email logging. Your application's `DbContext` must implement this interface when using the generic `AddEmail<TContext>` registration.

### Properties

| Property | Type | Access | Description |
|----------|------|--------|-------------|
| `EmailLogs` | `DbSet<EmailLog>` | get; set; | Email log entries containing sender and subject metadata. |
| `EmailRecipientLogs` | `DbSet<EmailRecipientLog>` | get; set; | Recipient log entries linked to email logs. |
| `EmailContentLogs` | `DbSet<EmailContentLog>` | get; set; | Content log entries containing email body content. Only populated when `FullLog` is used. |
| `EmailAttachmentLogs` | `DbSet<EmailAttachmentLog>` | get; set; | Attachment log entries recording file name, MIME type and size. Metadata only — attachment content is never persisted. |
| `EmailSentLogs` | `DbSet<EmailSentLog>` | get; set; | Send result log entries containing success/failure status and error details. |
