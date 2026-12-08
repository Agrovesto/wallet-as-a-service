using System.Diagnostics.Metrics;
using Agrovesto.Backend.Core.Observability;

namespace Agrovesto.Backend.UnitTests.Observability;

public class NomaosMetricsTests
{
    [Fact]
    public void RecordWalletWebhook_EmitsCounterWithProviderAndOutcome()
    {
        var measurements = new List<(long Value, Dictionary<string, object?> Tags)>();
        using var listener = CreateListener(measurements);

        NomaosMetrics.RecordWalletWebhook("metrics-test-provider", "success");

        var measurement = Assert.Single(measurements, item =>
            item.Tags.TryGetValue("provider", out var provider) &&
            Equals(provider, "metrics-test-provider"));

        Assert.Equal(1, measurement.Value);
        Assert.Equal("success", measurement.Tags["outcome"]);
    }

    [Fact]
    public void RecordApiRequest_EmitsCounterWithControllerActionAndStatus()
    {
        var measurements = new List<(long Value, Dictionary<string, object?> Tags)>();
        using var listener = CreateListener(measurements);

        NomaosMetrics.RecordApiRequest("metrics-test-controller", "action", "success", 200, 0.125);

        var measurement = Assert.Single(measurements, item =>
            item.Tags.TryGetValue("controller", out var controller) &&
            Equals(controller, "metrics-test-controller") &&
            item.Value == 1);

        Assert.Equal(1, measurement.Value);
        Assert.Equal("action", measurement.Tags["action"]);
        Assert.Equal("success", measurement.Tags["outcome"]);
        Assert.Equal(200, measurement.Tags["status_code"]);
    }

    private static MeterListener CreateListener(
        List<(long Value, Dictionary<string, object?> Tags)> measurements)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == NomaosDiagnostics.MeterName && instrument is Counter<long>)
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };

        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            measurements.Add((measurement, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)));
        });

        listener.Start();
        return listener;
    }
}
