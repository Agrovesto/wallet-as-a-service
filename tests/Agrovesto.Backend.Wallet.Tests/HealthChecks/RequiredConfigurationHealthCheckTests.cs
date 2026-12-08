using Agrovesto.Backend.API.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.Wallet.Tests.HealthChecks;

/// <summary>
/// A service that starts without a JWT key or a connection string is not ready - it will fail
/// on the first request instead of at deploy time. This check moves that failure into the
/// readiness probe, and only ever reports setting *names*.
/// </summary>
public class RequiredConfigurationHealthCheckTests
{
    private static IConfiguration Configuration(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(x => x.Key, x => x.Value))
            .Build();

    private static HealthCheckContext Context() => new()
    {
        Registration = new HealthCheckRegistration(
            "configuration",
            Mock.Of<IHealthCheck>(),
            HealthStatus.Unhealthy,
            tags: null)
    };

    private static (string Key, string? Value)[] AllRequiredSettings() => new[]
    {
        ("ConnectionStrings:DefaultConnection", "Server=localhost;Database=wallet;"),
        ("Jwt:Key", "a-key-that-is-long-enough-for-hmac"),
        ("Jwt:Issuer", "nomaos"),
        ("Jwt:Audience", "nomaos-clients")
    };

    [Fact]
    public async Task Reports_healthy_when_every_required_setting_is_present()
    {
        var check = new RequiredConfigurationHealthCheck(Configuration(AllRequiredSettings()));

        var result = await check.CheckHealthAsync(Context());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Reports_unhealthy_and_names_the_missing_settings()
    {
        var check = new RequiredConfigurationHealthCheck(Configuration(
            ("Jwt:Issuer", "nomaos"),
            ("Jwt:Audience", "nomaos-clients")));

        var result = await check.CheckHealthAsync(Context());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);

        var missing = Assert.IsAssignableFrom<IEnumerable<string>>(result.Data!["missing"]).ToArray();
        Assert.Contains("ConnectionStrings:DefaultConnection", missing);
        Assert.Contains("Jwt:Key", missing);
        Assert.DoesNotContain("Jwt:Issuer", missing);
    }

    [Fact]
    public async Task Treats_whitespace_as_missing()
    {
        var settings = AllRequiredSettings();
        settings[1] = ("Jwt:Key", "   ");

        var check = new RequiredConfigurationHealthCheck(Configuration(settings));

        var result = await check.CheckHealthAsync(Context());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("Jwt:Key", result.Description);
    }

    [Fact]
    public async Task Never_reveals_a_setting_value()
    {
        const string secret = "super-secret-jwt-signing-key";

        var check = new RequiredConfigurationHealthCheck(Configuration(
            ("ConnectionStrings:DefaultConnection", "Server=localhost;Password=hunter2;"),
            ("Jwt:Key", secret),
            ("Jwt:Issuer", "nomaos"),
            ("Jwt:Audience", "nomaos-clients")));

        var result = await check.CheckHealthAsync(Context());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.DoesNotContain(secret, result.Description ?? string.Empty);
        Assert.DoesNotContain("hunter2", result.Description ?? string.Empty);
    }
}
