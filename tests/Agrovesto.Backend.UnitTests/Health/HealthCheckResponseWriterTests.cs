using System.Text;
using System.Text.Json;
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

        Assert.StartsWith("application/json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        var json = await reader.ReadToEndAsync();

        // Assert on structure rather than literal casing: the writer serialises
        // whichever JsonSerializerOptions are registered for the application.
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(HealthStatus.Healthy, ParseStatus(root.GetProperty("status")));

        var check = Assert.Single(root.GetProperty("checks").EnumerateArray());
        Assert.Equal("database", check.GetProperty("name").GetString());
        Assert.Equal(HealthStatus.Healthy, ParseStatus(check.GetProperty("status")));
        Assert.Equal("Check passed", check.GetProperty("description").GetString());
        Assert.True(root.GetProperty("ready").GetBoolean());
        Assert.Equal("wallet-api", root.GetProperty("service").GetString());
        Assert.True(root.TryGetProperty("totalDurationMs", out _));
        Assert.True(root.TryGetProperty("uptimeSeconds", out _));
        Assert.True(check.TryGetProperty("durationMs", out _));
        Assert.False(check.TryGetProperty("data", out _));
    }

    private static HealthStatus ParseStatus(JsonElement element) =>
        element.ValueKind == JsonValueKind.Number
            ? (HealthStatus)element.GetInt32()
            : Enum.Parse<HealthStatus>(element.GetString()!, ignoreCase: true);
}
