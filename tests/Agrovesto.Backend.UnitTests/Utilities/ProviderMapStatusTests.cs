using Agrovesto.Backend.Infrastructure.Utilities;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class ProviderMapStatusTests
{
    [Theory]
    [InlineData("success", "SUCCESS")]
    [InlineData("SUCCESS", "SUCCESS")]
    [InlineData("successful", "SUCCESS")]
    [InlineData("Completed", "SUCCESS")]
    [InlineData("failed", "FAILED")]
    [InlineData("ERROR", "FAILED")]
    [InlineData("pending", "PENDING")]
    [InlineData("unknown", "FAILED")]
    [InlineData(null, "FAILED")]
    public void MapStatus_NormalizesProviderStatus(string input, string expected)
    {
        Assert.Equal(expected, ProviderMapStatus.MapStatus(input));
    }
}
