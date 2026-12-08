using System.Text;
using Agrovesto.Backend.API.HealthChecks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Agrovesto.Backend.Wallet.Tests.HealthChecks;

/// <summary>
/// The cache probe must be honest but not fatal: a cache outage degrades, it does not take the
/// wallet out of rotation.
/// </summary>
public class DistributedCacheHealthCheckTests
{
    private static HealthCheckContext Context() => new()
    {
        Registration = new HealthCheckRegistration(
            "distributed-cache",
            Mock.Of<IHealthCheck>(),
            HealthStatus.Degraded,
            tags: null)
    };

    private static DistributedCacheHealthCheck WithMemoryCache()
    {
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

        return new DistributedCacheHealthCheck(cache, NullLogger<DistributedCacheHealthCheck>.Instance);
    }

    [Fact]
    public async Task Reports_healthy_when_the_cache_round_trips_a_value()
    {
        var check = WithMemoryCache();

        var result = await check.CheckHealthAsync(Context());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.NotNull(result.Data);
        Assert.True(result.Data!.ContainsKey("provider"));
    }

    [Fact]
    public async Task Reports_degraded_when_the_cache_throws()
    {
        var cache = new Mock<IDistributedCache>();
        cache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("connection refused"));

        var check = new DistributedCacheHealthCheck(cache.Object, NullLogger<DistributedCacheHealthCheck>.Instance);

        var result = await check.CheckHealthAsync(Context());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.IsType<InvalidOperationException>(result.Exception);
    }

    [Fact]
    public async Task Reports_degraded_when_the_cache_returns_something_it_did_not_write()
    {
        var cache = new Mock<IDistributedCache>();
        cache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        cache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Encoding.UTF8.GetBytes("some stale value"));

        var check = new DistributedCacheHealthCheck(cache.Object, NullLogger<DistributedCacheHealthCheck>.Instance);

        var result = await check.CheckHealthAsync(Context());

        // A write that is not readable back is exactly the failure mode that makes cached
        // bank lists and rate-limit counters silently wrong.
        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("did not return it", result.Description);
    }

    [Fact]
    public async Task Always_uses_a_unique_probe_key()
    {
        var keys = new List<string>();
        var cache = new Mock<IDistributedCache>();
        cache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, byte[], DistributedCacheEntryOptions, CancellationToken>((key, _, _, _) => keys.Add(key))
            .Returns(Task.CompletedTask);
        cache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Encoding.UTF8.GetBytes(string.Empty));

        var check = new DistributedCacheHealthCheck(cache.Object, NullLogger<DistributedCacheHealthCheck>.Instance);

        await check.CheckHealthAsync(Context());
        await check.CheckHealthAsync(Context());

        Assert.Equal(2, keys.Count);
        Assert.Distinct(keys);
    }
}
