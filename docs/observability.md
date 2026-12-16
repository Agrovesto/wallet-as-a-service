# Health, telemetry, logging, metrics, and Vault

The thin wallet host (`NomaosMicroserviceHost`) and the shared API entry point both use the same observability extensions. The wallet host's appsettings live in `Agrovesto.Backend.Wallet.API/` because that is the process content root. Matching copies under `Shared/Agrovesto.Backend.API/` configure the shared host. Each host has environment-specific overrides in `appsettings.Development.json` and `appsettings.Production.json`.

Configuration is loaded in this order: JSON files, ordinary environment variables (shared host only), environment variables prefixed with `NOMAOS_`, and finally Vault (when enabled). Vault values therefore override earlier providers. The shared host retains compatibility with its previous production `VAULT_ADDR`/`VAULT_ROLE_ID`/`VAULT_SECRET_ID` variables when Vault is disabled or the current credentials are incomplete; the wallet host also recognizes those legacy variables directly outside Development (but does not force the production secret path when they are used). Values supplied by an orchestrator must be referenced from appsettings; do not commit credentials.

## Health endpoints

All endpoints return JSON and require no authentication.

| Endpoint | Purpose | HTTP status |
| --- | --- | --- |
| `/health/live` | Process liveness; does not touch the database | 200 while the process responds, 503 if the liveness check fails |
| `/health/ready` | Critical readiness checks, currently the database | 200 for healthy/degraded, 503 when unhealthy |
| `/health` | Aggregate of all registered checks (existing compatibility endpoint) | 200 for healthy/degraded, 503 when unhealthy |
| `/health/uptime` | Service version, environment, start time, and uptime | 200 |

The response writer includes each check's status, description, duration, and diagnostic data. `/health/uptime` also reports `ServiceVersion` and `DeploymentEnvironment` when configured. Add future critical dependencies with the `critical` tag; add non-critical or slow dependencies without that tag so they affect only `/health`.

## Serilog

Both hosts use Serilog as the logger provider. Request logging runs before endpoint execution and emits one completion entry containing the request method, path, status code, elapsed time, trace/span IDs, client IP, and user agent. Query strings, request/response bodies, authorization headers, cookies, PINs, tokens, and other secrets are never included in request-log templates. Health probes are logged at `Debug` to avoid noisy access logs.

Settings:

```json
{
  "Serilog": {
    "MinimumLevel": "Information",
    "FilePath": "",
    "Aws": {
      "Enabled": false,
      "LogGroup": "",
      "Region": ""
    }
  }
}
```

- `FilePath`: optional Serilog rolling file path (daily files, 31 retained). Leave blank for console only. The previous unprefixed `LOG_FILE_PATH` variable is supported as a fallback when this setting is blank.
- `Aws:Enabled`: enables the existing AWS CloudWatch sink. When enabled, both `LogGroup` and `Region` are required. `Region` falls back to `AWS:Region`, `AWS_REGION`, or `AWS_DEFAULT_REGION`. The sink accepts information-level and higher events.
- AWS credentials come from the SDK default credential chain so the workload can use an IAM role. See [`aws-credentials.md`](aws-credentials.md) for ECS, EC2, EKS IRSA/Pod Identity, permissions, and verification.
- Application code should use `ILogger<T>` or structured Serilog templates. The legacy `ILogService`/`SerilogService` adapter now receives the same host logger, so its entries use the same outputs, levels, and trace correlation instead of creating a separate Elasticsearch/file logger. `AppLogs` settings are no longer consumed.
- Never interpolate credentials, PINs, tokens, or raw webhook bodies into log messages.

## OpenTelemetry

OpenTelemetry records traces, metrics, and log correlation when `OpenTelemetry:Enabled` is `true`.

```json
{
  "OpenTelemetry": {
    "Enabled": true,
    "Endpoint": "",
    "ConsoleExporter": false
  }
}
```

- `Endpoint`: OTLP collector URL, e.g. `http://otel-collector:4317` for gRPC. When omitted, the standard `OTEL_EXPORTER_OTLP_ENDPOINT` environment variable is used for both traces and metrics.
- `ConsoleExporter`: development-only console output; keep disabled in production.
- `DeploymentEnvironment`: optional semantic deployment environment such as `production`, `staging`, or `development`. Defaults to the ASP.NET Core environment name when blank.
- `ServiceVersion`: optional build/release version for `service.version`. Defaults to the entry assembly version.
- `service.name`/`service.version`/`service.instance.id` are populated by the application. The builder also sets `deployment.environment.name` on the OTLP resource attributes.

Instrumentation includes ASP.NET Core requests, outgoing HTTP calls, .NET runtime metrics, MVC action duration/outcome metrics, and the custom `Agrovesto.NomaOS` activity/meter source. Wallet spans cover creation, top-up, webhook handling, withdrawal, disbursement, transfer, bank transfer, and PIN validation. Webhook spans include provider and outcome but not payloads. Distributed context is propagated automatically to HTTP clients and provider callbacks.

## Metrics

The custom meter `Agrovesto.NomaOS` exposes:

| Metric | Type | Tags | Meaning |
| --- | --- | --- | --- |
| `nomaos.api.requests` | Counter | `controller`, `action`, `outcome`, `status_code` | MVC action executions |
| `nomaos.api.request.duration` | Histogram (seconds) | same as above | MVC action latency |
| `wallet.webhooks` | Counter | `provider`, `outcome` | Provider webhooks (`success`, `ignored`, `unauthorized`, `failure`) |

Outcomes are deliberately low-cardinality. Provider identifiers come from registered providers, not arbitrary callback bodies. Metrics are exported through OTLP with the same collector endpoint used for traces. Configure the collector to expose an OTLP-enabled Prometheus scrape target; Prometheus scrape/relabel configuration and alerting dashboards are deployment concerns.

## Vault

Vault uses AppRole authentication against the `kv` mount. Both hosts apply the Vault provider before building DI services, so it can supply connection strings, JWT keys, provider credentials, and other secrets.

```json
{
  "Vault": {
    "Enabled": false,
    "Address": "",
    "RoleId": "",
    "SecretId": "",
    "SecretPath": "nomaos/dev/appsettings",
    "ReloadIntervalSeconds": 300
  }
}
```

- Development uses `nomaos/dev/appsettings` and Vault is disabled by default.
- Production uses `nomaos/prod/appsettings` and enables Vault by default. Override `Vault__Enabled=false` only when Vault is intentionally not used.
- Supply `Vault__Address`, `Vault__RoleId`, and `Vault__SecretId` through the deployment secret mechanism for the shared host. The wallet host loads only `NOMAOS_`-prefixed variables, so use `NOMAOS_Vault__Address`, `NOMAOS_Vault__RoleId`, and `NOMAOS_Vault__SecretId` there. Appsettings intentionally contains blank values.
- `ReloadIntervalSeconds` controls how often the configuration provider polls for changes (default 300 seconds, minimum 1).
- A Vault outage during startup fails the process rather than silently starting without required secrets. Rotation is picked up by the configuration provider; consumers that cache secrets should use `IOptionsMonitor<T>` or another reload-aware pattern.

Verify in a deployed environment:

```bash
curl -fsS https://<wallet-host>/health/live
curl -fsS https://<wallet-host>/health/ready
curl -fsS https://<wallet-host>/health/uptime
```

Also confirm that traces arrive in the collector, the `Agrovesto.NomaOS` meter is collected, and request completion logs contain a trace ID that matches the exported server span.
