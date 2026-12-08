using Agrovesto.Backend.API.HealthChecks;

namespace Agrovesto.Backend.UnitTests.Health;

public class ApplicationUptimeTests
{
    [Fact]
    public void GetUptime_ReturnsElapsedTimeSinceConstruction()
    {
        var timeProvider = new ManualTimeProvider();
        var uptime = new ApplicationUptime(timeProvider);

        timeProvider.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(TimeSpan.FromMinutes(2), uptime.GetUptime());
        Assert.Equal(timeProvider.GetUtcNow(), uptime.StartedAt);
    }

    [Fact]
    public void GetUptime_ReturnsZero_WhenClockMovesBackwards()
    {
        var timeProvider = new ManualTimeProvider();
        var uptime = new ApplicationUptime(timeProvider);

        timeProvider.Advance(TimeSpan.FromMinutes(-1));

        Assert.Equal(TimeSpan.Zero, uptime.GetUptime());
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan amount) => _now += amount;
    }
}
