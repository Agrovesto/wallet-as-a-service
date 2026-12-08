using Agrovesto.Backend.Infrastructure.ExternalServices.WalletServices;

namespace Agrovesto.Backend.Wallet.Tests.WalletServices;

/// <summary>
/// The factory is what decides which money-movement implementation a request is routed to,
/// so a regression here misroutes real funds. These tests lock down the contract:
/// key match is case-insensitive, unknown keys fail loudly, and duplicate registrations
/// are refused instead of silently resolving "the first one".
/// </summary>
public class WalletServiceFactoryTests
{
    private static IGenericWalletService Wallet(string providerKey)
    {
        var wallet = new Mock<IGenericWalletService>();
        wallet.SetupGet(x => x.ProviderKey).Returns(providerKey);
        return wallet.Object;
    }

    private static WalletServiceFactory Factory(params IGenericWalletService[] wallets) =>
        new(Mock.Of<IServiceProvider>(), wallets);

    [Fact]
    public void GetService_returns_the_wallet_that_matches_the_key()
    {
        var momo = Wallet("Momo");
        var etransact = Wallet("Etransact");

        var factory = Factory(momo, etransact);

        Assert.Same(momo, factory.GetService("Momo"));
        Assert.Same(etransact, factory.GetService("Etransact"));
    }

    [Theory]
    [InlineData("momo")]
    [InlineData("MOMO")]
    [InlineData("MoMo")]
    public void GetService_matches_the_provider_key_case_insensitively(string requestedKey)
    {
        var momo = Wallet("Momo");

        var resolved = Factory(momo).GetService(requestedKey);

        Assert.Same(momo, resolved);
    }

    [Fact]
    public void GetService_throws_NotSupportedException_for_an_unknown_provider()
    {
        var factory = Factory(Wallet("Momo"));

        var exception = Assert.Throws<NotSupportedException>(() => factory.GetService("Sterling"));

        Assert.Contains("Sterling", exception.Message);
    }

    [Fact]
    public void GetService_throws_NotSupportedException_for_an_empty_key()
    {
        var factory = Factory(Wallet("Momo"));

        Assert.Throws<NotSupportedException>(() => factory.GetService(string.Empty));
    }

    [Fact]
    public void GetService_refuses_to_run_when_two_wallets_claim_the_same_key()
    {
        // Two implementations registered under one key would make routing order-dependent,
        // i.e. the same request could debit through different providers after a redeploy.
        var factory = Factory(Wallet("Momo"), Wallet("momo"));

        var exception = Assert.Throws<InvalidOperationException>(() => factory.GetService("Momo"));

        Assert.Contains("Duplicate wallet provider keys", exception.Message);
    }

    [Fact]
    public void GetService_with_no_registrations_throws_NotSupportedException()
    {
        var factory = Factory();

        Assert.Throws<NotSupportedException>(() => factory.GetService("Momo"));
    }
}
