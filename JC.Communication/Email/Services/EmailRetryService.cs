using System.Collections.Concurrent;
using JC.Communication.Email.Models;
using JC.Communication.Email.Models.Options;
using JC.Communication.Logging.Models.Email;
using JC.Core.Services.DataRepositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JC.Communication.Email.Services;

/// <summary>
/// Retries emails that failed to send, using whichever <see cref="IEmailService"/> is registered.
/// Each retry adds an <see cref="EmailSentLog"/> to the original <see cref="EmailLog"/>.
/// </summary>
public class EmailRetryService
{
    private const int MaxAttemptsPerRun = 50;
    private const int MaxContentDeletionsPerRun = 500;

    // Stops a double click, or a manual and automatic retry together, sending the same email twice.
    private static readonly ConcurrentDictionary<string, byte> InProgress = new();

    private readonly IEmailService _emailService;
    private readonly IRepositoryManager _repos;
    private readonly EmailOptions _options;
    private readonly ILogger<EmailRetryService> _logger;

    /// <summary>
    /// Creates a new instance of the email retry service.
    /// </summary>
    /// <param name="emailService">The sender used for every retry.</param>
    /// <param name="repos">The repository manager for database operations.</param>
    /// <param name="options">The email options containing the retry settings.</param>
    /// <param name="logger">The logger instance.</param>
    public EmailRetryService(IEmailService emailService,
        IRepositoryManager repos,
        IOptions<EmailOptions> options,
        ILogger<EmailRetryService> logger)
    {
        _emailService = emailService;
        _repos = repos;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Retries a failed email from the application's own database. Ignores
    /// <see cref="EmailRetryOptions.MaxRetries"/> and <see cref="EmailRetryOptions.AutoRetryMaxAge"/>.
    /// </summary>
    /// <param name="emailLogId">The ID of the <see cref="EmailLog"/> to retry.</param>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    /// <returns>What happened, with the send result when an attempt was made.</returns>
    public Task<EmailRetryResult> RetryAsync(string emailLogId, CancellationToken cancellationToken = default)
        => InitiateAsync(_repos, emailLogId, cancellationToken);

    /// <summary>
    /// Retries a failed email from another application's database, using this application's sender.
    /// The stored body is left for the owning application to delete, as its logging mode decides that.
    /// </summary>
    /// <typeparam name="TContext">The DbContext holding the email log.</typeparam>
    /// <param name="emailLogId">The ID of the <see cref="EmailLog"/> to retry.</param>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    /// <returns>What happened, with the send result when an attempt was made.</returns>
    public Task<EmailRetryResult> RetryAsync<TContext>(string emailLogId, CancellationToken cancellationToken = default)
        where TContext : DbContext
        => InitiateAsync(_repos.For<TContext>(), emailLogId, cancellationToken);

    private async Task<EmailRetryResult> InitiateAsync(IRepositoryManager repos, string emailLogId,
        CancellationToken cancellationToken)
    {
        if (!_options.Retry.InitiateRetryAllowed)
            return new EmailRetryResult(EmailRetryStatus.NotAllowed);

        var removeContent = RemovesContent && ReferenceEquals(repos, _repos);
        var (result, _) = await AttemptAsync(repos, emailLogId, false, removeContent, cancellationToken);
        return result;
    }

    /// <summary>
    /// Retries every email due an automatic retry, oldest first, up to a fixed number per run.
    /// </summary>
    /// <returns>False when a result could not be saved, and the run stopped early.</returns>
    internal async Task<bool> RetryDueAsync<TContext>(CancellationToken cancellationToken)
        where TContext : DbContext
    {
        if (!_options.Retry.AutoRetriesEnabled)
            return true;

        var repos = _repos.For<TContext>();
        var maxAttempts = MaxAutomaticAttempts;
        var cutoff = DateTime.UtcNow - _options.Retry.AutoRetryMaxAge;

        var dueIds = await repos.GetRepository<EmailLog>()
            .GetAll(e => e.CreatedUtc >= cutoff
                         && e.EmailContentLog != null
                         && !e.EmailAttachmentLogs.Any()
                         && e.EmailSentLogs.Any()
                         && !e.EmailSentLogs.Any(s => s.Succeeded)
                         && e.EmailSentLogs.Count() < maxAttempts)
            .OrderBy(e => e.CreatedUtc)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);

        int sent = 0, failed = 0;
        foreach (var id in dueIds)
        {
            if (sent + failed >= MaxAttemptsPerRun || cancellationToken.IsCancellationRequested)
                break;

            var (result, saved) = await AttemptAsync(repos, id, true, RemovesContent, cancellationToken);
            if (!saved)
            {
                _logger.LogError("Stopped retrying emails, as the result for email log {EmailLogId} could not be saved.", id);
                return false;
            }

            if (result.Status == EmailRetryStatus.Sent) sent++;
            else if (result.Status == EmailRetryStatus.Failed) failed++;
        }

        if (sent + failed > 0)
            _logger.LogInformation("Retried {Count} email(s): {Sent} sent, {Failed} failed.", sent + failed, sent, failed);

        return true;
    }

    /// <summary>
    /// Deletes bodies that were kept for a retry and are no longer needed. Does nothing unless the logging mode
    /// is <see cref="EmailLoggingMode.ExcludeContent"/>.
    /// </summary>
    internal async Task RemoveUnneededContentAsync<TContext>(CancellationToken cancellationToken)
        where TContext : DbContext
    {
        if (!RemovesContent)
            return;

        var contentRepo = _repos.For<TContext>().GetRepository<EmailContentLog>();
        var retry = _options.Retry;
        var maxAttempts = MaxAutomaticAttempts;
        var now = DateTime.UtcNow;
        var retentionCutoff = now.AddDays(-retry.ContentRetentionDays);
        var autoCutoff = now - retry.AutoRetryMaxAge;
        var autoEnabled = retry.AutoRetriesEnabled;
        var manualAllowed = retry.InitiateRetryAllowed;

        // Emails that never failed are left alone: their bodies came from an earlier FullLog setting.
        var unneeded = await contentRepo
            .GetAll(c => c.EmailLog.EmailSentLogs.Any(s => !s.Succeeded)
                         && (c.EmailLog.EmailSentLogs.Any(s => s.Succeeded)
                             || c.CreatedUtc < retentionCutoff
                             || (!manualAllowed
                                 && (!autoEnabled
                                     || c.CreatedUtc < autoCutoff
                                     || c.EmailLog.EmailSentLogs.Count() >= maxAttempts))))
            .OrderBy(c => c.CreatedUtc)
            .Take(MaxContentDeletionsPerRun)
            .ToListAsync(cancellationToken);

        if (unneeded.Count == 0)
            return;

        await contentRepo.DeleteRangeAsync(unneeded, cancellationToken: cancellationToken);
        _logger.LogInformation("Deleted the stored body of {Count} email(s) no longer needed for a retry.", unneeded.Count);
    }

    private async Task<(EmailRetryResult Result, bool Saved)> AttemptAsync(IRepositoryManager repos, string emailLogId,
        bool automatic, bool removeContent, CancellationToken cancellationToken)
    {
        if (!InProgress.TryAdd(emailLogId, 0))
            return (new EmailRetryResult(EmailRetryStatus.InProgress), true);

        try
        {
            var log = await repos.GetRepository<EmailLog>().AsQueryable()
                .AsNoTracking()
                .AsSplitQuery() // One query would repeat the body for every recipient and attempt
                .Include(e => e.EmailRecipientLogs)
                .Include(e => e.EmailContentLog)
                .Include(e => e.EmailAttachmentLogs)
                .Include(e => e.EmailSentLogs)
                .FirstOrDefaultAsync(e => e.Id == emailLogId, cancellationToken);

            var (message, refusal) = Prepare(log, automatic);
            if (message == null)
                return (new EmailRetryResult(refusal), true);

            var sendResult = await SendAsync(message, cancellationToken);
            var saved = await SaveResultAsync(repos, emailLogId, sendResult, removeContent);

            var status = sendResult.Succeeded ? EmailRetryStatus.Sent : EmailRetryStatus.Failed;
            return (new EmailRetryResult(status, sendResult), saved);
        }
        finally
        {
            InProgress.TryRemove(emailLogId, out _);
        }
    }

    private (EmailMessage? Message, EmailRetryStatus Refusal) Prepare(EmailLog? log, bool automatic)
    {
        if (log == null)
            return (null, EmailRetryStatus.NotFound);

        if (log.EmailSentLogs.Any(s => s.Succeeded))
            return (null, EmailRetryStatus.AlreadySent);

        // Checked again here, as an overlapping run may have used the last attempt.
        if (automatic && log.EmailSentLogs.Count >= MaxAutomaticAttempts)
            return (null, EmailRetryStatus.NotAllowed);

        if (log.EmailAttachmentLogs.Count > 0)
            return (null, EmailRetryStatus.HasAttachments);

        if (log.EmailContentLog == null)
            return (null, EmailRetryStatus.ContentUnavailable);

        var message = EmailMessage.FromLog(log, log.EmailContentLog);
        if (message == null || message.ValidateEmailMessage(_options.MaxTotalAttachmentBytes) != null)
            return (null, EmailRetryStatus.Invalid);

        return (message, default);
    }

    private async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        try
        {
            return await _emailService.SendAsync(message, cancellationToken);
        }
        catch (Exception ex)
        {
            // The built-in senders return failures, but a custom one may throw.
            _logger.LogError(ex, "The email sender threw while retrying an email.");
            return new EmailSendResult(ex.Message, _options.Provider);
        }
    }

    private async Task<bool> SaveResultAsync(IRepositoryManager repos, string emailLogId, EmailSendResult result,
        bool removeContent)
    {
        try
        {
            // Not cancellable: the attempt has happened, so it must be recorded.
            await repos.GetRepository<EmailSentLog>().AddAsync(new EmailSentLog(emailLogId, result), saveNow: false);

            if (removeContent && result.Succeeded)
            {
                var contentRepo = repos.GetRepository<EmailContentLog>();
                var contentLogs = await contentRepo.GetAllAsync(c => c.EmailLogId == emailLogId);
                await contentRepo.DeleteRangeAsync(contentLogs, saveNow: false);
            }

            await repos.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to save the retry result for email log {EmailLogId}. Sent: {Succeeded}.",
                emailLogId, result.Succeeded);
            return false;
        }
    }

    private bool RemovesContent => _options.LoggingMode == EmailLoggingMode.ExcludeContent;

    // The first send is an attempt too.
    private int MaxAutomaticAttempts => _options.Retry.MaxRetries + 1;
}
