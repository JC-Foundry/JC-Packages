# JC.Communication: Email — Setup

## Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or later
- An existing ASP.NET Core project with JC.Core registered
- See [Installation](../../README.md#installation) for how to add JC-Packages to your project

## 0. Add the package

Add a project reference to `JC.Communication`:

```xml
<ProjectReference Include="path/to/JC.Communication/JC.Communication.csproj" />
```

See [Versioning Strategy](../../README.md#versioning-strategy) to understand which version to use.

## 1. Quick setup

### Services — `Program.cs`

```csharp
builder.Services.AddCore<AppDbContext>();

// Register email with the Microsoft provider, database logging, and default options
builder.Services.AddEmail<AppDbContext>(builder.Configuration);
```

### Configuration — `appsettings.json`

The Microsoft provider requires Azure AD credentials and a sender address:

```json
{
  "Communication": {
    "Email": {
      "TenantId": "your-azure-tenant-id",
      "ClientId": "your-azure-client-id",
      "ClientSecret": "your-azure-client-secret",
      "DefaultFromAddress": "noreply@yourdomain.com",
      "DefaultFromDisplayName": "My Application"
    }
  }
}
```

`DefaultFromDisplayName` is optional. If not set, the from address is used as the display name.

### DbContext

Your `DbContext` must implement `IEmailDbContext` and apply the email data mappings:

```csharp
public class AppDbContext : DataDbContext, IEmailDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<EmailLog> EmailLogs { get; set; }
    public DbSet<EmailRecipientLog> EmailRecipientLogs { get; set; }
    public DbSet<EmailContentLog> EmailContentLogs { get; set; }
    public DbSet<EmailAttachmentLog> EmailAttachmentLogs { get; set; }
    public DbSet<EmailSentLog> EmailSentLogs { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyEmailMappings();

        // ...existing code...
    }

    // ...existing code...
}
```

### Defaults

When called with no configure callback, `AddEmail<TContext>` registers:

| Registration | Lifetime | Description |
|-------------|----------|-------------|
| `IOptions<EmailOptions>` | Singleton | Email configuration options |
| `IEmailService` → `MicrosoftEmailService` | Scoped | Email sending via Microsoft 365 OAuth SMTP relay |
| `EmailLogService` | Scoped | Persists email send attempts to the database |
| `EmailRetryService` | Scoped | Retries failed emails. Does nothing until retries are turned on |
| `IEmailDbContext` → `TContext` | Scoped | Your DbContext as the email data context |
| `DefaultEmailBranding` | Singleton | Supplies the configured `EmailBranding` to the email body builder and account-email helpers |

Default option values:

| Option | Default | Description |
|--------|---------|-------------|
| `Provider` | `EmailProvider.Microsoft` | The email provider to use |
| `LoggingMode` | `EmailLoggingMode.ExcludeContent` | Logs metadata (sender, recipients, subject, result) but not email body content |
| `TimeoutMs` | `30000` | SMTP send timeout in milliseconds |
| `Host` | `"smtp.office365.com"` | SMTP server hostname — validated at startup for SMTP-based providers |
| `Port` | `587` | SMTP server port |
| `EnableSsl` | `true` | Use StartTLS when connecting — must be `true` for Microsoft provider |
| `SslProtocol` | `SslProtocols.None` | SSL/TLS protocol version — `None` lets the OS negotiate |
| `LogLevel` | `LogLevel.Information` | Console provider only — the log level used when outputting email content |
| `UsernameRequired` | `true` | SMTP relay only — whether a username is required for authentication |
| `DefaultBranding` | `EmailBranding("JC Foundry")` | Brand name and colour palette used by the email body builder and account-email helpers |

Startup validation checks for missing configuration values and invalid options. If required config keys are absent or the host/port are invalid, the application fails at startup with a descriptive error rather than at runtime.

## 2. Full configuration

### Registration overloads

There are two registration methods:

**`AddEmail<TContext>`** — registers email with database logging. Your DbContext must implement `IEmailDbContext`.

```csharp
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.Provider = EmailProvider.Microsoft;
    options.LoggingMode = EmailLoggingMode.ExcludeContent;
    options.TimeoutMs = 30_000;
    options.Host = "smtp.office365.com";
    options.Port = 587;
    options.EnableSsl = true;
    options.SslProtocol = SslProtocols.None;
});
```

**`AddEmail`** (non-generic) — registers email without database logging. `LoggingMode` must be set to `None` or an `InvalidOperationException` is thrown at startup.

```csharp
builder.Services.AddEmail(builder.Configuration, options =>
{
    options.Provider = EmailProvider.Microsoft;
    options.LoggingMode = EmailLoggingMode.None;
    options.Host = "smtp.office365.com";
    options.Port = 587;
});
```

### Providers

#### Microsoft — OAuth SMTP relay

Sends email via Microsoft 365 / Exchange Online using OAuth2 authentication (MSAL). This is the default provider.

```csharp
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.Provider = EmailProvider.Microsoft;
    options.Host = "smtp.office365.com";
    options.Port = 587;
    options.EnableSsl = true;
});
```

Configuration — `appsettings.json`:

```json
{
  "Communication": {
    "Email": {
      "TenantId": "your-azure-tenant-id",
      "ClientId": "your-azure-client-id",
      "ClientSecret": "your-azure-client-secret",
      "DefaultFromAddress": "noreply@yourdomain.com",
      "DefaultFromDisplayName": "My Application"
    }
  }
}
```

| Key | Required | Description |
|-----|----------|-------------|
| `Communication:Email:TenantId` | Yes | Azure AD tenant ID |
| `Communication:Email:ClientId` | Yes | Azure AD application (client) ID |
| `Communication:Email:ClientSecret` | Yes | Azure AD client secret |
| `Communication:Email:DefaultFromAddress` | Yes | Default sender email address — used by the simple `SendAsync` overload |
| `Communication:Email:DefaultFromDisplayName` | No | Sender display name — falls back to the from address if not set |

The Azure AD app registration must have the `SMTP.SendAsApp` permission, and the from address must correspond to a mailbox or shared mailbox the app has "Send As" permission for. Mismatched addresses will be rejected by the Microsoft SMTP relay at runtime. `EnableSsl` must be `true` — the Microsoft provider throws at construction if SSL is disabled.

#### SMTP relay — username/password or API key authentication

Sends email via a third-party SMTP relay (e.g. SendGrid, Mailgun, Amazon SES) using standard SMTP authentication.

```csharp
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.Provider = EmailProvider.SmtpRelay;
    options.Host = "smtp.sendgrid.net";
    options.Port = 587;
    options.EnableSsl = true;
    options.UsernameRequired = true;
});
```

Configuration — `appsettings.json` (username + password):

```json
{
  "Communication": {
    "Email": {
      "DefaultFromAddress": "noreply@yourdomain.com",
      "Username": "apikey",
      "Password": "your-sendgrid-api-key"
    }
  }
}
```

| Key | Required | Description |
|-----|----------|-------------|
| `Communication:Email:DefaultFromAddress` | Yes | Default sender email address |
| `Communication:Email:Username` | When `UsernameRequired = true` | SMTP username |
| `Communication:Email:Password` | At least one secret required | SMTP password — checked first |
| `Communication:Email:ApiKey` | At least one secret required | API key — checked second |
| `Communication:Email:Secret` | At least one secret required | Generic secret — checked last |

The secret keys (`Password`, `ApiKey`, `Secret`) provide flexibility for different providers. At least one must be configured. They are checked in order: `Password` → `ApiKey` → `Secret`, and the first non-empty value is used.

**API key-only authentication** — for relays that authenticate with just an API key and no separate username:

```csharp
options.Provider = EmailProvider.SmtpRelay;
options.UsernameRequired = false;
```

```json
{
  "Communication": {
    "Email": {
      "DefaultFromAddress": "noreply@yourdomain.com",
      "ApiKey": "your-api-key"
    }
  }
}
```

When `UsernameRequired` is `false`, only the API key (or secret) is needed — no separate username is required. The SMTP protocol still requires a username field, so `"apikey"` is sent as a placeholder. At least one secret (Password, ApiKey, or Secret) is always required — startup validation will fail if none are configured.

#### Direct SMTP — no authentication

Sends email directly via SMTP without authentication. Useful for internal mail servers or development environments where the SMTP server does not require credentials.

```csharp
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.Provider = EmailProvider.DirectSmtp;
    options.Host = "mail.internal.local";
    options.Port = 25;
    options.EnableSsl = false;
});
```

Configuration — `appsettings.json`:

```json
{
  "Communication": {
    "Email": {
      "DefaultFromAddress": "noreply@yourdomain.com"
    }
  }
}
```

| Key | Required | Description |
|-----|----------|-------------|
| `Communication:Email:DefaultFromAddress` | Yes | Default sender email address |

Many ISPs block outbound port 25 traffic, so this provider may not work in all environments.

#### Console — development and testing

Outputs email content to the application logger instead of sending via SMTP. No SMTP configuration is required.

```csharp
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.Provider = EmailProvider.Console;
    options.LogLevel = LogLevel.Information;
});
```

`DefaultFromAddress` is required and validated at startup to ensure the simple `SendAsync` overload works.

Configuration — `appsettings.json`:

```json
{
  "Communication": {
    "Email": {
      "DefaultFromAddress": "noreply@yourdomain.com"
    }
  }
}
```

| Key | Required | Description |
|-----|----------|-------------|
| `Communication:Email:DefaultFromAddress` | Yes | Default sender email address |

The console provider always outputs the email body (plain text) to the application logger, regardless of the `LoggingMode` setting. The logging mode only controls what is persisted to the database. If email body content is sensitive, be aware that console output will still contain it.

### Logging modes

| Mode | Database logging | Description |
|------|-----------------|-------------|
| `None` | No | No email data is persisted. Required when using the non-generic `AddEmail` overload |
| `ExcludeContent` | Yes — metadata only | Logs sender, recipients, subject, and send result. Does not store email body content, except for failed emails while [retries](#retries) are on |
| `FullLog` | Yes — everything | Logs all metadata plus the plain text and HTML body content |

```csharp
// Log everything including body content
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.LoggingMode = EmailLoggingMode.FullLog;
});
```

```csharp
// No database logging — non-generic overload
builder.Services.AddEmail(builder.Configuration, options =>
{
    options.Provider = EmailProvider.SmtpRelay;
    options.LoggingMode = EmailLoggingMode.None;
    options.Host = "smtp.example.com";
    options.Port = 587;
});
```

Both successful and failed send attempts are logged, including validation failures.

### Retries

Both kinds of retry are off by default. Turn on either or both:

```csharp
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.Retry.AutoRetriesEnabled = true;    // EmailRetryJob retries failed emails
    options.Retry.InitiateRetryAllowed = true;  // your code can retry through EmailRetryService
});

builder.Services.AddHangfireJob<EmailRetryJob>(options => options.Cron = "*/15 * * * *");
```

#### EmailRetryOptions

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `AutoRetriesEnabled` | `bool` | `false` | Whether `EmailRetryJob` retries failed emails |
| `InitiateRetryAllowed` | `bool` | `false` | Whether `EmailRetryService.RetryAsync` can start a retry |
| `RetriesEnabled` | `bool` | — | Read-only. `true` when either of the above is on |
| `MaxRetries` | `int` | `3` | Attempts allowed after the first send before automatic retries stop |
| `AutoRetryMaxAge` | `TimeSpan` | 24 hours | How long after the first send automatic retries may continue |
| `ContentRetentionDays` | `int` | `7` | How long an unsent email's body is kept under `ExcludeContent` |

**A retry needs the email's body,** so turning retries on stores the body of each failed email, even under `ExcludeContent`:

| Retries | Logging mode | Email failed | Email sent |
|---------|--------------|--------------|------------|
| Off | `ExcludeContent` | Body not stored | Body not stored |
| Off | `FullLog` | Body kept | Body kept |
| On | `ExcludeContent` | Body kept for the retry | Body deleted |
| On | `FullLog` | Body kept | Body kept |

- **Register `EmailRetryJob` even if you only use manual retries.** It also deletes bodies that are no longer needed under `ExcludeContent`. See [Email guide — How long the body is kept](Email-Guide.md#how-long-the-body-is-kept).
- **The job's schedule sets the gap between attempts.** Every 15 minutes with 3 retries means it gives up after about 45 minutes.
- **`LoggingMode.None` with retries on throws at startup**, as there is no log to retry from.
- **No migration is needed.** Each retry adds a row to the existing `EmailSentLogs` table.

The job needs [JC.BackgroundJobs](../JC.BackgroundJobs/Setup.md). Use `EmailRetryJob<TContext>` for another application's database.

### Email branding

`EmailBodyBuilder` and the `AccountEmail` helpers render a branded, email-client-safe HTML shell (a gradient header carrying the brand name, then the body). The brand name and colour palette come from `EmailOptions.DefaultBranding`, which is registered as an injectable `DefaultEmailBranding` singleton for use by the body builder and account-email helpers.

If you do not set `DefaultBranding`, it defaults to `new EmailBranding("JC Foundry")` — the neutral palette shown below with the name "JC Foundry". Set it to brand your outbound email:

```csharp
builder.Services.AddEmail<AppDbContext>(builder.Configuration, options =>
{
    options.DefaultBranding = new EmailBranding("My Application")
    {
        BrandStart    = "#0d6efd", // gradient start — header bar and CTA buttons
        BrandEnd      = "#0dcaf0", // gradient end
        HeaderCaption = "#eaf6f9", // caption text under the brand name
        PageBg        = "#f0f2f5", // outer page background
        CardBg        = "#ffffff", // email card background
        TextColour    = "#1f2933", // body text
        SubtleColour  = "#52606d", // emphasis text and quote text
        MutedColour   = "#7b8794", // footer, reference, and fallback-link text
        RuleColour    = "#d9dee3", // divider line
        QuoteBg       = "#f5f7fa", // blockquote background
        QuoteBorder   = "#c8d0d8", // blockquote left border
        PlainRule     = "----------------------------------------" // plain-text divider
    };
});
```

Only the brand name (set via the `EmailBranding` constructor) is required — every palette property has the default shown above. See [Composing branded email bodies](Email-Guide.md#composing-branded-email-bodies) for how the builder and account-email helpers consume this, and the [EmailBranding API entry](Email-API.md#emailbranding) for the full property reference.

### EmailOptions

| Property | Type | Default | Applies to | Description |
|----------|------|---------|------------|-------------|
| `Provider` | `EmailProvider` | `Microsoft` | All | The email provider to use |
| `LoggingMode` | `EmailLoggingMode` | `ExcludeContent` | All | Controls what is persisted to the database |
| `TimeoutMs` | `int` | `30000` | Microsoft, SmtpRelay, DirectSmtp | SMTP send timeout in milliseconds |
| `MaxTotalAttachmentBytes` | `long` | `18874368` (18 MB) | All | Combined attachment size allowed per message. Exceeding it fails validation before sending. Set to `0` to disable the check. Providers cap the *encoded* message and base64 inflates content by roughly a third, so 18 MB encodes to around 24 MB — under the 25 MB limit used by Microsoft 365 and Gmail |
| `Host` | `string` | `"smtp.office365.com"` | Microsoft, SmtpRelay, DirectSmtp | SMTP server hostname — validated at startup |
| `Port` | `int` | `587` | Microsoft, SmtpRelay, DirectSmtp | SMTP server port (1–65535) — validated at startup |
| `EnableSsl` | `bool` | `true` | Microsoft, SmtpRelay, DirectSmtp | Use StartTLS when connecting. Must be `true` for Microsoft |
| `SslProtocol` | `SslProtocols` | `None` | Microsoft, SmtpRelay, DirectSmtp | SSL/TLS protocol version. `None` lets the OS negotiate the highest supported version |
| `LogLevel` | `LogLevel` | `Information` | Console | The log level used when outputting email content to the application logger |
| `UsernameRequired` | `bool` | `true` | SmtpRelay | Whether a username is required for SMTP authentication |
| `Retry` | `EmailRetryOptions` | Off | All | Retry settings. See [Retries](#retries) |
| `DefaultBranding` | `EmailBranding` | `EmailBranding("JC Foundry")` | Email body builder | Brand name and colour palette applied by `EmailBodyBuilder` and `AccountEmail`. Registered as an injectable `DefaultEmailBranding` singleton |

### ConfigureEmailBackgroundJobs — cleanup job options

Configures `EmailBackgroundJobOptions` for the `EmailLogCleanupJob<TContext>`. Only needs to be called if overriding the defaults — the job uses default values automatically if this is not called.

```csharp
builder.Services.ConfigureEmailBackgroundJobs(options =>
{
    options.EnableEmailLogCleanupJob = true;
    options.EmailLogRetentionMonths = 6;
    options.MinimumRetentionRecords = 10;
    options.EmailLogCleanupChunkingValue = 500;
});
```

| Parameter | Type | Default | Description |
|---|---|---|---|
| `configure` | `Action<EmailBackgroundJobOptions>` | — | Action to configure email background job options |

#### EmailBackgroundJobOptions

| Property | Type | Default | Description |
|---|---|---|---|
| `EnableEmailLogCleanupJob` | `bool` | `true` | Whether the email log cleanup job runs |
| `EmailLogRetentionMonths` | `ushort` | `6` | Email logs older than this many months are eligible for deletion |
| `MinimumRetentionRecords` | `ushort` | `10` | Minimum number of email logs to always retain, regardless of age |
| `EmailLogCleanupChunkingValue` | `ushort` | `500` | Maximum number of email logs deleted per job execution |

`EmailLogCleanupJob<TContext>` deletes `EmailLog` records older than `EmailLogRetentionMonths` together with their related `EmailRecipientLog`, `EmailContentLog`, `EmailAttachmentLog`, and `EmailSentLog` records, in a single transaction. It is not self-executing — register it with [JC.BackgroundJobs](../JC.BackgroundJobs/Setup.md), using the non-generic `EmailLogCleanupJob` for your default context or a closed generic form (e.g. `EmailLogCleanupJob<AppDbContext>`) for a managed context.

## 3. Apply migrations

If using database logging (`AddEmail<TContext>` with `LoggingMode` other than `None`), the package introduces five tables: `EmailLogs`, `EmailRecipientLogs`, `EmailContentLogs`, `EmailAttachmentLogs`, and `EmailSentLogs`.

Generate and apply the migration:

```bash
dotnet ef migrations add AddEmailLogging --project YourApp
dotnet ef database update --project YourApp
```

> **Upgrading from a version before attachment support?** `EmailAttachmentLogs` is a new table. Add the `DbSet<EmailAttachmentLog>` to your context as shown above, then generate a migration for it. This applies whether or not you send attachments, because `ApplyEmailMappings` registers the entity either way.

## 4. Verify

1. Run the application — startup should complete without configuration validation errors.
2. Inject `IEmailService` and call `SendAsync` with a test recipient — check the application logs for any errors.
3. If database logging is enabled, verify that records appear in the `EmailLogs` and `EmailSentLogs` tables.

## Next steps

- [Email guide](Email-Guide.md) — sending emails, message construction, validation, and error handling.
- [Email API reference](Email-API.md)
