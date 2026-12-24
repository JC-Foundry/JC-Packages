using Flurl.Http;
using JC.Github.Models.Options;
using JC.Github.Models.Responses;
using JC.Github.Services;
using Microsoft.AspNetCore.Http;

namespace JC.Github.Helpers;

/// <summary>
/// HTTP client wrapper for the GitHub REST API, configured from <see cref="GithubOptions"/>.
/// </summary>
public class GitHelper
{
    private readonly FlurlClient _client;
    private readonly GithubAppTokenProvider? _appTokens;

    /// <summary>Creates a client that authenticates with a personal access token.</summary>
    /// <param name="options">Options providing API URL, version, and user agent.</param>
    /// <param name="apiKey">The GitHub API key (personal access token) used for authentication.</param>
    [Obsolete("Personal access tokens are deprecated. Authenticate as a GitHub App by setting Github:AppId, Github:InstallationId and Github:PrivateKey, and register with AddGithub.", error: false)]
    public GitHelper(GithubOptions options, string apiKey)
    {
        _client = CreateClient(options).WithHeader("Authorization", "Bearer " + apiKey);
    }

    /// <summary>Creates a client that authenticates as a GitHub App installation.</summary>
    internal GitHelper(GithubOptions options, GithubAppTokenProvider appTokens)
    {
        _client = CreateClient(options);
        _appTokens = appTokens;
    }

    /// <summary>
    /// Creates a new issue in the specified GitHub repository.
    /// </summary>
    /// <param name="owner">The username or organisation name of the repository owner.</param>
    /// <param name="repo">The name of the repository where the issue will be created.</param>
    /// <param name="title">The title of the issue to be created.</param>
    /// <param name="desc">The description or body content of the issue.</param>
    /// <returns>The issue number of the newly created issue.</returns>
    public async Task<int> RecordIssue(string owner, string repo, string title, string desc)
    {
        var response = await SendAsync(
                request => request.PostJsonAsync(new
                {
                    title,
                    body=desc
                }),
                "repos", owner, repo, "issues")
            .ReceiveJson<NewIssueResponse>();
        return response.Number;
    }

    /// <summary>
    /// Updates the body of an existing issue in the specified GitHub repository.
    /// </summary>
    /// <param name="owner">The username or organisation name of the repository owner.</param>
    /// <param name="repo">The name of the repository containing the issue.</param>
    /// <param name="issueNumber">The number of the issue to update.</param>
    /// <param name="body">The new body content for the issue.</param>
    public async Task UpdateIssueBody(string owner, string repo, int issueNumber, string body)
    {
        await SendAsync(
            request => request.PatchJsonAsync(new
            {
                body
            }),
            "repos", owner, repo, "issues", issueNumber);
    }

    internal static FlurlClient CreateClient(GithubOptions options)
        => new FlurlClient(options.GithubApiUrl)
            .WithHeader("X-GitHub-Api-Version", options.GithubApiVersion)
            .WithHeader("User-Agent", options.GitHelperUserAgent)
            .WithTimeout(TimeSpan.FromSeconds(30));

    private async Task<IFlurlResponse> SendAsync(Func<IFlurlRequest, Task<IFlurlResponse>> send, params object[] path)
    {
        if (_appTokens is null) return await send(_client.Request(path));

        var token = await _appTokens.GetTokenAsync();
        try
        {
            return await send(_client.Request(path).WithOAuthBearerToken(token));
        }
        catch (FlurlHttpException ex) when (ex.StatusCode == StatusCodes.Status401Unauthorized)
        {
            // The token was revoked early. A 401 means nothing was changed, so one retry is safe.
            await _appTokens.InvalidateAsync(token);
            token = await _appTokens.GetTokenAsync();
            return await send(_client.Request(path).WithOAuthBearerToken(token));
        }
    }
}