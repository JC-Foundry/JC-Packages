using Flurl.Http;
using JC.Core.Models;
using JC.Core.Services.DataRepositories;
using JC.Github.Models;
using JC.Github.Models.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JC.Github.Services;

/// <summary>
/// Sends open reports to GitHub that could not be sent when they were recorded, oldest first.
/// Runs must not overlap, or a report could be sent twice.
/// </summary>
public class UnsentIssueRetryJob : IBackgroundJob
{
    private readonly IRepositoryContext<ReportedIssue> _reportedIssues;
    private readonly BugReportService _bugReportService;
    private readonly ILogger<UnsentIssueRetryJob> _logger;
    private readonly GithubBackgroundJobOptions _options;

    public UnsentIssueRetryJob(IRepositoryManager repos,
        BugReportService bugReportService,
        IOptions<GithubBackgroundJobOptions> options,
        ILogger<UnsentIssueRetryJob> logger)
    {
        _reportedIssues = repos.GetRepository<ReportedIssue>();
        _bugReportService = bugReportService;
        _logger = logger;
        _options = options.Value;
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.EnableUnsentIssueRetryJob)
        {
            _logger.LogDebug("Unsent issue retry job is disabled.");
            return;
        }

        var unsent = await GetUnsentIssuesAsync(cancellationToken);
        if (unsent.Count == 0) return;

        var sent = 0;
        foreach (var issue in unsent)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int issueNumber;
            try
            {
                issueNumber = await _bugReportService.CreateGithubIssue(issue.Type, issue.Description);
            }
            catch (FlurlHttpException ex) when (ex.StatusCode == StatusCodes.Status422UnprocessableEntity)
            {
                // GitHub refused this report's content, so the others may still succeed.
                _logger.LogError(ex, "GitHub rejected reported issue {IssueId}.", issue.Id);
                continue;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrying reported issue {IssueId}. Stopping until the next run.", issue.Id);
                break;
            }

            await MarkSentAsync(issue, issueNumber);
            sent++;
        }

        _logger.LogInformation("Sent {Sent} of {Count} unsent reported issues to GitHub.", sent, unsent.Count);
    }

    private async Task<List<ReportedIssue>> GetUnsentIssuesAsync(CancellationToken cancellationToken)
    {
        var query = _reportedIssues.GetAll(i => !i.ReportSent && i.ExternalId == null && !i.Closed);

        if (_options.UnsentIssueRetryMaxAgeDays > 0)
        {
            var cutoff = DateTime.UtcNow.AddDays(-_options.UnsentIssueRetryMaxAgeDays);
            query = query.Where(i => i.Created >= cutoff);
        }

        query = query.OrderBy(i => i.Created);

        if (_options.UnsentIssueRetryChunkingValue > 0)
            query = query.Take(_options.UnsentIssueRetryChunkingValue);

        return await query.ToListAsync(cancellationToken);
    }

    // Takes no cancellation token: the GitHub issue exists by now, and losing its number would send it again.
    private async Task MarkSentAsync(ReportedIssue issue, int issueNumber)
    {
        issue.ReportSent = true;
        issue.ExternalId = issueNumber;

        try
        {
            await _reportedIssues.UpdateAsync(issue);
        }
        catch (DbUpdateException)
        {
            if (!await _bugReportService.TryReplaceWebhookCopy(issue)) throw;
        }
    }
}
