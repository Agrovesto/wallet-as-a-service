using Agrovesto.Backend.Infrastructure.ExternalServices.LoggingService;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Agrovesto.Backend.UnitTests.Observability;

public class SerilogServiceTests
{
    [Fact]
    public void Information_WritesToInjectedHostLogger()
    {
        var sink = new RecordingSink();
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        var service = new SerilogService(logger);

        service.Information("Wallet {WalletId} processed", 42);

        var logEvent = Assert.Single(sink.Events);
        Assert.Equal(LogEventLevel.Information, logEvent.Level);
        Assert.Equal("Wallet 42 processed", logEvent.RenderMessage());
        var walletId = Assert.IsType<ScalarValue>(logEvent.Properties["WalletId"]);
        Assert.Equal(42, walletId.Value);
        Assert.True(logEvent.Properties.ContainsKey("SourceContext"));
        Assert.Equal("Agrovesto.Backend.Infrastructure.ExternalServices.LoggingService.SerilogService",
            logEvent.Properties["SourceContext"].ToString().Trim('"'));
    }

    private sealed class RecordingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
