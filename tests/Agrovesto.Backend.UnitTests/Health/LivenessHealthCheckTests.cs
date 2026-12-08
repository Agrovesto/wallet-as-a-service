using Agrovesto.Backend.API.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.UnitTests.Health;

public class LivenessHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_ReturnsHealthy()
    {
        var check = new LivenessHealthCheck();

        var registration = new HealthCheckRegistration(
            "liveness",
            _ => new LivenessHealthCheck(),
            HealthStatus.Unhealthy,
            tags: null,
            timeout: null);
        var result = await check.CheckHealthAsync(new HealthCheckContext
        {
            Registration = registration
        });

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("process is running", result.Description);
    }
}
