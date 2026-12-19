using Amazon.Runtime;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VaultSharp.V1.AuthMethods.Custom;
using VaultSharp.V1.Commons;

namespace Agrovesto.Backend.API.Vault;

/// <summary>
/// Performs a fresh SigV4-signed STS GetCallerIdentity login with the workload's
/// AWS credentials. ECS supplies those credentials from the task role; no key or
/// AppRole SecretID is stored in the container environment.
/// </summary>
public static class VaultAwsIamAuth
{
    private const string StsBody = "Action=GetCallerIdentity&Version=2011-06-15";
    private const string ContentType = "application/x-www-form-urlencoded; charset=utf-8";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static CustomAuthMethodInfo Create(string vaultAddress, string roleName, string region, string serverId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vaultAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        ArgumentException.ThrowIfNullOrWhiteSpace(region);
        ArgumentException.ThrowIfNullOrWhiteSpace(serverId);

        return new CustomAuthMethodInfo("custom",
            () => LoginAsync(vaultAddress, roleName, region, serverId));
    }

    public static async Task<AuthInfo> LoginAsync(
        string vaultAddress,
        string roleName,
        string region,
        string serverId)
    {
        var credentialsProvider = FallbackCredentialsFactory.GetCredentials();
        var credentials = await credentialsProvider.GetCredentialsAsync().ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credentials.AccessKey) ||
            string.IsNullOrWhiteSpace(credentials.SecretKey))
        {
            throw new InvalidOperationException("AWS task-role credentials are unavailable for Vault IAM authentication.");
        }

        var signedHeaders = CreateSignedHeaders(
            credentials.AccessKey,
            credentials.SecretKey,
            credentials.Token,
            region,
            serverId,
            DateTimeOffset.UtcNow);

        var stsUrl = $"https://sts.{region}.amazonaws.com/";
        var loginPayload = JsonSerializer.Serialize(new
        {
            role = roleName,
            iam_http_request_method = "POST",
            iam_request_url = Convert.ToBase64String(Encoding.UTF8.GetBytes(stsUrl)),
            iam_request_body = Convert.ToBase64String(Encoding.UTF8.GetBytes(StsBody)),
            iam_request_headers = Convert.ToBase64String(Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(signedHeaders)))
        });

        var loginUri = $"{vaultAddress.TrimEnd('/')}/v1/auth/aws/login";
        using var request = new HttpRequestMessage(HttpMethod.Post, loginUri)
        {
            Content = new StringContent(loginPayload, Encoding.UTF8, "application/json")
        };

        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException(
                $"Vault AWS IAM login failed with HTTP {(int)response.StatusCode}.");
        }

        await using var responseStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(responseStream).ConfigureAwait(false);
        if (!document.RootElement.TryGetProperty("auth", out var auth) ||
            !auth.TryGetProperty("client_token", out var tokenElement))
        {
            throw new InvalidOperationException("Vault AWS IAM login response did not contain an authentication token.");
        }

        var token = tokenElement.GetString();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Vault AWS IAM login returned an empty authentication token.");
        }

        return new AuthInfo
        {
            ClientToken = token,
            LeaseDurationSeconds = auth.TryGetProperty("lease_duration", out var lease)
                ? lease.GetInt32()
                : 900,
            Renewable = !auth.TryGetProperty("renewable", out var renewable) || renewable.GetBoolean(),
            Policies = ReadStringArray(auth, "policies"),
            Metadata = ReadStringMap(auth, "metadata")
        };
    }

    /// <summary>
    /// Creates the exact signed header set forwarded by Vault to regional AWS STS.
    /// Public to permit deterministic tests with a fixed timestamp and fake credentials.
    /// </summary>
    public static SortedDictionary<string, string> CreateSignedHeaders(
        string accessKey,
        string secretKey,
        string? sessionToken,
        string region,
        string serverId,
        DateTimeOffset timestamp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(secretKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(region);
        ArgumentException.ThrowIfNullOrWhiteSpace(serverId);

        var date = timestamp.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var amzDate = timestamp.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var host = $"sts.{region}.amazonaws.com";

        var canonical = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["content-type"] = ContentType,
            ["host"] = host,
            ["x-amz-date"] = amzDate,
            ["x-vault-aws-iam-server-id"] = serverId
        };
        if (!string.IsNullOrWhiteSpace(sessionToken))
        {
            canonical["x-amz-security-token"] = sessionToken;
        }

        var canonicalHeaders = string.Concat(canonical.Select(pair =>
            $"{pair.Key}:{NormalizeHeaderValue(pair.Value)}\n"));
        var signedHeaders = string.Join(";", canonical.Keys);
        var payloadHash = Sha256Hex(StsBody);
        var canonicalRequest = $"POST\n/\n\n{canonicalHeaders}\n{signedHeaders}\n{payloadHash}";
        var scope = $"{date}/{region}/sts/aws4_request";
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{scope}\n{Sha256Hex(canonicalRequest)}";

        var dateKey = Hmac(Encoding.UTF8.GetBytes($"AWS4{secretKey}"), date);
        var regionKey = Hmac(dateKey, region);
        var serviceKey = Hmac(regionKey, "sts");
        var signingKey = Hmac(serviceKey, "aws4_request");
        var signature = Convert.ToHexString(Hmac(signingKey, stringToSign)).ToLowerInvariant();

        var result = new SortedDictionary<string, string>(canonical, StringComparer.Ordinal)
        {
            ["authorization"] =
                $"AWS4-HMAC-SHA256 Credential={accessKey}/{scope}, SignedHeaders={signedHeaders}, Signature={signature}"
        };
        return result;
    }

    private static string NormalizeHeaderValue(string value)
        => string.Join(" ", value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Sha256Hex(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static byte[] Hmac(byte[] key, string value)
        => Hmac(key, Encoding.UTF8.GetBytes(value));

    private static byte[] Hmac(byte[] key, byte[] value)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(value);
    }

    private static List<string> ReadStringArray(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return [];
        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!)
            .ToList();
    }

    private static Dictionary<string, string> ReadStringMap(JsonElement parent, string name)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
            return result;

        foreach (var property in value.EnumerateObject())
        {
            result[property.Name] = property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString() ?? string.Empty
                : property.Value.ToString();
        }
        return result;
    }
}
