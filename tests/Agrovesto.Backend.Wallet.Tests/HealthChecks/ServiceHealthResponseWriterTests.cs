using Agrovesto.Backend.API.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.Wallet.Tests.HealthChecks;

/// <summary>
/// The probe payload is what an orchestrator, a dashboard and an on-call engineer all read,
/// so its shape is asserted directly rather than through HTTP.
/// </summary>
public class ServiceHealthResponseWriterTests
{
    private static HealthReportEntry Entry(
        HealthStatus status,
        TimeSpan duration,
        string? description = null,
        Exception? exception = null,
        IReadOnlyDictionary<string, object>? data = null,
        IEnumerable<string>? tags = null) =>
        new(status, description, duration, exception, data ?? new Dictionary<string, object>(), tags);

    // HealthReport derives its overall status from the entries (any Unhealthy wins, then
    // Degraded), so the status is implied by what is passed in rather than declared.
    private static ServiceHealthReport Build(params (string Name, HealthReportEntry Entry)[] entries) =>
        ServiceHealthResponseWriter.Build(
            new HealthReport(
                entries.ToDictionary(x => x.Name, x => x.Entry),
                TimeSpan.FromMilliseconds(12.34)),
            new ServiceRuntimeInfo("wallet"));

    [Fact]
    public void Includes_the_process_facts()
    {
        var model = Build(("sqlserver", Entry(HealthStatus.Healthy, TimeSpan.FromMilliseconds(3))));

        Assert.Equal("wallet", model.Service);
        Assert.Equal("Healthy", model.Status);
        Assert.False(string.IsNullOrWhiteSpace(model.Version));
        Assert.True(model.UptimeSeconds >= 0);
        Assert.Equal(12.3, model.TotalDurationMs);
    }

    [Fact]
    public void Projects_each_check()
    {
        var model = Build(
            ("sqlserver", Entry(HealthStatus.Healthy, TimeSpan.FromMilliseconds(3), "database is fine",
                data: new Dictionary<string, object> { ["server"] = "sql-01" }, tags: new[] { "ready", "database" })),
            ("distributed-cache", Entry(HealthStatus.Degraded, TimeSpan.FromMilliseconds(40), "cache is unreachable",
                exception: new TimeoutException("redis timed out"), tags: new[] { "ready", "cache" })));

        var database = Assert.Single(model.Checks, check => check.Name == "sqlserver");
        var cache = Assert.Single(model.Checks, check => check.Name == "distributed-cache");

        Assert.Equal("Healthy", database.Status);
        Assert.Equal(3.0, database.DurationMs);
        Assert.Equal(new[] { "ready", "database" }, database.Tags);
        Assert.Equal("sql-01", database.Data["server"]);

        Assert.Equal("Degraded", cache.Status);
        Assert.Equal("redis timed out", cache.Error);
        Assert.Equal("Degraded", model.Status);
    }

    [Fact]
    public void Preserves_the_overall_status()
    {
        var oneSecond = TimeSpan.FromSeconds(1);

        Assert.Equal("Healthy", Build(("check", Entry(HealthStatus.Healthy, oneSecond))).Status);
        Assert.Equal("Degraded", Build(("check", Entry(HealthStatus.Degraded, oneSecond))).Status);
        Assert.Equal("Unhealthy", Build(("check", Entry(HealthStatus.Unhealthy, oneSecond))).Status);
    }

    [Fact]
    public void Handles_a_check_without_tags_or_data()
    {
        var model = Build(("minimal", Entry(HealthStatus.Healthy, TimeSpan.FromMilliseconds(1))));

        var check = Assert.Single(model.Checks);
        Assert.Empty(check.Tags);
        Assert.Empty(check.Data);
        Assert.Null(check.Error);
    }
}
