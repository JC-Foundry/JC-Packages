using JC.Communication.Email.Models;
using JC.Communication.Email.Models.Options;
using JC.Communication.Logging.Models.Email;
using JC.Core.Services.DataRepositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JC.Communication.Logging.Services;

/// <summary>
/// Handles persistence of email send attempts to the database.
/// Respects the configured <see cref="EmailLoggingMode"/> to determine what data is logged.
/// </summary>
public class EmailLogService
{
    private readonly IRepositoryManager _repos;
    private readonly ILogger<EmailLogService> _logger;
    private readonly EmailOptions _options;

    /// <summary>
    /// Creates a new instance of the email log service.
    /// </summary>
    /// <param name="repos">The repository manager for database operations.</param>
    /// <param name="options">The email options containing the logging mode configuration.</param>
    /// <param name="logger">The logger instance.</param>
    public EmailLogService(IRepositoryManager repos,
        IOptions<EmailOptions> options,
        ILogger<EmailLogService> logger)
    {
        _repos = repos;
        _logger = logger;
        _options = options.Value;
    }

    /// <summary>
    /// Logs an email send attempt to the database within a transaction.
    /// Creates an <see cref="EmailLog"/>, associated <see cref="EmailRecipientLog"/> entries,
    /// an optional <see cref="EmailContentLog"/> (when using <see cref="EmailLoggingMode.FullLog"/>, or when the
    /// email failed and can be retried),
    /// an <see cref="EmailAttachmentLog"/> per attachment, and an <see cref="EmailSentLog"/>
    /// recording the send result.
    /// Does nothing if <see cref="EmailLoggingMode.None"/> is configured, or if the message is a retry, which
    /// <c>EmailRetryService</c> records against the original log.
    /// </summary>
    /// <param name="message">The email message that was sent or attempted.</param>
    /// <param name="result">The result of the send attempt.</param>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    public async Task LogAsync(EmailMessage message, EmailSendResult result,
        CancellationToken cancellationToken = default)
    {
        if (_options.LoggingMode == EmailLoggingMode.None || message.IsRetry)
            return;

        try
        {
            await WriteLogAsync(message, result, cancellationToken);
        }
        catch (Exception ex)
        {
            // The send has already happened, so its result must still reach the caller.
            _logger.LogError(ex, "Unable to create email log");
        }
    }

    private async Task WriteLogAsync(EmailMessage message, EmailSendResult result, CancellationToken cancellationToken)
    {
        EmailLog log;
        List<EmailRecipientLog> recipientLogs;
        EmailContentLog? contentLog = null;
        if (_options.LoggingMode == EmailLoggingMode.FullLog || CanBeRetried(message, result))
        {
            (log, recipientLogs, contentLog) = message.ToFullLog();
        }
        else
        {
            (log, recipientLogs) = message.ToSafeLog();
        }

        // Attachment logs hold metadata only, so they are recorded under both logging modes rather
        // than being gated behind FullLog the way body content is.
        var attachmentLogs = message.ToAttachmentLogs(log.Id);

        var sentLog = new EmailSentLog(log.Id, result);

        await _repos.BeginTransactionAsync(cancellationToken);
        try
        {
            await _repos.GetRepository<EmailLog>()
                .AddAsync(log, saveNow: false, cancellationToken: cancellationToken);

            await _repos.GetRepository<EmailRecipientLog>()
                .AddAsync(recipientLogs, saveNow: false, cancellationToken: cancellationToken);

            if(contentLog != null)
                await _repos.GetRepository<EmailContentLog>()
                    .AddAsync(contentLog, saveNow: false, cancellationToken: cancellationToken);

            if(attachmentLogs.Count > 0)
                await _repos.GetRepository<EmailAttachmentLog>()
                    .AddAsync(attachmentLogs, saveNow: false, cancellationToken: cancellationToken);

            await _repos.GetRepository<EmailSentLog>()
                .AddAsync(sentLog, saveNow: false, cancellationToken: cancellationToken);

            await _repos.SaveChangesAsync(cancellationToken);
            await _repos.CommitTransactionAsync(cancellationToken);
        }
        catch
        {
            await _repos.RollbackTransactionAsync(cancellationToken);
            throw;
        }
    }

    // An invalid email would fail every time, and attachment content is never stored.
    private bool CanBeRetried(EmailMessage message, EmailSendResult result)
        => _options.Retry.RetriesEnabled
           && !result.Succeeded
           && message.Attachments.Count == 0
           && message.ValidateEmailMessage(_options.MaxTotalAttachmentBytes) == null;
}
