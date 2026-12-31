using JC.Core.Models;
using JC.Core.Models.Auditing;
using JC.Core.Models.Options;
using JC.Core.Services.DataRepositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JC.Core.Services;

public class AuditCleanupJob(IRepositoryManager repos,
    IOptions<CoreBackgroundJobOptions> options,
    ILogger<AuditCleanupJob<DbContext>> logger)
    : AuditCleanupJob<DbContext>(repos, options, logger)
{
}


public class AuditCleanupJob<TContext> : IBackgroundJob
    where TContext : DbContext
{
    private readonly IRepositoryContext<AuditEntry> _audits;
    private readonly ILogger<AuditCleanupJob<TContext>> _logger;
    private readonly CoreBackgroundJobOptions _options;

    public AuditCleanupJob(IRepositoryManager repos,
        IOptions<CoreBackgroundJobOptions> options,
        ILogger<AuditCleanupJob<TContext>> logger)
    {
        _audits = repos.For<TContext>().GetRepository<AuditEntry>();
        _logger = logger;
        _options = options.Value;
    }
    
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.EnableAuditCleanupJob)
        {
            _logger.LogDebug("Audit cleanup job is disabled.");
            return;
        }

        var cutoff = DateTime.UtcNow.AddMonths(-_options.AuditRetentionMonths);
        var expired = _audits.GetAll(a => a.AuditDate < cutoff);

        // Zero means no limit.
        var limit = _options.AuditCleanupChunkingValue > 0 ? _options.AuditCleanupChunkingValue : int.MaxValue;

        // Retention is applied before the limit. The other way round, a run can find nothing to delete.
        var entriesToRemove = _options.RetentionRecordsPerTable
            ? await GetRemovablePerTable(expired, limit, cancellationToken)
            : await GetRemovable(expired, await expired.CountAsync(cancellationToken), limit, cancellationToken);

        if (entriesToRemove.Count == 0)
        {
            _logger.LogInformation("No audit entries to delete.");
            return;
        }

        await _audits.DeleteRangeAsync(entriesToRemove, cancellationToken: cancellationToken);
        _logger.LogInformation("Deleted {Count} audit entries.", entriesToRemove.Count);
    }

    private async Task<List<AuditEntry>> GetRemovablePerTable(IQueryable<AuditEntry> expired, int limit,
        CancellationToken cancellationToken)
    {
        var tables = await expired
            .GroupBy(a => a.TableName)
            .Select(g => new { TableName = g.Key, Count = g.Count() })
            .Where(t => t.Count > _options.MinimumRetentionRecords)
            .OrderByDescending(t => t.Count)
            .ToListAsync(cancellationToken);

        var entries = new List<AuditEntry>();
        foreach (var table in tables)
        {
            if (entries.Count >= limit)
                break;

            entries.AddRange(await GetRemovable(expired.Where(a => a.TableName == table.TableName),
                table.Count, limit - entries.Count, cancellationToken));
        }

        return entries;
    }

    /// <summary>
    /// Gets the oldest entries, leaving the newest <see cref="CoreBackgroundJobOptions.MinimumRetentionRecords"/>.
    /// </summary>
    private async Task<List<AuditEntry>> GetRemovable(IQueryable<AuditEntry> expired, int count, int limit,
        CancellationToken cancellationToken)
    {
        var removable = Math.Min(count - _options.MinimumRetentionRecords, limit);
        if (removable <= 0)
            return [];

        return await expired
            .OrderBy(a => a.AuditDate)
            .Take(removable)
            .ToListAsync(cancellationToken);
    }
}
