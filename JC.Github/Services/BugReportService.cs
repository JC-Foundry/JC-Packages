using JC.Core.Services.DataRepositories;
using JC.Github.Helpers;
using JC.Github.Models;
using JC.Github.Models.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JC.Github.Services;

/// <summary>
/// Service for recording bug reports and feature suggestions, with optional GitHub issue creation.
/// </summary>
public class BugReportService
{
    private readonly IRepositoryContext<ReportedIssue> _reportedIssues;
    private readonly GitHelper _gitHelper;
    private readonly ILogger<BugReportService> _logger;
    private readonly string _owner;
    private readonly string _repo;

    public BugReportService(IOptions<GithubOptions> options,
        IRepositoryManager repos,
        GitHelper gitHelper,
        ILogger<BugReportService> logger)
    {
        _reportedIssues = repos.GetRepository<ReportedIssue>();
        _gitHelper = gitHelper;
        _logger = logger;

        var opts = options.Value;
        _owner = string.IsNullOrEmpty(opts.GithubRepoOwner)
            ? throw new InvalidOperationException("GithubOptions.GithubRepoOwner is not configured.")
            : opts.GithubRepoOwner;
        _repo = string.IsNullOrEmpty(opts.GithubRepoName)
            ? throw new InvalidOperationException("GithubOptions.GithubRepoName is not configured.")
            : opts.GithubRepoName;
    }

    /// <summary>
    /// Records a new issue, attempts to create a corresponding GitHub issue, and persists it to the database.
    /// GitHub failures are logged but do not prevent the local record from being saved.
    /// </summary>
    /// <param name="description">The issue description.</param>
    /// <param name="issueType">The type of issue (bug or suggestion).</param>
    /// <param name="creatorId">Optional identifier of the reporting user.</param>
    /// <param name="creatorName">Optional display name of the reporting user.</param>
    /// <param name="clientMetadata">Serialised string of client metadata (used with JC.Web)</param>
    /// <returns>The persisted <see cref="ReportedIssue"/> entity.</returns>
    public async Task<ReportedIssue> RecordIssue(string description, IssueType issueType, string? creatorId = null, 
        string? creatorName = null, string? clientMetadata = null)
    {
        var ri = new ReportedIssue
        {
            Description = description,
            Type = issueType,
            Created = DateTime.UtcNow,
            ReportSent = false,
            UserId = creatorId,
            UserDisplay = creatorName,
            ClientMetadata = clientMetadata
        };

        try
        {
            var issueNumber = await CreateGithubIssue(issueType, description);
            ri.ReportSent = true;
            ri.ExternalId = issueNumber;
            _logger.LogInformation("GitHub issue #{IssueNumber} created for {IssueType} in {Owner}/{Repo}", issueNumber, issueType, _owner, _repo);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error recording issue in Github.");
        }
        
        try
        {
            await _reportedIssues.AddAsync(ri);
        }
        catch (DbUpdateException)
        {
            if (!await TryReplaceWebhookCopy(ri)) throw;
        }

        return ri;
    }

    /// <summary>Creates the GitHub issue for a report. Failures propagate to the caller.</summary>
    internal Task<int> CreateGithubIssue(IssueType issueType, string description)
        => _gitHelper.RecordIssue(_owner, _repo, "New " + issueType, description);

    /// <summary>
    /// Resolves a failed save caused by GitHub's webhook recording the same issue first. Keeps the given report,
    /// which has the reporter's details, and deletes the webhook's copy.
    /// </summary>
    /// <param name="issue">The report whose save failed. Its changes must still be pending.</param>
    /// <returns><c>false</c> if there is no such copy, so the save failed for another reason.</returns>
    internal async Task<bool> TryReplaceWebhookCopy(ReportedIssue issue)
    {
        if (issue.ExternalId is null) return false;

        var copy = await _reportedIssues
            .GetAll(i => i.ExternalId == issue.ExternalId && i.Id != issue.Id)
            .FirstOrDefaultAsync();
        if (copy is null) return false;

        // The failed save is still pending, so this saves both changes together.
        issue.Closed = copy.Closed;
        await _reportedIssues.DeleteAsync(copy);

        _logger.LogInformation("Resolved the failed save of GitHub issue #{IssueNumber}: a webhook had recorded it first.", issue.ExternalId);
        return true;
    }

    /// <summary>
    /// Updates the body of an existing issue on GitHub and persists the new description locally,
    /// keeping the local record and GitHub issue in sync. GitHub failures are logged but do not
    /// prevent the local record from being updated.
    /// </summary>
    /// <param name="issue">The issue to update. Must have an <see cref="ReportedIssue.ExternalId"/> to sync to GitHub.</param>
    /// <param name="newBody">The new description/body content.</param>
    /// <returns><c>true</c> if the GitHub issue was successfully updated; otherwise <c>false</c>.</returns>
    public async Task<bool> UpdateIssueBody(ReportedIssue issue, string newBody)
    {
        if(string.IsNullOrEmpty(newBody) 
           || !issue.ReportSent
           || issue.ExternalId == null)
            return false;
        
        var sent = false;
        try
        {
            await _gitHelper.UpdateIssueBody(_owner, _repo, issue.ExternalId.Value, newBody);
            sent = true;
            _logger.LogInformation("GitHub issue #{IssueNumber} body updated in {Owner}/{Repo}", issue.ExternalId.Value, _owner, _repo);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating issue body in Github.");
        }
        
        issue.Description = newBody;
        await _reportedIssues.UpdateAsync(issue);
        return sent;
    }
}