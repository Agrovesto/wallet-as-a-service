using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.API.HealthChecks;

public static class HealthCheckResponseWriter
{
    public static Task WriteResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";

        var configuration = context.RequestServices?.GetService<IConfiguration>();
        var environment = context.RequestServices?.GetService<IHostEnvironment>();
        var uptime = context.RequestServices?.GetService<IApplicationUptime>()?.GetUptime().TotalSeconds ?? 0d;
        var serviceName = Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME")
            ?? configuration?["OTEL_SERVICE_NAME"]
            ?? "wallet-api";
        var serviceVersion = Environment.GetEnvironmentVariable("OTEL_SERVICE_VERSION")
            ?? configuration?["OTEL_SERVICE_VERSION"]
            ?? "unknown";

        return context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            ready = report.Status != HealthStatus.Unhealthy,
            service = serviceName,
            version = serviceVersion,
            environment = environment?.EnvironmentName
                ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                ?? "Unknown",
            timestamp = DateTimeOffset.UtcNow.ToString("O"),
            uptimeSeconds = Math.Round(uptime, 3),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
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
