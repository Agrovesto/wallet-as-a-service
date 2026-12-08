using Agrovesto.Backend.Infrastructure.ExternalServices.NotificationService;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class OtpGeneratorTests
{
    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void Generate_ReturnsNumericCodeWithRequestedLength(int length)
    {
        var code = OtpGenerator.Generate(length);

        Assert.Equal(length, code.Length);
        Assert.Matches("^[0-9]+$", code);
    }

    [Fact]
    public void GenerateToken_ReturnsUrlSafeTokenWithFullGuidEntropyRepresentation()
    {
        var token = OtpGenerator.GenerateToken();

        Assert.Equal(22, token.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", token);
        Assert.DoesNotContain("=", token);
    }

    [Fact]
    public void GenerateToken_ReturnsDistinctTokens()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => OtpGenerator.GenerateToken()).ToArray();

        Assert.Equal(tokens.Length, tokens.Distinct().Count());
    }

    [Fact]
    public void Hash_ReturnsKnownBase64Sha256Digest()
    {
        var hash = OtpGenerator.Hash("123456");

        Assert.Equal("jZae727K08KaOmKSgOaGzww/XVqGr/PKEgIMkjrcbJI=", hash);
    }

    [Fact]
    public void Hash_IsDeterministic()
    {
        Assert.Equal(OtpGenerator.Hash("123456"), OtpGenerator.Hash("123456"));
        Assert.NotEqual(OtpGenerator.Hash("123456"), OtpGenerator.Hash("654321"));
    }
}
