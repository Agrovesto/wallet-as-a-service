using System.Reflection;
using Agrovesto.Backend.API.HealthChecks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.API.Extensions;

public static class HealthCheckExtensions
{
    public static IHealthChecksBuilder AddNomaosHealthChecks(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IApplicationUptime, ApplicationUptime>();

        return services.AddHealthChecks()
            .AddCheck<LivenessHealthCheck>(
                "liveness",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["live"])
            .AddCheck<DatabaseConnectivityHealthCheck>(
                "database",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["database", "critical"],
                timeout: TimeSpan.FromSeconds(10));
    }

    public static WebApplication MapNomaosHealthChecks(this WebApplication app, string serviceName)
    {
        // Health check endpoints have no authorization policy and are safe for probes.
        // Resolve uptime during startup so its start time is not the first probe time.
        _ = app.Services.GetRequiredService<IApplicationUptime>();

        var uptimeClock = app.Services.GetRequiredService<TimeProvider>();
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("live"),
            ResultStatusCodes = CreateStatusCodes(),
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        });

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("critical"),
            ResultStatusCodes = CreateStatusCodes(),
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        });

        // Preserve the existing aggregate endpoint for dashboards and backwards compatibility.
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResultStatusCodes = CreateStatusCodes(),
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        });

        app.MapGet("/health/uptime", (IApplicationUptime uptime, IHostEnvironment environment) =>
        {
            var currentUptime = uptime.GetUptime();

            return Results.Ok(new
            {
                status = "Healthy",
                service = serviceName,
                version = string.IsNullOrWhiteSpace(app.Configuration["ServiceVersion"])
                    ? Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown"
                    : app.Configuration["ServiceVersion"],
                environment = environment.EnvironmentName,
                deploymentEnvironment = string.IsNullOrWhiteSpace(app.Configuration["DeploymentEnvironment"])
                    ? environment.EnvironmentName
                    : app.Configuration["DeploymentEnvironment"],
                startedAt = uptime.StartedAt,
                uptime = currentUptime,
                uptimeSeconds = Math.Round(currentUptime.TotalSeconds, 3),
                timestamp = uptimeClock.GetUtcNow()
            });
        }).AllowAnonymous();

        return app;
    }

    private static IReadOnlyDictionary<HealthStatus, int> CreateStatusCodes() =>
        new Dictionary<HealthStatus, int>
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            [HealthStatus.Degraded] = StatusCodes.Status200OK,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
        };
}
