using System.Text;
using Agrovesto.Backend.API.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.UnitTests.Health;

public class HealthCheckResponseWriterTests
{
    [Fact]
    public async Task WriteResponseAsync_WritesJsonHealthReport()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var entries = new Dictionary<string, HealthReportEntry>
        {
            ["database"] = new(
                HealthStatus.Healthy,
                "Database is reachable",
                TimeSpan.FromMilliseconds(12),
                exception: null,
                data: null)
        };
        var report = new HealthReport(entries, TimeSpan.FromMilliseconds(12));

        await HealthCheckResponseWriter.WriteResponseAsync(context, report);

        Assert.Equal("application/json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        var json = await reader.ReadToEndAsync();
        // The writer uses WriteAsJsonAsync, which emits camelCase property names
        // and camelCase enum values.
        Assert.Contains("\"status\":\"healthy\"", json);
        Assert.Contains("\"name\":\"database\"", json);
        Assert.Contains("Database is reachable", json);
    }
}
