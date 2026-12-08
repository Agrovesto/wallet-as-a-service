using Agrovesto.Backend.API.HealthChecks;

namespace Agrovesto.Backend.Wallet.Tests.HealthChecks;

public class ServiceRuntimeInfoTests
{
    [Fact]
    public void Captures_the_service_name_and_version()
    {
        var runtime = new ServiceRuntimeInfo("wallet");

        Assert.Equal("wallet", runtime.ServiceName);
        Assert.False(string.IsNullOrWhiteSpace(runtime.Version));
    }

    [Fact]
    public void Start_time_is_the_construction_time()
    {
        var before = DateTimeOffset.UtcNow;

        var runtime = new ServiceRuntimeInfo("wallet");

        var after = DateTimeOffset.UtcNow;

        Assert.InRange(runtime.StartedAt, before, after);
    }

    [Fact]
    public void Uptime_is_not_negative_and_grows_with_the_clock()
    {
        var runtime = new ServiceRuntimeInfo("wallet");

        var first = runtime.Uptime;
        Thread.Sleep(20);
        var second = runtime.Uptime;

        Assert.True(first >= TimeSpan.Zero);
        Assert.True(second >= first);
    }
}
