using Agrovesto.Backend.API.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Agrovesto.Backend.UnitTests;

public class DatabaseMigrationRunnerTests
{
    private static readonly NullLogger<DatabaseMigrationRunnerTests> Logger =
        NullLogger<DatabaseMigrationRunnerTests>.Instance;

    [Fact]
    public void TryGetDatabaseMigrationArguments_WithoutMigrationFlag_PreservesArguments()
    {
        string[] args = ["--environment", "Production", "--urls", "http://+:8080"];

        var shouldMigrate = DatabaseMigrationRunner.TryGetDatabaseMigrationArguments(args, out var applicationArgs);

        Assert.False(shouldMigrate);
        Assert.Same(args, applicationArgs);
    }

    [Fact]
    public void TryGetDatabaseMigrationArguments_WithMigrationFlag_RemovesOnlyThatFlag()
    {
        string[] args = ["--environment", "Production", "--migrate-database", "--urls", "http://+:8080"];

        var shouldMigrate = DatabaseMigrationRunner.TryGetDatabaseMigrationArguments(args, out var applicationArgs);

        Assert.True(shouldMigrate);
        Assert.Equal(["--environment", "Production", "--urls", "http://+:8080"], applicationArgs);
    }

    [Fact]
    public void TryGetDatabaseMigrationArguments_MigrationFlagIsCaseInsensitive()
    {
        var shouldMigrate = DatabaseMigrationRunner.TryGetDatabaseMigrationArguments(
            ["--MIGRATE-DATABASE"],
            out var applicationArgs);

        Assert.True(shouldMigrate);
        Assert.Empty(applicationArgs);
    }

    [Fact]
    public void TryGetDatabaseMigrationArguments_NullArguments_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            DatabaseMigrationRunner.TryGetDatabaseMigrationArguments(null!, out _));
    }

    [Fact]
    public async Task ApplyMigrationsIfPendingAsync_NoPendingMigrations_SkipsMigration()
    {
        var pendingReads = 0;
        var migrationCalls = 0;

        await DatabaseMigrationRunner.ApplyMigrationsIfPendingAsync(
            () =>
            {
                pendingReads++;
                return Task.FromResult<IEnumerable<string>>(Array.Empty<string>());
            },
            () =>
            {
                migrationCalls++;
                return Task.CompletedTask;
            },
            Logger,
            "wallet");

        Assert.Equal(1, pendingReads);
        Assert.Equal(0, migrationCalls);
    }

    [Fact]
    public async Task ApplyMigrationsIfPendingAsync_PendingMigrations_AppliesAndVerifiesThem()
    {
        var pendingReads = 0;
        var migrationCalls = 0;

        await DatabaseMigrationRunner.ApplyMigrationsIfPendingAsync(
            () =>
            {
                pendingReads++;
                IEnumerable<string> pending = pendingReads == 1
                    ? ["20261201_AddWalletLedger"]
                    : Array.Empty<string>();
                return Task.FromResult(pending);
            },
            () =>
            {
                migrationCalls++;
                return Task.CompletedTask;
            },
            Logger,
            "wallet");

        Assert.Equal(2, pendingReads);
        Assert.Equal(1, migrationCalls);
    }

    [Fact]
    public async Task ApplyMigrationsIfPendingAsync_RemainingMigrations_FailsClosed()
    {
        var pendingReads = 0;
        var migrationCalls = 0;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DatabaseMigrationRunner.ApplyMigrationsIfPendingAsync(
                () =>
                {
                    pendingReads++;
                    return Task.FromResult<IEnumerable<string>>(["20261201_AddWalletLedger"]);
                },
                () =>
                {
                    migrationCalls++;
                    return Task.CompletedTask;
                },
                Logger,
                "wallet"));

        Assert.Contains("20261201_AddWalletLedger", exception.Message);
        Assert.Equal(2, pendingReads);
        Assert.Equal(1, migrationCalls);
    }

    [Fact]
    public async Task ApplyMigrationsIfPendingAsync_MigrationFailure_PropagatesException()
    {
        var pendingReads = 0;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DatabaseMigrationRunner.ApplyMigrationsIfPendingAsync(
                () =>
                {
                    pendingReads++;
                    return Task.FromResult<IEnumerable<string>>(["20261201_AddWalletLedger"]);
                },
                () => Task.FromException(new InvalidOperationException("database migration failed")),
                Logger,
                "wallet"));

        Assert.Equal("database migration failed", exception.Message);
        Assert.Equal(1, pendingReads);
    }
}
