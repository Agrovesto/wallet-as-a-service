using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.API.HealthChecks;

public static class HealthCheckResponseWriter
{
    public static Task WriteResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";

        var uptimeSeconds = context.RequestServices.GetService<IApplicationUptime>()?
            .GetUptime().TotalSeconds;

        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            ready = report.Status != HealthStatus.Unhealthy,
            service = Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME") ?? "wallet",
            timestamp = DateTimeOffset.UtcNow,
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            uptimeSeconds = uptimeSeconds is null ? (double?)null : Math.Round(uptimeSeconds.Value, 2),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                description = entry.Value.Status == HealthStatus.Healthy
                    ? "Check passed"
                    : "Check requires attention",
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 2)
            })
        });
    }
}
