using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JC.Core.Services.DataRepositories;

/// <summary>
/// Unit of work implementation providing thread-safe repository caching and transaction management.
/// </summary>
public class RepositoryManager : IRepositoryManager, IDisposable, IAsyncDisposable
{
    private readonly DbContext _context;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<RepositoryManager> _logger;
    private readonly ConcurrentDictionary<Type, object> _repositories = new();
    private readonly ConcurrentDictionary<Type, RepositoryManager> _boundManagers = new();
    private IDbContextTransaction? _currentTransaction;
    private bool _hadUnsavedChanges;

    // How many callers share the current transaction. Only the outermost ends it.
    private int _transactionDepth;

    // Set when an inner caller rolls back, so the outer one cannot commit half the work.
    private bool _mustRollBack;
    
    // For<TContext>() is generic-only; cache the closed method per managed context type.
    private static readonly ConcurrentDictionary<Type, MethodInfo> ForMethods = new();

    // GetMethod(nameof(For)) is ambiguous — For<T>() and For(Type) share a name.
    private static readonly MethodInfo ForDefinition = typeof(IRepositoryManager)
        .GetMethods()
        .Single(m => m.Name == nameof(IRepositoryManager.For) && m.IsGenericMethodDefinition);

    public RepositoryManager(DbContext context, 
        IServiceProvider serviceProvider,
        ILogger<RepositoryManager> logger)
    {
        _context = context;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public IRepositoryContext<T> GetRepository<T>() where T : class
    {
        var type = typeof(T);
        
        return (IRepositoryContext<T>)_repositories.GetOrAdd(type, _ =>
            new RepositoryContext<T>(_context, _serviceProvider, 
                _serviceProvider.GetRequiredService<ILogger<RepositoryContext<T>>>()));
    }

    public IRepositoryManager For<T>() where T : DbContext
    {
        //Already bound to this context — hand back the same manager so callers share its transaction.
        if (typeof(T) == _context.GetType()) return this;

        return _boundManagers.GetOrAdd(typeof(T),
            _ => new RepositoryManager(_serviceProvider.GetRequiredService<T>(), _serviceProvider, _logger));
    }

    public IRepositoryManager For(Type contextType)
    {
        if (!typeof(DbContext).IsAssignableFrom(contextType))
            throw new ArgumentException($"{contextType} is not a {nameof(DbContext)}.", nameof(contextType));

        try
        {
            var forMethod = ForMethods.GetOrAdd(contextType, t => ForDefinition.MakeGenericMethod(t));
            return (IRepositoryManager)forMethod.Invoke(this, null)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            _logger.LogError(ex.InnerException, "Error creating repository manager for context type {ContextType}", contextType);
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw; //Unreachable — keeps the compiler happy.
        }
    }


    public async Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_currentTransaction != null)
        {
            _transactionDepth++;
            return _currentTransaction;
        }

        _hadUnsavedChanges = _context.ChangeTracker.HasChanges();
        _currentTransaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        _transactionDepth = 1;
        _mustRollBack = false;
        return _currentTransaction;
    }

    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_currentTransaction == null)
            throw new InvalidOperationException("No transaction has been started.");

        if (_mustRollBack)
            throw new InvalidOperationException("The transaction cannot be committed because a nested use of it was rolled back.");

        await _context.SaveChangesAsync(cancellationToken);

        if (_transactionDepth > 1)
        {
            _transactionDepth--;
            return;
        }

        await _currentTransaction.CommitAsync(cancellationToken);
        await _currentTransaction.DisposeAsync();
        _currentTransaction = null;
    }

    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_currentTransaction == null)
            throw new InvalidOperationException("No transaction has been started.");

        if (_transactionDepth > 1)
        {
            // The transaction stays open until the outermost caller ends it, so nothing saved in between escapes the rollback.
            _transactionDepth--;
            _mustRollBack = true;
            _context.ChangeTracker.Clear();
            return;
        }

        try
        {
            // Not the caller's token: a cancelled request must still roll back.
            await _currentTransaction.RollbackAsync(CancellationToken.None);
        }
        finally
        {
            // Left tracked, the failed changes would be saved again by the next save.
            _context.ChangeTracker.Clear();

            if (_hadUnsavedChanges)
                _logger.LogWarning("Rolling back on {ContextType} also dropped changes that were waiting to be saved before the transaction began.",
                    _context.GetType().Name);

            var transaction = _currentTransaction;
            _currentTransaction = null;
            await transaction.DisposeAsync();
        }
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.SaveChangesAsync(cancellationToken);
    }

    private void WarnIfTransactionOpen()
    {
        if (_currentTransaction != null)
            _logger.LogWarning("A transaction on {ContextType} was never committed or rolled back, so its changes were not saved. Each BeginTransactionAsync needs its own commit or rollback.",
                _context.GetType().Name);
    }

    public void Dispose()
    {
        WarnIfTransactionOpen();
        _currentTransaction?.Dispose();
        _currentTransaction = null;

        foreach (var manager in _boundManagers.Values)
            manager.Dispose();
        _boundManagers.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        WarnIfTransactionOpen();
        if (_currentTransaction != null)
        {
            await _currentTransaction.DisposeAsync();
            _currentTransaction = null;
        }

        foreach (var manager in _boundManagers.Values)
            await manager.DisposeAsync();
        _boundManagers.Clear();
    }
}
