using JC.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace JC.Communication.Email.Services;

/// <summary>
/// Retries failed emails in the application's own database.
/// </summary>
public class EmailRetryJob(EmailRetryService retryService) : EmailRetryJob<DbContext>(retryService);

/// <summary>
/// Retries failed emails in <typeparamref name="TContext"/>'s database, then deletes stored bodies that are no
/// longer needed. Uses the settings and sender of the application running it.
/// </summary>
/// <typeparam name="TContext">The DbContext holding the email logs.</typeparam>
public class EmailRetryJob<TContext>(EmailRetryService retryService) : IBackgroundJob
    where TContext : DbContext
{
    /// <summary>
    /// Runs the retries, then the clean-up.
    /// </summary>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (await retryService.RetryDueAsync<TContext>(cancellationToken))
            await retryService.RemoveUnneededContentAsync<TContext>(cancellationToken);
    }
}
