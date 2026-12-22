using Agrovesto.Backend.Infrastructure.DB;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Agrovesto.Backend.API.Hosting;

/// <summary>
/// One-shot EF Core migration command used by EC2 deployment before a candidate container starts.
/// It uses the service's normal configuration providers (including Vault) and fails closed when a
/// migration fails or pending migrations remain after execution.
/// </summary>
public static class DatabaseMigrationRunner
{
    private const string MigrationArgument = "--migrate-database";

    public static bool TryGetDatabaseMigrationArguments(string[] args, out string[] applicationArgs)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (!args.Contains(MigrationArgument, StringComparer.OrdinalIgnoreCase))
        {
            applicationArgs = args;
            return false;
        }

        applicationArgs = args
            .Where(argument => !string.Equals(argument, MigrationArgument, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return true;
    }

    public static async Task ApplyPendingMigrationsAsync(string[] args, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        await using var app = NomaosMicroserviceHost.Build(args, serviceName, Array.Empty<string>());
        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<DataContext>().Database;

        await ApplyMigrationsIfPendingAsync(
            () => database.GetPendingMigrationsAsync(),
            () => database.MigrateAsync(),
            app.Logger,
            serviceName);
    }

    /// <summary>
    /// Applies pending migrations and verifies the database is fully up to date.
    /// Delegate inputs keep this orchestration independently testable without a live SQL Server.
    /// </summary>
    public static async Task ApplyMigrationsIfPendingAsync(
        Func<Task<IEnumerable<string>>> getPendingMigrationsAsync,
        Func<Task> migrateAsync,
        ILogger logger,
        string serviceName)
    {
        ArgumentNullException.ThrowIfNull(getPendingMigrationsAsync);
        ArgumentNullException.ThrowIfNull(migrateAsync);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var pending = (await getPendingMigrationsAsync()).ToArray();
        if (pending.Length == 0)
        {
            logger.LogInformation(
                "No pending EF Core migrations for {ServiceName}; skipping migration step.",
                serviceName);
            return;
        }

        logger.LogInformation(
            "Applying {MigrationCount} pending EF Core migrations for {ServiceName}: {Migrations}",
            pending.Length,
            serviceName,
            pending);

        await migrateAsync();

        var remaining = (await getPendingMigrationsAsync()).ToArray();
        if (remaining.Length > 0)
        {
            throw new InvalidOperationException(
                $"EF Core migration execution left {remaining.Length} pending migration(s): {string.Join(", ", remaining)}");
        }

        logger.LogInformation("EF Core migrations completed successfully for {ServiceName}.", serviceName);
    }
}
