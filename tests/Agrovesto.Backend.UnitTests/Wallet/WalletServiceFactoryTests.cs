using Agrovesto.Backend.Infrastructure.ExternalServices.WalletServices;
using Moq;

namespace Agrovesto.Backend.UnitTests.Wallet;

public class WalletServiceFactoryTests
{
    private readonly Mock<IServiceProvider> _serviceProvider = new();
    private readonly Mock<IGenericWalletService> _momo = CreateWallet("Momo");
    private readonly Mock<IGenericWalletService> _etransact = CreateWallet("Etransact");

    [Fact]
    public void GetService_ReturnsMatchingProvider_IgnoringCase()
    {
        var factory = CreateFactory(_momo.Object, _etransact.Object);

        var result = factory.GetService("mOmO");

        Assert.Same(_momo.Object, result);
    }

    [Fact]
    public void GetService_ReturnsEtransactProvider()
    {
        var factory = CreateFactory(_momo.Object, _etransact.Object);

        var result = factory.GetService("ETRANSACT");

        Assert.Same(_etransact.Object, result);
    }

    [Fact]
    public void GetService_Throws_WhenProviderIsNotRegistered()
    {
        var factory = CreateFactory(_momo.Object);

        var exception = Assert.Throws<NotSupportedException>(() => factory.GetService("FCMB"));

        Assert.Contains("FCMB", exception.Message);
    }

    [Fact]
    public void GetService_Throws_WhenProviderKeysAreDuplicated()
    {
        var duplicate = CreateWallet("momo");
        var factory = CreateFactory(_momo.Object, duplicate.Object, _etransact.Object);

        var exception = Assert.Throws<InvalidOperationException>(() => factory.GetService("Momo"));

        Assert.Contains("Duplicate wallet provider keys", exception.Message);
        Assert.Contains("Momo", exception.Message);
    }

    [Fact]
    public void GetService_Throws_WhenNoProvidersAreRegistered()
    {
        var factory = CreateFactory();

        Assert.Throws<NotSupportedException>(() => factory.GetService("Momo"));
    }

    private WalletServiceFactory CreateFactory(params IGenericWalletService[] wallets) =>
        new(_serviceProvider.Object, wallets);

    private static Mock<IGenericWalletService> CreateWallet(string providerKey)
    {
        var wallet = new Mock<IGenericWalletService>();
        wallet.SetupGet(x => x.ProviderKey).Returns(providerKey);
        return wallet;
    }
}
