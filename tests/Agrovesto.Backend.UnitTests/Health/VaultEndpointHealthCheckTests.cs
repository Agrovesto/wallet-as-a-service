using System.Net;
using Agrovesto.Backend.API.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Moq;

namespace Agrovesto.Backend.UnitTests.Health;

public sealed class VaultEndpointHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_ReturnsHealthyWhenVaultIsReachable()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Vault:Enabled"] = "true",
                ["Vault:Address"] = "https://vault.example.test"
            }).Build();
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(x => x.CreateClient("health"))
            .Returns(new HttpClient(new StubHandler(HttpStatusCode.OK)));
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(Environments.Production);
        var check = new VaultEndpointHealthCheck(factory.Object, configuration, environment.Object);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_FailsClosedWhenVaultIsDisabledOutsideDevelopment()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Vault:Enabled"] = "false" }).Build();
        var factory = new Mock<IHttpClientFactory>();
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(Environments.Production);
        var check = new VaultEndpointHealthCheck(factory.Object, configuration, environment.Object);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        factory.Verify(x => x.CreateClient(It.IsAny<string>()), Times.Never);
    }

    private sealed class StubHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode));
    }
}
