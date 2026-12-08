using System.Diagnostics;
using Agrovesto.Backend.Core.Enums;
using Agrovesto.Backend.Core.Exceptions;
using System.Net;
using Agrovesto.Backend.Core.Interfaces.Repositories;
using Agrovesto.Backend.Core.Interfaces.Services;
using Agrovesto.Backend.Core.Models.Businesses;
using Agrovesto.Backend.Core.Models.Businesses.Wallets;
using Agrovesto.Backend.Core.V2.Onboarding;
using Agrovesto.Backend.Infrastructure.ExternalServices.NotificationService;
using Agrovesto.Backend.Infrastructure.ExternalServices.WalletServices;
using Agrovesto.Backend.Infrastructure.Logic.Repositories.V2;
using Agrovesto.Backend.Infrastructure.V2.Internal;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Agrovesto.Backend.UnitTests.Wallet;

public class NomaOSWalletServiceObservabilityTests
{
    [Fact]
    public async Task ValidateWalletPin_RecordsActivity_WhenPinIsMissing()
    {
        var service = CreateService();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Agrovesto.NomaOS",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        var stopped = new List<Activity>();
        listener.ActivityStopped = stopped.Add;
        ActivitySource.AddActivityListener(listener);

        var exception = await Assert.ThrowsAsync<BaseException>(() => service.ValidateWalletPin(
            new ValidateWalletPinRequest { WalletId = 42, Pin = " " },
            CreateArgs()));

        Assert.Equal(HttpStatusCode.BadRequest, exception.HttpStatusCode);
        Assert.Contains(stopped, activity =>
            activity.OperationName == "wallet.validate_pin" &&
            Equals(activity.GetTagItem("wallet.validation_outcome"), "invalid_pin"));
    }

    private static NomaOSWalletService CreateService() => new(
        Mock.Of<IBusinessRepository>(),
        Mock.Of<IOnboardingRepository>(),
        Mock.Of<IUserWalletRepository>(),
        Mock.Of<IWalletProviderRepository>(),
        Mock.Of<IWalletServiceFactory>(),
        null!,
        Mock.Of<IMTNMomo>(),
        Mock.Of<IInputFinancingRepository>(),
        NullLogger<NomaOSWalletService>.Instance,
        Mock.Of<IOtpService>(),
        Mock.Of<IAWSService>(),
        Mock.Of<INotificationService>(),
        Mock.Of<IConfiguration>());

    private static WalletQueryParams CreateArgs() => new()
    {
        UserId = "observability-user",
        env = "test"
    };
}
