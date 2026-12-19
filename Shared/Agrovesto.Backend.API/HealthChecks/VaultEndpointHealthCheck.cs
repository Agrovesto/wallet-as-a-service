using System.Net;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Agrovesto.Backend.API.HealthChecks;

/// <summary>Checks Vault availability without ever returning credentials or secret payloads.</summary>
public sealed class VaultEndpointHealthCheck : IHealthCheck
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;

    public VaultEndpointHealthCheck(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _environment = environment;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var enabled = _configuration.GetValue<bool>("Vault:Enabled");
        if (!enabled && !_environment.IsDevelopment())
            return HealthCheckResult.Unhealthy("Vault must be enabled outside Development.");

        if (!enabled)
            return HealthCheckResult.Healthy("Vault is disabled for local Development.");

        var address = _configuration["Vault:Address"];
        if (string.IsNullOrWhiteSpace(address))
            address = Environment.GetEnvironmentVariable("VAULT_ADDR");

        if (!Uri.TryCreate(address, UriKind.Absolute, out var vaultUri) ||
            (vaultUri.Scheme != Uri.UriSchemeHttp && vaultUri.Scheme != Uri.UriSchemeHttps))
            return HealthCheckResult.Unhealthy("Vault endpoint is not configured with a valid HTTP(S) address.");

        try
        {
            var client = _httpClientFactory.CreateClient("health");
            using var response = await client.GetAsync(
                new Uri(vaultUri, "/v1/sys/health?standbyok=true&perfstandbyok=true"),
                cancellationToken);

            if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.TooManyRequests ||
                (int)response.StatusCode is 472 or 473)
                return HealthCheckResult.Healthy("Vault endpoint is reachable.");

            return HealthCheckResult.Unhealthy($"Vault health endpoint returned HTTP {(int)response.StatusCode}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return HealthCheckResult.Unhealthy("Vault endpoint is unavailable.", exception);
        }
    }
}
