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

        var limit = _options.UnsentIssueRetryChunkingValue;
        var sent = 0;
        var rejected = 0;

        // Rejected reports do not count towards the limit, or enough of them would block newer ones on every run.
        while ((limit == 0 || sent < limit)
               && await GetNextUnsentIssueAsync(rejected, cancellationToken) is { } issue)
        {
            int issueNumber;
            try
            {
                issueNumber = await _bugReportService.CreateGithubIssue(issue.Type, issue.Description);
            }
            catch (FlurlHttpException ex) when (ex.StatusCode == StatusCodes.Status422UnprocessableEntity)
            {
                // GitHub refused this report's content, so the others may still succeed.
                _logger.LogError(ex, "GitHub rejected reported issue {IssueId}.", issue.Id);
                rejected++;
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

        if (sent > 0 || rejected > 0)
            _logger.LogInformation("Sent {Sent} unsent reported issues to GitHub. {Rejected} were rejected.", sent, rejected);
    }

    // Sent reports drop out of the query, so the ones rejected in this run are always the first in it.
    private async Task<ReportedIssue?> GetNextUnsentIssueAsync(int rejected, CancellationToken cancellationToken)
    {
        var query = _reportedIssues.GetAll(i => !i.ReportSent && i.ExternalId == null && !i.Closed);

        if (_options.UnsentIssueRetryMaxAgeDays > 0)
        {
            var cutoff = DateTime.UtcNow.AddDays(-_options.UnsentIssueRetryMaxAgeDays);
            query = query.Where(i => i.Created >= cutoff);
        }

        return await query
            .OrderBy(i => i.Created)
            .ThenBy(i => i.Id)
            .Skip(rejected)
            .FirstOrDefaultAsync(cancellationToken);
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
