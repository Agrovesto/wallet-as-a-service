using Agrovesto.Backend.Infrastructure.ExternalServices.NotificationService;

namespace Agrovesto.Backend.Wallet.Tests.Otp;

/// <summary>
/// <see cref="OtpGenerator"/> produces the PIN-reset codes and the short-lived PIN-update
/// tokens. Its two properties that matter: codes are unpredictable and tokens are unique
/// and URL-safe.
/// </summary>
public class OtpGeneratorTests
{
    [Fact]
    public void Generate_produces_six_digits_by_default()
    {
        var code = OtpGenerator.Generate();

        Assert.Equal(6, code.Length);
        Assert.All(code, character => Assert.True(char.IsDigit(character)));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void Generate_honours_the_requested_length(int length)
    {
        var code = OtpGenerator.Generate(length);

        Assert.Equal(length, code.Length);
        Assert.All(code, character => Assert.True(char.IsDigit(character)));
    }

    [Fact]
    public void Generate_does_not_repeat_the_same_code()
    {
        var codes = Enumerable.Range(0, 25).Select(_ => OtpGenerator.Generate()).ToHashSet();

        // With 10^6 possible six-digit codes, 25 draws colliding would mean the RNG is not
        // being reseeded per call.
        Assert.True(codes.Count > 20, $"Expected mostly distinct codes, got {codes.Count} distinct out of 25.");
    }

    [Fact]
    public void GenerateToken_is_url_safe_base64_of_a_guid()
    {
        var token = OtpGenerator.GenerateToken();

        // 16 bytes of GUID entropy -> 22 base64 characters once padding is trimmed.
        Assert.Equal(22, token.Length);
        Assert.False(token.Contains('+'), "token must be URL-safe");
        Assert.False(token.Contains('/'), "token must be URL-safe");
        Assert.False(token.Contains('='), "token must be unpadded");
    }

    [Fact]
    public void GenerateToken_is_unique_per_call()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => OtpGenerator.GenerateToken()).ToHashSet();

        Assert.Equal(200, tokens.Count);
    }

    [Fact]
    public void Hash_is_deterministic_and_never_returns_the_input()
    {
        const string code = "123456";

        var first = OtpGenerator.Hash(code);
        var second = OtpGenerator.Hash(code);

        Assert.Equal(first, second);
        Assert.NotEqual(code, first);
        Assert.Equal(OtpGenerator.Hash("654321"), OtpGenerator.Hash("654321"));
        Assert.NotEqual(first, OtpGenerator.Hash("654321"));
    }
}
