using Agrovesto.Backend.API.Observability;
using Microsoft.Extensions.Configuration;

namespace Agrovesto.Backend.UnitTests.Health;

public class OpenTelemetryOptionsTests
{
    [Fact]
    public void Binder_LoadsOptionsFromConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenTelemetry:Enabled"] = "false",
                ["OpenTelemetry:Endpoint"] = "http://collector:4317",
                ["OpenTelemetry:ConsoleExporter"] = "true"
            })
            .Build();

        var options = configuration.GetSection(OpenTelemetryOptions.SectionName)
            .Get<OpenTelemetryOptions>();

        Assert.NotNull(options);
        Assert.False(options.Enabled);
        Assert.Equal("http://collector:4317", options.Endpoint);
        Assert.True(options.ConsoleExporter);
    }
}
