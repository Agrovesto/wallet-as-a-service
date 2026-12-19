using System.Diagnostics;
using System.Reflection;
using Agrovesto.Backend.API.Observability;
using Agrovesto.Backend.Core.Observability;
using AWS.Logger;
using AWS.Logger.SeriLog;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Core;
using Serilog.Sinks.OpenTelemetry;
using Serilog.Formatting.Json;

namespace Agrovesto.Backend.API.Extensions;

public static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddNomaosSerilog(this WebApplicationBuilder builder, string serviceName)
    {
        serviceName = builder.Configuration["OTEL_SERVICE_NAME"] ?? serviceName;
        var minimumLevel = builder.Configuration["Serilog:MinimumLevel"] ?? "Information";
        var loggerConfiguration = new LoggerConfiguration()
            .MinimumLevel.Is(ParseLogLevel(minimumLevel))
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.With(new ActivityTraceEnricher())
            .Enrich.WithProperty("service_name", serviceName)
            .Enrich.WithProperty("service_namespace", "agrovesto")
            .Enrich.WithProperty("deployment_environment", builder.Environment.EnvironmentName)
            .WriteTo.Console(new JsonFormatter(renderMessage: true));

        var filePath = builder.Configuration["Serilog:FilePath"];
        if (string.IsNullOrWhiteSpace(filePath))
            filePath = Environment.GetEnvironmentVariable("LOG_FILE_PATH");
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            loggerConfiguration.WriteTo.File(
                filePath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 31,
                outputTemplate:
                    "[{Timestamp:HH:mm:ss} {Level:u3}] [{ServiceName}] [{TraceId}] [{SpanId}] {Message:lj}{NewLine}{Exception}");
        }

        if (builder.Configuration.GetValue<bool>("Serilog:Aws:Enabled"))
        {
            var logGroup = builder.Configuration["Serilog:Aws:LogGroup"];
            var region = builder.Configuration["Serilog:Aws:Region"];
            if (string.IsNullOrWhiteSpace(region))
                region = builder.Configuration.GetAwsRegion();

            if (string.IsNullOrWhiteSpace(logGroup) || string.IsNullOrWhiteSpace(region))
            {
                throw new InvalidOperationException(
                    "Serilog:Aws:LogGroup and Serilog:Aws:Region must be configured when the AWS sink is enabled.");
            }

            // Credentials are intentionally unset. AWS.Logger resolves them through
            // the SDK default chain, including the workload's IAM role.
            // Serilog's default MessageTemplateTextFormatter is used: the AWS
            // sink's textFormatter parameter is of type ITextFormatter.
            loggerConfiguration.WriteTo.AWSSeriLog(new AWSLoggerConfig
            {
                LogGroup = logGroup,
                Region = region
            },
            restrictedToMinimumLevel: LogEventLevel.Information);
        }

        if (string.Equals(builder.Configuration["OTEL_LOGS_EXPORTER"], "otlp", StringComparison.OrdinalIgnoreCase))
        {
            var endpoint = builder.Configuration["OTEL_EXPORTER_OTLP_LOGS_ENDPOINT"]
                ?? builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
            if (string.IsNullOrWhiteSpace(endpoint))
                throw new InvalidOperationException("OTEL_LOGS_EXPORTER=otlp requires an OTLP endpoint.");

            var protocol = builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"] ?? "grpc";
            var otlpProtocol = protocol.Equals("http/protobuf", StringComparison.OrdinalIgnoreCase)
                ? OtlpProtocol.HttpProtobuf
                : protocol.Equals("grpc", StringComparison.OrdinalIgnoreCase)
                    ? OtlpProtocol.Grpc
                    : throw new InvalidOperationException("Unsupported OTEL_EXPORTER_OTLP_PROTOCOL.");

            if (otlpProtocol == OtlpProtocol.HttpProtobuf &&
                !endpoint.TrimEnd('/').EndsWith("/v1/logs", StringComparison.OrdinalIgnoreCase))
                endpoint = $"{endpoint.TrimEnd('/')}/v1/logs";

            loggerConfiguration.WriteTo.OpenTelemetry(options =>
            {
                options.Endpoint = endpoint;
                options.Protocol = otlpProtocol;
                options.OnBeginSuppressInstrumentation = OpenTelemetry.SuppressInstrumentationScope.Begin;
                options.ResourceAttributes = new Dictionary<string, object>
                {
                    ["service.name"] = serviceName,
                    ["service.namespace"] = "agrovesto",
                    ["deployment.environment.name"] = builder.Environment.EnvironmentName
                };
            });
        }

        Log.Logger = loggerConfiguration.CreateLogger();
        builder.Host.UseSerilog();
        builder.Services.AddSingleton<Serilog.ILogger>(Log.Logger);

        return builder;
    }

    public static WebApplicationBuilder AddNomaosOpenTelemetry(
        this WebApplicationBuilder builder,
        string serviceName)
    {
        serviceName = builder.Configuration["OTEL_SERVICE_NAME"] ?? serviceName;
        var options = builder.Configuration.GetSection(OpenTelemetryOptions.SectionName)
            .Get<OpenTelemetryOptions>() ?? new OpenTelemetryOptions();

        if (!options.Enabled || builder.Configuration.GetValue<bool>("OTEL_SDK_DISABLED"))
            return builder;

        Activity.DefaultIdFormat = ActivityIdFormat.W3C;
        Activity.ForceDefaultIdFormat = true;
        Sdk.SetDefaultTextMapPropagator(new TraceContextPropagator());

        var serviceVersion = builder.Configuration["ServiceVersion"];
        if (string.IsNullOrWhiteSpace(serviceVersion))
            serviceVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0.0";

        void ConfigureResource(ResourceBuilder resource)
        {
            resource.AddEnvironmentVariableDetector();
            resource.AddService(
                serviceName,
                serviceVersion: serviceVersion,
                serviceInstanceId: $"{Environment.MachineName}:{Environment.ProcessId}");

            var deploymentEnvironment = builder.Configuration["DeploymentEnvironment"];
            if (string.IsNullOrWhiteSpace(deploymentEnvironment))
                deploymentEnvironment = builder.Environment.EnvironmentName;
            resource.AddAttributes([
                new KeyValuePair<string, object>("deployment.environment.name", deploymentEnvironment),
                new KeyValuePair<string, object>("service.namespace", "agrovesto")
            ]);
        }

        var otlpEndpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
        if (!string.IsNullOrWhiteSpace(otlpEndpoint) && string.IsNullOrWhiteSpace(options.Endpoint))
            options.Endpoint = otlpEndpoint;

        builder.Services
            .AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .ConfigureResource(ConfigureResource)
                .AddAspNetCoreInstrumentation(instrumentation =>
                {
                    instrumentation.RecordException = false;
                })
                .AddHttpClientInstrumentation(instrumentation =>
                {
                    instrumentation.RecordException = false;
                })
                .AddSqlClientInstrumentation(options =>
                {
                    options.RecordException = false;
                })
                .AddSource(NomaosDiagnostics.ActivitySourceName)
                .AddProcessor(new SensitiveTelemetryProcessor())
                .ConfigureTracingExporter(
                    options,
                    !string.Equals(builder.Configuration["OTEL_TRACES_EXPORTER"], "none", StringComparison.OrdinalIgnoreCase)))
            .WithMetrics(metrics => metrics
                .ConfigureResource(ConfigureResource)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(NomaosDiagnostics.MeterName)
                .ConfigureMetricsExporter(
                    options,
                    !string.Equals(builder.Configuration["OTEL_METRICS_EXPORTER"], "none", StringComparison.OrdinalIgnoreCase)));

        return builder;
    }

    public static WebApplication UseNomaosRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            // Avoid recording raw request paths, query data, client IPs or user agents.
            // ASP.NET Core spans still carry the route template and status safely.
            options.MessageTemplate = "HTTP {RequestMethod} responded {StatusCode} in {Elapsed:0.0000} ms";
            options.GetLevel = (httpContext, elapsed, exception) =>
            {
                if (httpContext.Request.Path.StartsWithSegments("/health"))
                    return LogEventLevel.Debug;

                if (exception is not null || httpContext.Response.StatusCode >= 500)
                    return LogEventLevel.Error;

                return httpContext.Response.StatusCode >= 400
                    ? LogEventLevel.Warning
                    : LogEventLevel.Information;
            };

            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                var activity = Activity.Current;
                diagnosticContext.Set("trace_id", activity?.TraceId.ToString());
                diagnosticContext.Set("span_id", activity?.SpanId.ToString());
            };
        });

        return app;
    }

    private static TracerProviderBuilder ConfigureTracingExporter(
        this TracerProviderBuilder builder,
        OpenTelemetryOptions options,
        bool exporterEnabled)
    {
        if (exporterEnabled && !string.IsNullOrWhiteSpace(options.Endpoint))
        {
            builder.AddOtlpExporter(exporter =>
            {
                ConfigureOtlpExporter(exporter, options.Endpoint, "traces");
            });
        }

        if (options.ConsoleExporter)
            builder.AddConsoleExporter();

        return builder;
    }

    private static MeterProviderBuilder ConfigureMetricsExporter(
        this MeterProviderBuilder builder,
        OpenTelemetryOptions options,
        bool exporterEnabled)
    {
        if (exporterEnabled && !string.IsNullOrWhiteSpace(options.Endpoint))
        {
            builder.AddOtlpExporter(exporter =>
            {
                ConfigureOtlpExporter(exporter, options.Endpoint, "metrics");
            });
        }

        if (options.ConsoleExporter)
            builder.AddConsoleExporter();

        return builder;
    }

    private static void ConfigureOtlpExporter(OtlpExporterOptions exporter, string endpoint, string signal)
    {
        var protocol = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_PROTOCOL") ?? "grpc";
        exporter.Protocol = protocol.Equals("http/protobuf", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.HttpProtobuf
            : protocol.Equals("grpc", StringComparison.OrdinalIgnoreCase)
                ? OtlpExportProtocol.Grpc
                : throw new InvalidOperationException("Unsupported OTEL_EXPORTER_OTLP_PROTOCOL.");

        if (exporter.Protocol == OtlpExportProtocol.HttpProtobuf &&
            !endpoint.TrimEnd('/').EndsWith($"/v1/{signal}", StringComparison.OrdinalIgnoreCase))
            endpoint = $"{endpoint.TrimEnd('/')}/v1/{signal}";

        exporter.Endpoint = new Uri(endpoint);
        var headers = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_HEADERS");
        if (!string.IsNullOrWhiteSpace(headers))
            exporter.Headers = headers;
    }

    private sealed class SensitiveTelemetryProcessor : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity activity)
        {
            foreach (var tag in activity.TagObjects.ToArray())
            {
                if (tag.Key is "url.full" or "url.query" or "url.path" or "http.url" or "http.target"
                    or "db.statement" or "db.query.text" or "db.query.summary"
                    || tag.Key.StartsWith("http.request.header.", StringComparison.OrdinalIgnoreCase)
                    || tag.Key.StartsWith("http.response.header.", StringComparison.OrdinalIgnoreCase))
                    activity.SetTag(tag.Key, null);
            }
            base.OnEnd(activity);
        }
    }

    private static LogEventLevel ParseLogLevel(string value) =>
        Enum.TryParse<LogEventLevel>(value, ignoreCase: true, out var level)
            ? level
            : LogEventLevel.Information;
}


internal sealed class ActivityTraceEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var activity = Activity.Current;
        if (activity is null || activity.IdFormat != ActivityIdFormat.W3C)
            return;

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("trace_id", activity.TraceId.ToHexString()));
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("span_id", activity.SpanId.ToHexString()));
    }
}
