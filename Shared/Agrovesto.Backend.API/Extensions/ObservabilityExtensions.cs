using System.Diagnostics;
using System.Reflection;
using Agrovesto.Backend.API.Observability;
using Agrovesto.Backend.Core.Observability;
using AWS.Logger;
using AWS.Logger.SeriLog;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Json;
using Serilog.Sinks.OpenTelemetry;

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
            .Enrich.WithProperty("ServiceName", serviceName)
            .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName)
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

        // Production sends Serilog events directly to Alloy over OTLP. Dev keeps
        // stdout as its single path because the EC2 Alloy agent tails Docker logs.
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

            if (otlpProtocol == OtlpProtocol.HttpProtobuf && !endpoint.TrimEnd('/').EndsWith("/v1/logs", StringComparison.OrdinalIgnoreCase))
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

        var serviceVersion = builder.Configuration["ServiceVersion"];
        if (string.IsNullOrWhiteSpace(serviceVersion))
            serviceVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0.0";

        void ConfigureResource(ResourceBuilder resource)
        {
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
                    instrumentation.RecordException = true;
                })
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation()
                .AddSource(NomaosDiagnostics.ActivitySourceName)
                .ConfigureTracingExporter(options))
            .WithMetrics(metrics => metrics
                .ConfigureResource(ConfigureResource)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(NomaosDiagnostics.MeterName)
                .ConfigureMetricsExporter(options));

        return builder;
    }

    public static WebApplication UseNomaosRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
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
                diagnosticContext.Set("TraceId", activity?.TraceId.ToString());
                diagnosticContext.Set("SpanId", activity?.SpanId.ToString());
                diagnosticContext.Set("ClientIP", httpContext.Connection.RemoteIpAddress?.ToString());
                diagnosticContext.Set("UserAgent", httpContext.Request.Headers.UserAgent.ToString());
            };
        });

        return app;
    }

    private static TracerProviderBuilder ConfigureTracingExporter(
        this TracerProviderBuilder builder,
        OpenTelemetryOptions options)
    {
        var endpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
        if (string.IsNullOrWhiteSpace(endpoint)) endpoint = options.Endpoint;
        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            builder.AddOtlpExporter(exporter => ConfigureOtlpExporter(exporter, endpoint));
        }

        if (options.ConsoleExporter)
            builder.AddConsoleExporter();

        return builder;
    }

    private static MeterProviderBuilder ConfigureMetricsExporter(
        this MeterProviderBuilder builder,
        OpenTelemetryOptions options)
    {
        var endpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
        if (string.IsNullOrWhiteSpace(endpoint)) endpoint = options.Endpoint;
        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            builder.AddOtlpExporter(exporter => ConfigureOtlpExporter(exporter, endpoint));
        }

        if (options.ConsoleExporter)
            builder.AddConsoleExporter();

        return builder;
    }

    private static void ConfigureOtlpExporter(OtlpExporterOptions exporter, string endpoint)
    {
        exporter.Endpoint = new Uri(endpoint);
        var protocol = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_PROTOCOL");
        exporter.Protocol = string.Equals(protocol, "grpc", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.Grpc
            : OtlpExportProtocol.HttpProtobuf;

        var headers = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_HEADERS");
        if (!string.IsNullOrWhiteSpace(headers))
            exporter.Headers = headers;
    }

    private static LogEventLevel ParseLogLevel(string value) =>
        Enum.TryParse<LogEventLevel>(value, ignoreCase: true, out var level)
            ? level
            : LogEventLevel.Information;
}
