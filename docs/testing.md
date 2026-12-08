# Wallet service tests

The test suite lives in `tests/Agrovesto.Backend.Wallet.Tests` and is wired into
`.github/workflows/wallet-ci.yml`, which builds the solution, runs the tests and enforces a
coverage floor on the units that are under test.

## Running locally

```bash
dotnet test tests/Agrovesto.Backend.Wallet.Tests/Agrovesto.Backend.Wallet.Tests.csproj

# with coverage (produces TestResults/<guid>/coverage.cobertura.xml)
dotnet test tests/Agrovesto.Backend.Wallet.Tests/Agrovesto.Backend.Wallet.Tests.csproj \
  --collect:"XPlat Code Coverage" \
  --settings tests/Agrovesto.Backend.Wallet.Tests/coverlet.runsettings
```

Stack: xUnit, Moq, EF Core in-memory provider for the two `DataContext`-backed units,
`coverlet.collector` for coverage, ReportGenerator for the HTML/summary report in CI.

## What is covered today

| Unit | What the tests pin down |
|---|---|
| `WalletServiceFactory` | provider routing is case-insensitive, unknown providers throw `NotSupportedException`, duplicate `ProviderKey` registrations are refused instead of resolving order-dependently |
| `WalletResponseService<T>` | `Success`/`Pending` are successful (`202` for pending, i.e. wait for the webhook), `Failed` and `Indeterminate` are not, and each uses the status code the wallet service branches on |
| `OtpGenerator` | six-digit codes, requested lengths, tokens are 22-char URL-safe base64 and unique, hashing is deterministic and never stores the input |
| `OtpService` | codes are stored hashed, single use, burned after 5 wrong attempts, expire, are scoped to their purpose, replaced on re-issue, rate limited to 3 per 10 minutes, and PIN-update tokens do not consume the OTP budget, are single use and expire |
| `UserWalletRepository` (PIN members) | BCrypt hashing at rest, wrong PIN increments the counter, 5 failures lock the wallet for 10 minutes, a locked wallet rejects even the correct PIN, a successful PIN clears the counters, changing the PIN re-hashes and clears the lockout |
| `UserWalletController` | unauthenticated transfers and PIN-reset requests return `401`, a `UserId` in the query string cannot override the authenticated user on a transfer, paging values round-trip, and domain exceptions surface as `400` with the domain message |
| `ServiceRuntimeInfo` | service name/version captured, start time is construction time, uptime never goes backwards |
| `DistributedCacheHealthCheck` | healthy on a successful round-trip, `Degraded` (not Unhealthy) when the cache throws or returns a value it did not write, unique probe key per run |
| `RequiredConfigurationHealthCheck` | `Unhealthy` and names the missing settings, whitespace counts as missing, values are never echoed |
| `ServiceHealthResponseWriter` | overall status pass-through, per-check name/status/duration/tags/data/error projection, checks with no tags or data |

Endpoints themselves (`MapServiceHealth`, `/health/live`, `/health/ready`, `/health/uptime`) are
mapped in the host and verified by the CI smoke step rather than by a unit test - see the note
below on what needs an integration suite.

## Coverage scope and the gate

Coverage is deliberately **scoped**, not global. The solution builds ~207k lines of the
shared platform; measuring all of it would report ~2% forever and mean nothing. The include
list in `coverlet.runsettings` names the units that are fully under test, and CI fails when
line coverage of that set drops below 70%.

This is a ratchet: as tests are added for `NomaOSWalletService`, `WalletServiceFactory`
implementations (`MTNMomo`, `EtransactWallet`, `CafeOneWalletService`) and the webhook
handlers, add their namespaces to the include list and raise the floor. Do not widen the
filter to a namespace before that namespace has tests — that trades a meaningful gate for a
cosmetic number.

## What is intentionally unit-tested and what is not

- **Unit-tested here:** pure routing, response normalisation, OTP/PIN security rules and
  controller auth/scoping.
- **Not unit-tested (needs integration tests):** anything that opens a transaction
  (`CreateUserWallet`, `TransferBetweenWallets`, withdrawal reserve/settle/reverse) or
  depends on SQL Server specifics (spatial columns, `CreateExecutionStrategy`, row
  versions). The in-memory provider cannot represent those faithfully, so faking them would
  test the fake rather than the wallet. Those belong in a
  `WebApplicationFactory` + SQL Server (or Testcontainers) suite, which is the next step
  after this one.

## Conventions for new tests

- One test class per unit under test, named `<Unit>Tests`, in a folder mirroring the source
  namespace (`Otp/`, `WalletServices/`, `Repositories/`, `Controllers/`).
- Test names read as a sentence: `ValidateTransactionPin_locks_the_wallet_for_ten_minutes_after_five_failures`.
- No shared `DataContext` between tests — `InMemoryContextFactory.Create()` gives every test
  its own database.
- Assert on behaviour that matters to money or security, not on incidental strings.
