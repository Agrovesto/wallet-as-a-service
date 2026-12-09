namespace Agrovesto.Backend.API.HealthChecks;

public interface IApplicationUptime
{
    DateTimeOffset StartedAt { get; }
    TimeSpan GetUptime();
    TimeSpan GetUptime(DateTimeOffset now);
}

public sealed class ApplicationUptime : IApplicationUptime
{
    private readonly TimeProvider _timeProvider;

    public DateTimeOffset StartedAt { get; }

    public ApplicationUptime(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        StartedAt = _timeProvider.GetUtcNow();
    }

    public TimeSpan GetUptime() => GetUptime(_timeProvider.GetUtcNow());

    public TimeSpan GetUptime(DateTimeOffset now)
    {
        var uptime = now - StartedAt;
        return uptime < TimeSpan.Zero ? TimeSpan.Zero : uptime;
    }
}
