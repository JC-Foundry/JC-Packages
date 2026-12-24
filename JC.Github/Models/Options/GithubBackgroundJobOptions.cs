namespace JC.Github.Models.Options;

/// <summary>
/// Configuration options for JC.Github background jobs.
/// </summary>
public class GithubBackgroundJobOptions
{
    /// <summary>Gets or sets whether <see cref="JC.Github.Services.UnsentIssueRetryJob"/> runs. Defaults to <c>true</c>.</summary>
    public bool EnableUnsentIssueRetryJob { get; set; } = true;

    /// <summary>Gets or sets how many days after being reported an issue is still retried. Defaults to 7; 0 means no limit.</summary>
    public ushort UnsentIssueRetryMaxAgeDays { get; set; } = 7;

    /// <summary>Gets or sets the maximum number of issues sent per run, not counting any GitHub rejects. Defaults to 50; 0 means no limit.</summary>
    public ushort UnsentIssueRetryChunkingValue { get; set; } = 50;
}
