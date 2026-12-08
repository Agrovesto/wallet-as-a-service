# Health endpoints

Every service built through `NomaosMicroserviceHost` exposes the same four endpoints, mapped by
`ServiceHealthEndpoints.MapServiceHealth`. They are anonymous, never cached
(`Cache-Control: no-store`) and return JSON.

| Endpoint | Purpose | Runs checks? | Non-200 |
|---|---|---|---|
| `GET /health/live` | Liveness. "This process can still answer HTTP." | **No** — no dependency is contacted | never |
| `GET /health/ready` | Readiness. "This instance should receive traffic." | Checks tagged `ready` (SQL Server, distributed cache, required configuration) | `503` only when a check is `Unhealthy` |
| `GET /health` | Full report of every registered check, for dashboards and on-call | all | `503` only when `Unhealthy` |
| `GET /health/uptime` | Process facts: service, version, start time, uptime | no | never |
| `GET /` | Service banner: name, version, start time, uptime | no | never |

## Why liveness and readiness are different

Liveness answering "is the process alive?" and readiness answering "can it serve?" is the whole
point of having two. If liveness touched SQL Server, a database blip would make the orchestrator
restart every pod - turning a ~30 second dependency hiccup into a multi-minute outage while
connection pools and in-flight webhook retries are destroyed. Liveness therefore runs **no
checks at all** (`Predicate = _ => false`).

An endpoint failing readiness is removed from the load balancer but keeps running, keeps its
connection pool and keeps serving the checks that still work.

## Status mapping

| Health status | HTTP | Meaning |
|---|---|---|
| `Healthy` | 200 | everything passed |
| `Degraded` | 200 | a non-fatal dependency is unhealthy (currently: the distributed cache) |
| `Unhealthy` | 503 | the instance cannot serve correctly (currently: SQL Server, required configuration) |

`Degraded` deliberately maps to 200. The wallet keeps working without the cache -
`CafeOneWalletService` falls back to the provider when its bank-list cache fails, and the wallet
controller does not read the cache at all. Failing readiness there would convert a slow Redis
into a wallet outage.

## Registered checks

| Name | Tags | Failure status | What it proves |
|---|---|---|---|
| `sqlserver` | `ready`, `database`, `critical` | `Unhealthy` | EF Core can open a connection to the database |
| `distributed-cache` | `ready`, `cache` | `Degraded` | a probe value can be written and read back |
| `configuration` | `ready`, `configuration`, `critical` | `Unhealthy` | `ConnectionStrings:DefaultConnection`, `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience` are present (names only, never values) |

## Probe configuration

```yaml
livenessProbe:
  httpGet: { path: /health/live, port: 8080 }
  initialDelaySeconds: 10
  periodSeconds: 10
  failureThreshold: 3

readinessProbe:
  httpGet: { path: /health/ready, port: 8080 }
  initialDelaySeconds: 5
  periodSeconds: 10
  failureThreshold: 3
  # a slow database must not flap the instance out of rotation immediately
  timeoutSeconds: 5
```

Do **not** point a Kubernetes `livenessProbe` at `/health` or `/health/ready`.

## Response shape

```json
{
  "service": "wallet",
  "status": "Healthy",
  "version": "1.4.0+3f9c1ab",
  "startedAtUtc": "2026-12-08T09:12:44.101+00:00",
  "uptimeSeconds": 4312.7,
  "uptime": "01:11:52.7",
  "totalDurationMs": 12.3,
  "checks": [
    {
      "name": "sqlserver",
      "status": "Healthy",
      "durationMs": 3.0,
      "tags": ["ready", "database", "critical"],
      "description": null,
      "error": null,
      "data": {}
    }
  ]
}
```

## Distributed cache registration

`NomaosMicroserviceHost` now registers `IDistributedCache` for every service: Redis when
`Redis:ConnectionString` is configured, an in-process `MemoryDistributedCache` otherwise (logged
as a warning at startup). Before this, only the monolith's `Program.cs` registered a cache, so
any dependency that injected `IDistributedCache` (`CafeOneWalletService`, `FarmerRepository`,
`MembershipRepository`, `RateLimitServiceUtil`) failed to activate in the microservices - and the
`/api/v2/bank` endpoints with them.

Production must set `Redis:ConnectionString`; the in-memory fallback is per-instance, so cached
bank lists and rate-limit counters would not be shared between pods.
