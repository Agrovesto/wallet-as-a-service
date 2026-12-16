using Agrovesto.Backend.Core.Models.Common;
using Agrovesto.Backend.Infrastructure.ExternalServices;
using Microsoft.Extensions.Options;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class EncryptionServiceTests
{
    private readonly EncryptionService _service = new(Options.Create(new AesOptions
    {
        Key = "12345678901234567890123456789012",
        Iv = "1234567890123456"
    }));

    [Fact]
    public void EncryptThenDecrypt_RoundTripsPlaintext()
    {
        const string plaintext = "wallet-pin-1234";

        var encrypted = _service.EncryptAes(plaintext);
        var decrypted = _service.DecryptAes(encrypted);

        Assert.NotEqual(plaintext, encrypted);
        Assert.Equal(plaintext, decrypted);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("symbols !@#$%^&*() and Unicode: ₦")]
    public void EncryptThenDecrypt_HandlesRepresentativeText(string plaintext)
    {
        var encrypted = _service.EncryptAes(plaintext);

        Assert.Equal(plaintext, _service.DecryptAes(encrypted));
    }
}
