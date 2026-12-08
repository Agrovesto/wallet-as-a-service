using Agrovesto.Backend.Core.Enums;
using Agrovesto.Backend.Core.Exceptions;
using Agrovesto.Backend.Core.Interfaces.Repositories;
using Agrovesto.Backend.Core.Interfaces.Services;
using Agrovesto.Backend.Core.Models.Businesses;
using Agrovesto.Backend.Core.Models.Businesses.Wallets;
using Agrovesto.Backend.Core.V2.Onboarding;
using Agrovesto.Backend.Infrastructure.DB;
using Agrovesto.Backend.Infrastructure.ExternalServices.NotificationService;
using Agrovesto.Backend.Infrastructure.ExternalServices.WalletServices;
using Agrovesto.Backend.Infrastructure.Logic.Repositories.V2;
using Agrovesto.Backend.Infrastructure.V2.Internal;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Agrovesto.Backend.UnitTests.Wallet;

public class NomaOSWalletServicePinTests
{
    private const string UserId = "user-123";
    private const long WalletId = 42;

    private readonly Mock<IUserWalletRepository> _wallets = new();
    private readonly Mock<IOtpService> _otp = new();
    private readonly NomaOSWalletService _service;

    public NomaOSWalletServicePinTests()
    {
        _service = new NomaOSWalletService(
            Mock.Of<IBusinessRepository>(),
            Mock.Of<IOnboardingRepository>(),
            _wallets.Object,
            Mock.Of<IWalletProviderRepository>(),
            Mock.Of<IWalletServiceFactory>(),
            null!,
            Mock.Of<IMTNMomo>(),
            Mock.Of<IInputFinancingRepository>(),
            NullLogger<NomaOSWalletService>.Instance,
            _otp.Object,
            Mock.Of<IAWSService>(),
            Mock.Of<INotificationService>(),
            Mock.Of<IConfiguration>());
    }

    [Fact]
    public async Task ValidateWalletPin_Throws_WhenPinIsMissing()
    {
        var request = new ValidateWalletPinRequest { WalletId = WalletId, Pin = " " };

        var exception = await Assert.ThrowsAsync<BaseException>(() =>
            _service.ValidateWalletPin(request, CreateArgs()));

        Assert.Equal("Transaction PIN is required", exception.Message);
        _wallets.Verify(x => x.GetWalletById(It.IsAny<UserWalletParams>()), Times.Never);
    }

    [Fact]
    public async Task ValidateWalletPin_Throws_WhenWalletIsNotFound()
    {
        _wallets.Setup(x => x.GetWalletById(It.IsAny<UserWalletParams>()))
            .ReturnsAsync((UserWalletDetailResponseModel)null!);

        var exception = await Assert.ThrowsAsync<BaseException>(() =>
            _service.ValidateWalletPin(
                new ValidateWalletPinRequest { WalletId = WalletId, Pin = "1234" },
                CreateArgs()));

        Assert.Equal("Wallet not found", exception.Message);
        _otp.Verify(x => x.GenerateTokenAsync(It.IsAny<string>(), It.IsAny<OtpPurpose>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ValidateWalletPin_ReturnsFailure_WhenPinIsInvalid()
    {
        SetupWallet();
        _wallets.Setup(x => x.ValidateTransactionPin(WalletId, "0000"))
            .ThrowsAsync(new Exception("Invalid transaction PIN"));

        var result = await _service.ValidateWalletPin(
            new ValidateWalletPinRequest { WalletId = WalletId, Pin = "0000" },
            CreateArgs());

        Assert.False(result.status);
        Assert.Equal("Invalid transaction PIN", result.message);
        Assert.Null(result.token);
        _otp.Verify(x => x.GenerateTokenAsync(It.IsAny<string>(), It.IsAny<OtpPurpose>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ValidateWalletPin_ReturnsSingleUseToken_WhenPinIsValid()
    {
        SetupWallet();
        _wallets.Setup(x => x.ValidateTransactionPin(WalletId, "1234"))
            .Returns(Task.CompletedTask);

        var expectedToken = new TokenResult
        {
            Token = "single-use-token",
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(3)
        };
        _otp.Setup(x => x.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate, It.IsAny<int>()))
            .ReturnsAsync(expectedToken);

        var result = await _service.ValidateWalletPin(
            new ValidateWalletPinRequest { WalletId = WalletId, Pin = "1234" },
            CreateArgs());

        Assert.True(result.status);
        Assert.Same(expectedToken, result.token);
        _otp.Verify(x => x.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate, It.IsAny<int>()), Times.Once);
    }

    [Fact]
    public async Task UpdateWalletPin_Throws_WhenTokenIsMissing()
    {
        var exception = await Assert.ThrowsAsync<BaseException>(() =>
            _service.UpdateWalletPin(
                new UpdateWalletPinRequest { WalletId = WalletId, NewPin = "1234", ConfirmNewPin = "1234", Token = " " },
                CreateArgs()));

        Assert.Equal("Token is required", exception.Message);
    }

    [Fact]
    public async Task UpdateWalletPin_ReturnsFailure_WhenTokenIsInvalid()
    {
        _otp.Setup(x => x.ValidateTokenAsync(UserId, "bad-token", OtpPurpose.WalletPinUpdate))
            .ReturnsAsync((false, "Invalid token"));

        var result = await _service.UpdateWalletPin(
            new UpdateWalletPinRequest { WalletId = WalletId, NewPin = "1234", ConfirmNewPin = "1234", Token = "bad-token" },
            CreateArgs());

        Assert.False(result.status);
        Assert.Equal("Invalid token", result.message);
        _wallets.Verify(x => x.UpdateTransactionPin(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateWalletPin_ReturnsFailure_WhenConfirmationDoesNotMatch()
    {
        _otp.Setup(x => x.ValidateTokenAsync(UserId, "token", OtpPurpose.WalletPinUpdate))
            .ReturnsAsync((true, "Token is valid"));

        var result = await _service.UpdateWalletPin(
            new UpdateWalletPinRequest { WalletId = WalletId, NewPin = "1234", ConfirmNewPin = "5678", Token = "token" },
            CreateArgs());

        Assert.False(result.status);
        Assert.Equal("New PIN and confirmation PIN do not match", result.message);
        _wallets.Verify(x => x.UpdateTransactionPin(It.IsAny<long>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateWalletPin_UpdatesPinAndInvalidatesToken_WhenValid()
    {
        SetupWallet();
        _otp.Setup(x => x.ValidateTokenAsync(UserId, "token", OtpPurpose.WalletPinUpdate))
            .ReturnsAsync((true, "Token is valid"));

        var result = await _service.UpdateWalletPin(
            new UpdateWalletPinRequest { WalletId = WalletId, NewPin = "5678", ConfirmNewPin = "5678", Token = "token" },
            CreateArgs());

        Assert.True(result.status);
        _wallets.Verify(x => x.UpdateTransactionPin(WalletId, "5678"), Times.Once);
        _otp.Verify(x => x.InvalidateTokenAsync(UserId, "token", OtpPurpose.WalletPinUpdate), Times.Once);
    }

    [Fact]
    public async Task SendWalletPinResetOtp_Throws_WhenChannelIsInvalid()
    {
        var exception = await Assert.ThrowsAsync<BaseException>(() =>
            _service.SendWalletPinResetOtp(
                new SendPinResetOtpRequest { Channel = (Channel)0 },
                CreateArgs()));

        Assert.Equal("A delivery channel of SMS or Email is required", exception.Message);
    }

    [Fact]
    public async Task VerifyWalletPinResetOtp_Throws_WhenCodeIsMissing()
    {
        var exception = await Assert.ThrowsAsync<BaseException>(() =>
            _service.VerifyWalletPinResetOtp(
                new VerifyPinResetOtpRequest { Code = " " },
                CreateArgs()));

        Assert.Equal("Reset code is required", exception.Message);
    }

    private void SetupWallet()
    {
        _wallets.Setup(x => x.GetWalletById(It.IsAny<UserWalletParams>()))
            .ReturnsAsync(new UserWalletDetailResponseModel
            {
                Id = WalletId,
                UserId = UserId,
                IsActive = true
            });
    }

    private static WalletQueryParams CreateArgs() => new()
    {
        UserId = UserId,
        businessCode = "business-1",
        env = "Test"
    };
}
