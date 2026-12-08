using System.Reflection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.API.HealthChecks
{
    /// <summary>
    /// Immutable facts about the running process: what it is, which build it is and when it
    /// started. Registered as a singleton so uptime is measured from process start rather than
    /// from the first probe.
    /// </summary>
    public sealed class ServiceRuntimeInfo
    {
        public ServiceRuntimeInfo(string serviceName)
        {
            ServiceName = serviceName;
            StartedAt = DateTimeOffset.UtcNow;
            Version = ResolveVersion();
        }

        public string ServiceName { get; }

        public DateTimeOffset StartedAt { get; }

        public string Version { get; }

        public TimeSpan Uptime => DateTimeOffset.UtcNow - StartedAt;

        private static string ResolveVersion()
        {
            var assembly = Assembly.GetEntryAssembly() ?? typeof(ServiceRuntimeInfo).Assembly;

            var informational = assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion;

            if (!string.IsNullOrWhiteSpace(informational))
                return informational!;

            return assembly.GetName().Version?.ToString() ?? "unknown";
        }
    }

    /// <summary>
    /// Proves the distributed cache can be written to and read back.
    /// </summary>
    /// <remarks>
    /// Reported as <see cref="HealthStatus.Degraded"/> rather than Unhealthy on purpose: the
    /// wallet keeps serving when the cache is down. <c>CafeOneWalletService</c> falls back to
    /// the provider when the bank-list cache fails, and <c>UserWalletController</c> does not
    /// touch the cache at all. Pulling the instance out of rotation would turn a slow cache
    /// into a wallet outage.
    /// </remarks>
    public sealed class DistributedCacheHealthCheck : IHealthCheck
    {
        private static readonly TimeSpan ProbeTtl = TimeSpan.FromSeconds(30);

        private readonly IDistributedCache _cache;
        private readonly ILogger<DistributedCacheHealthCheck> _logger;

        public DistributedCacheHealthCheck(IDistributedCache cache, ILogger<DistributedCacheHealthCheck> logger)
        {
            _cache = cache;
            _logger = logger;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var key = $"health:cache:{Guid.NewGuid():N}";
            var expected = DateTimeOffset.UtcNow.ToString("O");

            var data = new Dictionary<string, object>
            {
                ["provider"] = _cache.GetType().Name
            };

            try
            {
                await _cache.SetStringAsync(
                    key,
                    expected,
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ProbeTtl },
                    cancellationToken);

                var actual = await _cache.GetStringAsync(key, cancellationToken);

                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                {
                    return HealthCheckResult.Degraded(
                        "The distributed cache accepted a write but did not return it.",
                        data: data);
                }

                return HealthCheckResult.Healthy("The distributed cache round-tripped a probe value.", data);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Distributed cache health probe failed for {Provider}", data["provider"]);

                return HealthCheckResult.Degraded("The distributed cache is unreachable.", exception, data);
            }
        }
    }

    /// <summary>
    /// Fails readiness when a setting the service cannot run without is absent. Checks key
    /// names only - values are never logged or returned, so this cannot leak a secret.
    /// </summary>
    public sealed class RequiredConfigurationHealthCheck(IConfiguration configuration) : IHealthCheck
    {
        public static readonly IReadOnlyList<string> DefaultRequiredKeys = new[]
        {
            "ConnectionStrings:DefaultConnection",
            "Jwt:Key",
            "Jwt:Issuer",
            "Jwt:Audience"
        };

        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var missing = DefaultRequiredKeys
                .Where(key => string.IsNullOrWhiteSpace(configuration[key]))
                .ToArray();

            if (missing.Length > 0)
            {
                var data = new Dictionary<string, object> { ["missing"] = missing };

                return Task.FromResult(HealthCheckResult.Unhealthy(
                    $"{missing.Length} required setting(s) are missing: {string.Join(", ", missing)}.",
                    data: data));
            }

            return Task.FromResult(HealthCheckResult.Healthy("All required settings are present."));
        }
    }

    /// <summary>
    /// The wire shape of a health response. Built separately from the HTTP write so the payload
    /// can be asserted without spinning up a server.
    /// </summary>
    public sealed record ServiceHealthReport(
        string Service,
        string Status,
        string Version,
        DateTimeOffset StartedAtUtc,
        double UptimeSeconds,
        TimeSpan Uptime,
        double TotalDurationMs,
        IReadOnlyList<ServiceHealthEntry> Checks);

    public sealed record ServiceHealthEntry(
        string Name,
        string Status,
        double DurationMs,
        IReadOnlyList<string> Tags,
        string? Description,
        string? Error,
        IReadOnlyDictionary<string, object> Data);

    public static class ServiceHealthResponseWriter
    {
        /// <summary>
        /// Projects a <see cref="HealthReport"/> plus process facts into the response model.
        /// </summary>
        public static ServiceHealthReport Build(HealthReport report, ServiceRuntimeInfo runtime) =>
            new(
                Service: runtime.ServiceName,
                Status: report.Status.ToString(),
                Version: runtime.Version,
                StartedAtUtc: runtime.StartedAt,
                UptimeSeconds: Math.Round(runtime.Uptime.TotalSeconds, 1),
                Uptime: runtime.Uptime,
                TotalDurationMs: Math.Round(report.TotalDuration.TotalMilliseconds, 1),
                Checks: report.Entries
                    .Select(entry => new ServiceHealthEntry(
                        Name: entry.Key,
                        Status: entry.Value.Status.ToString(),
                        DurationMs: Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                        Tags: entry.Value.Tags?.ToArray() ?? Array.Empty<string>(),
                        Description: entry.Value.Description,
                        Error: entry.Value.Exception?.Message,
                        Data: entry.Value.Data ?? new Dictionary<string, object>()))
                    .ToArray());

        public static Task WriteAsync(HttpContext context, HealthReport report)
        {
            var runtime = context.RequestServices.GetRequiredService<ServiceRuntimeInfo>();

            // Health answers must never be cached by a proxy: the whole point is that the next
            // request sees the current state.
            context.Response.Headers["Cache-Control"] = "no-store, no-cache";

            return context.Response.WriteAsJsonAsync(Build(report, runtime), context.RequestAborted);
        }
    }

    public static class ServiceHealthEndpoints
    {
        private static readonly Dictionary<HealthStatus, int> StatusCodesByHealth = new()
        {
            [HealthStatus.Healthy] = Microsoft.AspNetCore.Http.StatusCodes.Status200OK,
            // A degraded dependency must not pull the instance out of rotation.
            [HealthStatus.Degraded] = Microsoft.AspNetCore.Http.StatusCodes.Status200OK,
            [HealthStatus.Unhealthy] = Microsoft.AspNetCore.Http.StatusCodes.Status503ServiceUnavailable
        };

        /// <summary>
        /// Maps the health surface a wallet service exposes:
        /// <c>/health/live</c>, <c>/health/ready</c>, <c>/health</c> and <c>/health/uptime</c>.
        /// </summary>
        /// <remarks>
        /// The split matters. Liveness must never touch a dependency - if it did, a database
        /// blip would make the orchestrator kill healthy processes and cascade. Readiness runs
        /// only the checks tagged <c>ready</c>, so a partial dependency failure takes the
        /// instance out of rotation instead of killing it.
        /// </remarks>
        public static WebApplication MapServiceHealth(this WebApplication app, string serviceName)
        {
            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                // No predicates: nothing is executed. "Is this process able to answer HTTP?"
                Predicate = _ => false,
                ResultStatusCodes = StatusCodesByHealth,
                ResponseWriter = ServiceHealthResponseWriter.WriteAsync
            }).AllowAnonymous();

            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains("ready"),
                ResultStatusCodes = StatusCodesByHealth,
                ResponseWriter = ServiceHealthResponseWriter.WriteAsync
            }).AllowAnonymous();

            // Full report, every registered check - useful for dashboards and on-call.
            app.MapHealthChecks("/health", new HealthCheckOptions
            {
                ResultStatusCodes = StatusCodesByHealth,
                ResponseWriter = ServiceHealthResponseWriter.WriteAsync
            }).AllowAnonymous();

            app.MapGet("/health/uptime", (ServiceRuntimeInfo runtime) => Results.Ok(new
            {
                service = runtime.ServiceName,
                version = runtime.Version,
                startedAtUtc = runtime.StartedAt,
                uptimeSeconds = Math.Round(runtime.Uptime.TotalSeconds, 1),
                uptime = runtime.Uptime
            })).AllowAnonymous();

            app.Logger.LogInformation(
                "Health endpoints for {ServiceName}: /health/live, /health/ready, /health, /health/uptime",
                serviceName);

            return app;
        }
    }
}
