using Agrovesto.Backend.Infrastructure.ExternalServices.WalletServices;

namespace Agrovesto.Backend.UnitTests.Wallet;

public class WalletResponseServiceTests
{
    [Fact]
    public void Success_SetsSuccessStatusCodeAndData()
    {
        var response = WalletResponseService<string>.Success("payload");

        Assert.True(response.IsSuccess);
        Assert.Equal(200, response.StatusCode);
        Assert.Equal("Success", response.Status);
        Assert.Equal("payload", response.Data);
    }

    [Fact]
    public void Success_UsesCustomMessageAndStatusCode()
    {
        var response = WalletResponseService<string>.Success("payload", "created", 201);

        Assert.Equal("created", response.Message);
        Assert.Equal(201, response.StatusCode);
    }

    [Fact]
    public void Pending_IsSuccessfulButPending()
    {
        var response = WalletResponseService<string>.Pending("payload");

        Assert.True(response.IsSuccess);
        Assert.Equal(202, response.StatusCode);
        Assert.Equal("Pending", response.Status);
        Assert.Equal("payload", response.Data);
    }

    [Fact]
    public void Failed_IsUnsuccessfulAndHasNoData()
    {
        var response = WalletResponseService<string>.Failed("declined");

        Assert.False(response.IsSuccess);
        Assert.Equal(400, response.StatusCode);
        Assert.Equal("Failed", response.Status);
        Assert.Equal("declined", response.Message);
        Assert.Null(response.Data);
    }

    [Fact]
    public void Indeterminate_UsesUnknownStatusAndDefault502()
    {
        var response = WalletResponseService<string>.Indeterminate("timeout");

        Assert.False(response.IsSuccess);
        Assert.Equal(502, response.StatusCode);
        Assert.Equal("Unknown", response.Status);
        Assert.Equal("timeout", response.Message);
        Assert.Null(response.Data);
    }
}
