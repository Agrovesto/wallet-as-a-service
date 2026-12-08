# Testing and coverage

The solution uses **xUnit**, **Moq**, **Coverlet**, and ASP.NET Core `TestServer` for unit, health-endpoint, and coverage checks. Operational configuration for health, Vault, OpenTelemetry, Serilog, and metrics is documented in [`observability.md`](observability.md). AWS IAM-role configuration is documented in [`aws-credentials.md`](aws-credentials.md).

## Prerequisites

Install the SDK version pinned by `global.json`:

```text
.NET SDK 8.0.425
```

## Run all tests

From the repository root:

```bash
dotnet test Nomaos.Wallet.sln
```

Run only the unit-test project:

```bash
dotnet test tests/Agrovesto.Backend.UnitTests/Agrovesto.Backend.UnitTests.csproj
```

## Coverage

Coverage is collected automatically by the unit-test project. After a test run, the JSON report is written to:

```text
tests/Agrovesto.Backend.UnitTests/TestResults/coverage.json
```

To override the coverage output format/location for a specific run:

```bash
dotnet test tests/Agrovesto.Backend.UnitTests/Agrovesto.Backend.UnitTests.csproj \
  /p:CoverletOutput=./TestResults/coverage.json \
  /p:CoverletOutputFormat=json
```

Coverage reports and test-result folders are ignored by Git.

## Continuous integration

`.github/workflows/dev.yml` and `.github/workflows/prod.yml` restore dependencies, run the unit-test project in Release mode, upload TRX/OpenCover artifacts, run SonarQube analysis and its quality gate, and run Trivy dependency/image scans. See [`cicd.md`](cicd.md) for deployment behavior and required configuration.

## Current test scope

The suite covers deterministic units that do not require live SQL Server or external providers (143 statically counted test cases; CI runs discovery and execution on pull requests and pushes to `dev` and `prod`):

- Wallet provider factory selection and duplicate detection
- Wallet response factories
- Webhook routing and signature rejection
- Wallet PIN validation, reset-token validation, and PIN updates
- OTP generation and hashing
- AES encryption round trips
- SHA-256 hashing
- Provider status normalization
- Enum/string helpers
- Distributed-cache rate limiting
- Repayment schedules, penalties, and payment allocation
- Subscription-view filtering
- Geometry and overlap calculations
- Uptime calculation and liveness health checks
- Health-check JSON responses and health endpoint semantics (readiness intentionally reports an unreachable test database as 503)
- Vault option validation
- AWS client registration without static credentials and injected SES/SNS client usage
- OpenTelemetry metric emission and wallet activity instrumentation
- Serilog legacy adapter output through the injected host logger

The health endpoint tests use ASP.NET Core's in-process `TestServer`, but do not require a live SQL Server instance: readiness is expected to fail against an unreachable local test connection. Other unit tests mock external providers and repositories.

Database repositories, the wallet host's full authentication pipeline, and hosted services should be covered with integration tests once a disposable SQL Server test environment is available.
