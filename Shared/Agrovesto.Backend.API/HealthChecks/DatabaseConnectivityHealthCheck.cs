using Agrovesto.Backend.Infrastructure.DB;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.API.HealthChecks;

public sealed class DatabaseConnectivityHealthCheck : IHealthCheck
{
    private readonly DataContext _dbContext;

    public DatabaseConnectivityHealthCheck(DataContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await _dbContext.Database.CanConnectAsync(cancellationToken);

            return canConnect
                ? HealthCheckResult.Healthy("Database is reachable.")
                : HealthCheckResult.Unhealthy("Database is not reachable.");
        }
        catch (Exception exception)
        {
            return new HealthCheckResult(
                context.Registration.FailureStatus,
                "Database is not reachable.",
                exception);
        }
    }
}
