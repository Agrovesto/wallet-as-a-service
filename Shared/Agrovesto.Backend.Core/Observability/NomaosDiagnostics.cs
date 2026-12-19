using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;

namespace Agrovesto.Backend.Core.Observability;

public static class NomaosDiagnostics
{
    public const string ActivitySourceName = "Agrovesto.NomaOS";
    public const string MeterName = "Agrovesto.NomaOS";

    private static readonly string Version =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName, Version);
    public static readonly Meter Meter = new(MeterName, Version);
}

public static class NomaosMetrics
{
    private static readonly Counter<long> ApiRequestCounter = NomaosDiagnostics.Meter.CreateCounter<long>(
        "nomaos.api.requests",
        unit: "{request}",
        description: "Number of API actions executed by the NomaOS services.");

    private static readonly Histogram<double> ApiRequestDuration = NomaosDiagnostics.Meter.CreateHistogram<double>(
        "nomaos.api.request.duration",
        unit: "s",
        description: "Duration of API actions executed by the NomaOS services.");

    private static readonly Counter<long> WalletWebhookCounter = NomaosDiagnostics.Meter.CreateCounter<long>(
        "wallet.webhooks",
        unit: "{webhook}",
        description: "Number of wallet provider webhooks processed.");

    public static void RecordApiRequest(
        string controller,
        string action,
        string outcome,
        int statusCode,
        double durationSeconds)
    {
        // TagList is mutable and listener callbacks may enumerate the supplied
        // collection while the next instrument is being recorded. Give each
        // instrument its own value so one callback cannot race the other.
        ApiRequestCounter.Add(1, new TagList
        {
            { "controller", controller },
            { "action", action },
            { "outcome", outcome },
            { "status_code", statusCode }
        });

        ApiRequestDuration.Record(durationSeconds, new TagList
        {
            { "controller", controller },
            { "action", action },
            { "outcome", outcome },
            { "status_code", statusCode }
        });
    }

    public static void RecordWalletWebhook(string provider, string outcome)
    {
        WalletWebhookCounter.Add(1, new TagList
        {
            { "provider", provider },
            { "outcome", outcome }
        });
    }
}
