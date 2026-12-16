using Agrovesto.Backend.Infrastructure.Utilities;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class HashingHelperTests
{
    [Fact]
    public void ComputeSha256Hash_ReturnsKnownLowercaseHexDigest()
    {
        var hash = HashingHelper.ComputeSha256Hash("abc");

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
    }

    [Fact]
    public void ComputeSha256Hash_ReturnsKnownDigest_ForEmptyInput()
    {
        var hash = HashingHelper.ComputeSha256Hash(string.Empty);

        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", hash);
    }
}
