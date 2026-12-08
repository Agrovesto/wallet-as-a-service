using Agrovesto.Backend.Infrastructure.ExternalServices.WalletServices;

namespace Agrovesto.Backend.Wallet.Tests.WalletServices;

/// <summary>
/// <see cref="WalletResponseService{T}"/> is the shape every provider result is normalised
/// into before the wallet service decides whether to credit, debit or reconcile. The
/// distinction between "Pending", "Indeterminate" and "Failed" drives whether money is
/// retried or flagged, so each factory is pinned here.
/// </summary>
public class WalletResponseServiceTests
{
    private sealed record Payload(string Reference);

    [Fact]
    public void Success_is_successful_and_carries_the_payload()
    {
        var payload = new Payload("TX-1");

        var result = WalletResponseService<Payload>.Success(payload);

        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal("Success", result.Status);
        Assert.Same(payload, result.Data);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void Success_honours_a_custom_message_and_status_code()
    {
        var result = WalletResponseService<Payload>.Success(new Payload("TX-2"), "accepted", 201);

        Assert.Equal(201, result.StatusCode);
        Assert.Equal("accepted", result.Message);
    }

    [Fact]
    public void Pending_is_treated_as_successful_with_202()
    {
        // A pending collection is not a failure: the caller must wait for the provider
        // webhook rather than telling the user the top-up failed.
        var result = WalletResponseService<Payload>.Pending(new Payload("TX-3"));

        Assert.True(result.IsSuccess);
        Assert.Equal(202, result.StatusCode);
        Assert.Equal("Pending", result.Status);
        Assert.NotNull(result.Data);
    }

    [Fact]
    public void Failed_is_not_successful_and_drops_the_payload()
    {
        var result = WalletResponseService<Payload>.Failed("provider said no");

        Assert.False(result.IsSuccess);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("Failed", result.Status);
        Assert.Equal("provider said no", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public void Indeterminate_is_not_successful_and_uses_502()
    {
        // Used when the provider call timed out and we genuinely do not know the outcome.
        var result = WalletResponseService<Payload>.Indeterminate("timed out");

        Assert.False(result.IsSuccess);
        Assert.Equal(502, result.StatusCode);
        Assert.Equal("Unknown", result.Status);
        Assert.Null(result.Data);
    }

    [Fact]
    public void Success_and_Pending_supply_a_default_message()
    {
        var success = WalletResponseService<Payload>.Success(new Payload("TX-4"));
        var pending = WalletResponseService<Payload>.Pending(new Payload("TX-5"));

        Assert.False(string.IsNullOrWhiteSpace(success.Message));
        Assert.False(string.IsNullOrWhiteSpace(pending.Message));
    }
}
