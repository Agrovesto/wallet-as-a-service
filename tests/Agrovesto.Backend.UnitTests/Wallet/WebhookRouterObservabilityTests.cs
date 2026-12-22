using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Agrovesto.Backend.Core.Interfaces.Managers;
using Agrovesto.Backend.Core.Interfaces.Services;
using Agrovesto.Backend.Core.Models.Businesses.Wallets;
using Agrovesto.Backend.Core.Models.Common;
using Agrovesto.Backend.Core.Observability;
using Agrovesto.Backend.Infrastructure.ExternalServices.BGService;
using Agrovesto.Backend.Infrastructure.V2.Internal;
using Microsoft.AspNetCore.Http;
using Moq;

namespace Agrovesto.Backend.UnitTests.Wallet;

public class WebhookRouterObservabilityTests
{
    [Fact]
    public async Task RouteAsync_RecordsSuccess_AndRewindsBodyForHandler()
    {
        var handler = new Mock<IProviderWebhookHandler>();
        handler.SetupGet(value => value.ProviderName).Returns("metrics-router-provider");
        handler.Setup(value => value.ValidateSignatureAsync(It.IsAny<HttpRequest>(), "payload"))
            .ReturnsAsync(true);
        handler.Setup(value => value.ParseAsync(It.IsAny<HttpRequest>()))
            .ReturnsAsync(new ProviderWebhookRequest());
        var wallet = new Mock<INomaOSWalletService>();
        wallet.Setup(value => value.HandleTopUpWebhook(It.IsAny<ProviderWebhookRequest>()))
            .ReturnsAsync("Successful");
        var router = new WebhookRouter([handler.Object], wallet.Object);
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("payload"));

        var measurements = new ConcurrentQueue<(string Outcome, string? Provider)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == NomaosDiagnostics.MeterName && instrument is Counter<long>)
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            var provider = tags.ToArray().FirstOrDefault(tag => tag.Key == "provider").Value?.ToString();
            if (provider != "metrics-router-provider")
                return;

            var outcome = tags.ToArray().FirstOrDefault(tag => tag.Key == "outcome").Value?.ToString();
            measurements.Enqueue((outcome ?? "unknown", provider));
        });
        listener.Start();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NomaosDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        var activities = new ConcurrentQueue<Activity>();
        activityListener.ActivityStopped = activities.Enqueue;
        ActivitySource.AddActivityListener(activityListener);

        await router.RouteAsync("metrics-router-provider", context.Request);

        var webhook = wallet.Invocations.Single(invocation =>
            invocation.Method.Name == nameof(INomaOSWalletService.HandleTopUpWebhook)).Arguments[0];
        var request = Assert.IsType<ProviderWebhookRequest>(webhook);
        Assert.Equal("payload", request.RawPayload);
        Assert.Equal("metrics-router-provider", request.Provider);
        Assert.Equal(0, context.Request.Body.Position);
        Assert.Equal(("success", "metrics-router-provider"), Assert.Single(measurements));
        Assert.Contains(activities, activity =>
            activity.OperationName == "wallet.webhook" &&
            Equals(activity.GetTagItem("wallet.webhook.outcome"), "success"));
    }
}
