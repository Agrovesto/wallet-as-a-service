using Agrovesto.Backend.Core.Enums;
using Agrovesto.Backend.Core.Exceptions;
using Agrovesto.Backend.Infrastructure.Utilities;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Moq;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class RateLimitServiceTests
{
    private readonly Mock<IDistributedCache> _cache = new();
    private readonly RateLimitServiceUtil _service;

    public RateLimitServiceTests()
    {
        var settings = new RateLimitSettingsUtil
        {
            OTP = new RateLimitSettingsUtil.RateLimitFeature { MaxAttempts = 3, WindowMinutes = 10 },
            LOGIN = new RateLimitSettingsUtil.RateLimitFeature { MaxAttempts = 5, WindowMinutes = 15 },
            RESET_PASSWORD = new RateLimitSettingsUtil.RateLimitFeature { MaxAttempts = 3, WindowMinutes = 10 },
            FORGOT_CREDENTIAL = new RateLimitSettingsUtil.RateLimitFeature { MaxAttempts = 3, WindowMinutes = 10 },
            FORGOT_CREDENTIAL_IP = new RateLimitSettingsUtil.RateLimitFeature { MaxAttempts = 10, WindowMinutes = 10 }
        };

        _service = new RateLimitServiceUtil(_cache.Object, Options.Create(settings));
    }

    [Fact]
    public async Task IsRateLimitedAsync_StoresFirstAttempt()
    {
        _cache.Setup(x => x.GetAsync("otp:user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[])null!);
        _cache.Setup(x => x.SetAsync(
                "otp:user-1",
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        await _service.IsRateLimitedAsync("user-1", RateLimitType.OTP);

        _cache.Verify(x => x.SetAsync(
            "otp:user-1",
            It.Is<byte[]>(value => System.Text.Encoding.UTF8.GetString(value) == "1"),
            It.Is<DistributedCacheEntryOptions>(options =>
                options.AbsoluteExpiration > DateTimeOffset.UtcNow.AddMinutes(9)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task IsRateLimitedAsync_IncrementsExistingAttempt()
    {
        _cache.Setup(x => x.GetAsync("login:user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(System.Text.Encoding.UTF8.GetBytes("2"));
        _cache.Setup(x => x.SetAsync(
                "login:user-1",
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        await _service.IsRateLimitedAsync("user-1", RateLimitType.LOGIN);

        _cache.Verify(x => x.SetAsync(
            "login:user-1",
            It.Is<byte[]>(value => System.Text.Encoding.UTF8.GetString(value) == "3"),
            It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task IsRateLimitedAsync_Throws_WhenLimitIsReached()
    {
        _cache.Setup(x => x.GetAsync("otp:user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(System.Text.Encoding.UTF8.GetBytes("3"));

        await Assert.ThrowsAsync<BaseException>(() =>
            _service.IsRateLimitedAsync("user-1", RateLimitType.OTP));

        _cache.Verify(x => x.SetAsync(
            It.IsAny<string>(),
            It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task IsRateLimitedAsync_Throws_ForUnknownRateLimitType()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _service.IsRateLimitedAsync("user-1", (RateLimitType)999));
    }
}
