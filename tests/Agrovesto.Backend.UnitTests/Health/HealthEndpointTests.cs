using System.Net;
using System.Text.Json;
using Agrovesto.Backend.API.Extensions;
using Agrovesto.Backend.API.HealthChecks;
﻿using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Agrovesto.Backend.Infrastructure.DB;
using Microsoft.EntityFrameworkCore;

namespace Agrovesto.Backend.UnitTests.Health;

public class HealthEndpointTests
{
    [Fact]
    public async Task Liveness_DoesNotRunDatabaseReadinessCheck()
    {
        await using var app = await CreateApplicationAsync();
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = await ReadJsonAsync(response);
        Assert.Equal("Healthy", document.RootElement.GetProperty("status").GetString());
        Assert.DoesNotContain(
            document.RootElement.GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("name").GetString() == "database");
        Assert.Contains(
            document.RootElement.GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("name").GetString() == "liveness");
    }

    [Fact]
    public async Task Readiness_Returns503_WhenCriticalDatabaseCheckFails()
    {
        await using var app = await CreateApplicationAsync();
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var document = await ReadJsonAsync(response);
        Assert.Equal("Unhealthy", document.RootElement.GetProperty("status").GetString());
        Assert.Contains(
            document.RootElement.GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("name").GetString() == "database");
    }

    [Fact]
    public async Task Uptime_ReturnsServiceAndStartInformation_WithoutAuthentication()
    {
        await using var app = await CreateApplicationAsync();
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/health/uptime");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = await ReadJsonAsync(response);
        Assert.Equal("test-service", document.RootElement.GetProperty("service").GetString());
        Assert.True(document.RootElement.GetProperty("uptimeSeconds").GetDouble() >= 0);
        Assert.NotEqual(default, document.RootElement.GetProperty("startedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task CompatibilityHealthEndpoint_RunsAllRegisteredChecks()
    {
        await using var app = await CreateApplicationAsync();
        using var client = app.GetTestClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var document = await ReadJsonAsync(response);
        var names = document.RootElement.GetProperty("checks").EnumerateArray()
            .Select(check => check.GetProperty("name").GetString())
            .ToArray();
        Assert.Contains("database", names);
        Assert.Contains("liveness", names);
    }

    private static async Task<WebApplication> CreateApplicationAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing",
            ApplicationName = typeof(HealthEndpointTests).Assembly.GetName().Name
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Server=localhost;Database=health-tests;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=1"
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<DataContext>(options =>
            options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"),
                sql => sql.UseNetTopologySuite()));
        builder.Services.AddNomaosHealthChecks();

        var app = builder.Build();
        app.MapNomaosHealthChecks("test-service");
        await app.StartAsync();
        return app;
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(json);
    }
}
