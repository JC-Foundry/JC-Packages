using System.Security.Cryptography;
using JC.Core.Data;
using JC.Github.Data;
using JC.Github.Helpers;
using JC.Github.Models;
using JC.Github.Models.Options;
using JC.Github.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace JC.Github.Extensions;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> providing JC.Github service registration.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers all JC.Github services including <see cref="GitHelper"/>, <see cref="BugReportService"/>,
    /// webhook processing, the <see cref="IGithubDbContext"/> data context, and repository contexts
    /// for <see cref="ReportedIssue"/> and <see cref="IssueComment"/>.
    /// </summary>
    /// <typeparam name="TContext">The DbContext type implementing <see cref="IGithubDbContext"/>.</typeparam>
    /// <param name="services">The service collection to register services into.</param>
    /// <param name="configuration">The application configuration, used to resolve the GitHub App settings
    /// (<c>Github:AppId</c>, <c>Github:InstallationId</c>, <c>Github:PrivateKey</c>) or <c>Github:ApiKey</c>, and <c>Github:Secret</c>.
    /// The App settings are used when both are present.</param>
    /// <param name="configure">Optional callback to configure <see cref="GithubOptions"/>. Runs before internal
    /// post-configuration, so values such as <see cref="GithubOptions.EnableWebhooks"/> are finalised before
    /// the webhook secret is validated.</param>
    /// <returns>The service collection for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown if neither authentication method is configured, if the GitHub App settings are incomplete or the
    /// private key cannot be read, or if <c>Github:Secret</c> is missing when
    /// <see cref="GithubOptions.EnableWebhooks"/> is <c>true</c>.
    /// </exception>
    public static IServiceCollection AddGithub<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<GithubOptions>? configure = null)
        where TContext : DbContext, IDataDbContext, IGithubDbContext
    {
        var createGitHelper = ResolveAuthentication(configuration);

        // Configure options — consumer callback runs first so that
        // EnableWebhooks (and other values) are finalised before we
        // make decisions based on them in PostConfigure.
        var optionsBuilder = services.AddOptions<GithubOptions>();

        if (configure is not null)
            optionsBuilder.Configure(configure);

        var webhookSecret = configuration["Github:Secret"];
        optionsBuilder.PostConfigure(options =>
        {
            options.WebhookSecret = options.EnableWebhooks
                ? string.IsNullOrEmpty(webhookSecret)
                    ? throw new InvalidOperationException("Configuration value 'Github:Secret' not found.")
                    : webhookSecret
                : string.Empty;
        });

        // Core services
        services.TryAddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<GithubOptions>>().Value;
            return createGitHelper(options);
        });
        services.TryAddScoped<BugReportService>();
        services.TryAddScoped<IGithubDbContext>(sp => sp.GetRequiredService<TContext>());

        // Webhook services
        services.TryAddScoped<GithubWebhookService>();

        return services;
    }

    /// <summary>
    /// Configures <see cref="GithubBackgroundJobOptions"/> for <see cref="UnsentIssueRetryJob"/>.
    /// Only needed to override the defaults.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configure">Action to configure <see cref="GithubBackgroundJobOptions"/>.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection ConfigureGithubBackgroundJobs(this IServiceCollection services,
        Action<GithubBackgroundJobOptions> configure)
    {
        services.AddOptions<GithubBackgroundJobOptions>().Configure(configure);

        return services;
    }

    private static Func<GithubOptions, GitHelper> ResolveAuthentication(IConfiguration configuration)
    {
        const string appIdKey = "Github:AppId";
        const string installationIdKey = "Github:InstallationId";
        const string privateKeyKey = "Github:PrivateKey";
        const string apiKeyKey = "Github:ApiKey";

        string[] appKeys = [appIdKey, installationIdKey, privateKeyKey];
        var missing = appKeys.Where(key => string.IsNullOrWhiteSpace(configuration[key])).ToList();

        if (missing.Count == appKeys.Length)
        {
            var apiKey = configuration[apiKeyKey] ?? throw new InvalidOperationException(
                $"GitHub authentication is not configured. Set '{string.Join("', '", appKeys)}' for a GitHub App, or '{apiKeyKey}' for a personal access token.");
#pragma warning disable CS0618 // Still supported for applications that have not moved to a GitHub App.
            return options => new GitHelper(options, apiKey);
#pragma warning restore CS0618
        }

        if (missing.Count > 0)
            throw new InvalidOperationException(
                $"GitHub App authentication is incomplete. Missing configuration: '{string.Join("', '", missing)}'.");

        var appId = configuration[appIdKey]!.Trim();
        var installationId = configuration[installationIdKey]!.Trim();
        var privateKey = ReadPrivateKey(configuration[privateKeyKey]!, privateKeyKey);

        return options => new GitHelper(options,
            new GithubAppTokenProvider(options, appId, installationId, privateKey));
    }

    private static RSA ReadPrivateKey(string pem, string configurationKey)
    {
        var rsa = RSA.Create();
        try
        {
            // Single-line sources hold the line breaks as a literal \n.
            rsa.ImportFromPem(pem.Replace("\\n", "\n"));
            return rsa;
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            rsa.Dispose();
            throw new InvalidOperationException(
                $"Configuration value '{configurationKey}' is not a readable RSA private key in PEM format.", ex);
        }
    }
}
