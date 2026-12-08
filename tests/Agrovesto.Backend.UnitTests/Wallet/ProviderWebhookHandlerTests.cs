using System.Security.Cryptography;
using System.Text;
using Agrovesto.Backend.Infrastructure.ExternalServices.BGService;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Agrovesto.Backend.UnitTests.Wallet;

public class ProviderWebhookHandlerTests
{
    private const string Payload = "{\"data\":{\"reference\":\"txn-1\",\"status\":\"success\",\"amount\":25000,\"currency\":\"NGN\"}}";
    private const string PaystackSecret = "paystack-secret";

    [Fact]
    public async Task Paystack_AcceptsValidHmacSignature()
    {
        var handler = new PaystackWebhookHandler(CreateConfiguration(
            ("Paystack:SecretKey", PaystackSecret)));
        var request = new DefaultHttpContext().Request;
        request.Headers["x-paystack-signature"] = ComputePaystackSignature(Payload, PaystackSecret);

        var isValid = await handler.ValidateSignatureAsync(request, Payload);

        Assert.True(isValid);
    }

    [Fact]
    public async Task Paystack_RejectsInvalidHmacSignature()
    {
        var handler = new PaystackWebhookHandler(CreateConfiguration(
            ("Paystack:SecretKey", PaystackSecret)));
        var request = new DefaultHttpContext().Request;
        request.Headers["x-paystack-signature"] = "invalid";

        var isValid = await handler.ValidateSignatureAsync(request, Payload);

        Assert.False(isValid);
    }

    [Fact]
    public async Task Paystack_ParsesReferenceStatusAndAmountInMajorUnits()
    {
        var handler = new PaystackWebhookHandler(CreateConfiguration(
            ("Paystack:SecretKey", PaystackSecret)));
        var request = new DefaultHttpContext().Request;
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(Payload));

        var result = await handler.ParseAsync(request);

        Assert.Equal("txn-1", result.TransactionReference);
        Assert.Equal("SUCCESS", result.Status);
        Assert.Equal(250m, result.Amount!.Value);
        Assert.Equal("NGN", result.Currency);
    }

    [Theory]
    [InlineData("flutterwave-secret", true)]
    [InlineData("wrong-secret", false)]
    public async Task Flutterwave_ValidatesSecretHash(string suppliedSecret, bool expected)
    {
        var handler = new FlutterwaveWebhookHandler(CreateConfiguration(
            ("Flutterwave:SecretHash", "flutterwave-secret")));
        var request = new DefaultHttpContext().Request;
        request.Headers["verif-hash"] = suppliedSecret;

        var isValid = await handler.ValidateSignatureAsync(request, Payload);

        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData("mtn-key", true)]
    [InlineData("wrong-key", false)]
    public async Task Mtn_ValidatesSubscriptionKey(string suppliedKey, bool expected)
    {
        var handler = new MtnMomoWebhookHandler(CreateConfiguration(
            ("MTN:SubscriptionKey", "mtn-key")));
        var request = new DefaultHttpContext().Request;
        request.Headers["Ocp-Apim-Subscription-Key"] = suppliedKey;

        var isValid = await handler.ValidateSignatureAsync(request, Payload);

        Assert.Equal(expected, isValid);
    }

    private static IConfiguration CreateConfiguration(params (string Key, string Value)[] values)
    {
        var settings = new Dictionary<string, string?>();
        foreach (var (key, value) in values)
            settings[key] = value;

        return new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
    }

    private static string ComputePaystackSignature(string payload, string secret)
    {
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
