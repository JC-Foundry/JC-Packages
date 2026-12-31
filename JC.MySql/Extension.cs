using JC.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JC.MySql;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> providing MySQL database registration.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the default <see cref="DataDbContext"/> with the MySQL provider.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configuration">The application configuration, used to resolve the connection string.</param>
    /// <param name="migrationsAssembly">The assembly name containing EF Core migrations.</param>
    /// <param name="connectionStringName">The connection string name in configuration. Defaults to <c>"DefaultConnection"</c>.</param>
    /// <param name="mySqlOptions">Optional callback to configure MySQL-specific options.</param>
    /// <param name="addHealthCheck">Whether to register a MySQL health check. Defaults to <c>false</c>.</param>
    /// <returns>The service collection for chaining.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the connection string is not found.</exception>
    public static IServiceCollection AddMySqlDatabase(
        this IServiceCollection services,
        IConfiguration configuration,
        string migrationsAssembly,
        string connectionStringName = "DefaultConnection",
        Action<MySqlDbContextOptionsBuilder>? mySqlOptions = null,
        bool addHealthCheck = false)
    {
        services.AddMySqlDatabase<DataDbContext>(configuration, migrationsAssembly, connectionStringName, mySqlOptions, addHealthCheck);
        return services;
    }

    /// <summary>
    /// Registers the specified <typeparamref name="TContext"/> with the MySQL provider (Microting, Pomelo's successor).
    /// Detects the MySQL server version on first use, then keeps it until the application restarts.
    /// </summary>
    /// <typeparam name="TContext">The DbContext type implementing <see cref="IDataDbContext"/>.</typeparam>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configuration">The application configuration, used to resolve the connection string.</param>
    /// <param name="migrationsAssembly">The assembly name containing EF Core migrations.</param>
    /// <param name="connectionStringName">The connection string name in configuration. Defaults to <c>"DefaultConnection"</c>.</param>
    /// <param name="mySqlOptions">Optional callback to configure MySQL-specific options.</param>
    /// <param name="addHealthCheck">Whether to register a MySQL health check. Defaults to <c>false</c>.</param>
    /// <returns>The service collection for chaining.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the connection string is not found.</exception>
    public static IServiceCollection AddMySqlDatabase<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string migrationsAssembly,
        string connectionStringName = "DefaultConnection",
        Action<MySqlDbContextOptionsBuilder>? mySqlOptions = null,
        bool addHealthCheck = false)
        where TContext : DbContext, IDataDbContext
    {
        var connectionString = configuration.GetConnectionString(connectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{connectionStringName}' not found.");

        // Detection opens a new connection, so do it once. PublicationOnly means a failure is retried, not kept.
        var serverVersion = new Lazy<ServerVersion>(
            () => ServerVersion.AutoDetect(connectionString), LazyThreadSafetyMode.PublicationOnly);

        services.AddDbContext<TContext>(options =>
            options.UseMySql(connectionString, serverVersion.Value, mysql =>
            {
                mysql.MigrationsAssembly(migrationsAssembly);
                mySqlOptions?.Invoke(mysql);
            }));

        if (addHealthCheck)
            services.AddHealthChecks().AddMySql(connectionString, name: "mysql");

        return services;
    }
}
