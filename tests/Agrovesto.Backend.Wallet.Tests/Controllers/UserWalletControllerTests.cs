using Agrovesto.Backend.API.Controllers.V2.Internal;
using Agrovesto.Backend.Core.CoreUtils;
using Agrovesto.Backend.Core.Enums;
using Agrovesto.Backend.Core.Exceptions;
using Agrovesto.Backend.Core.Models.Businesses;
using Agrovesto.Backend.Core.Models.Businesses.Wallets;
using Agrovesto.Backend.Infrastructure.ExternalServices.BGService;
using Agrovesto.Backend.Infrastructure.V2.Internal;
using Agrovesto.Backend.Wallet.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Agrovesto.Backend.Wallet.Tests.Controllers;

/// <summary>
/// Controller-level tests for the two things that must never regress: an unauthenticated
/// caller cannot move money, and the caller cannot make the service act on a different
/// user by passing someone else's id in the query string.
/// </summary>
public class UserWalletControllerTests
{
    private const string AuthenticatedUser = "user-owner";
    private const string AnotherUser = "user-victim";

    private static UserWalletController CreateController(
        Mock<INomaOSWalletService> walletManager,
        string? authenticatedUserId)
    {
        return new UserWalletController(
            FakeJwt.AccessorFor(authenticatedUserId),
            Mock.Of<IWebhookRouter>(),
            walletManager.Object);
    }

    private static Mock<INomaOSWalletService> WalletManager() => new(MockBehavior.Strict);

    [Fact]
    public async Task TransferBetweenWallets_without_a_session_returns_401()
    {
        var walletManager = WalletManager();

        var controller = CreateController(walletManager, authenticatedUserId: null);

        var result = await controller.TransferBetweenWallets(new WalletTransferRequest(), new WalletQueryParams());

        var unauthorized = Assert.IsType<UnauthorizedObjectResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, unauthorized.StatusCode);
        walletManager.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TransferBetweenWallets_ignores_a_user_id_supplied_in_the_query_string()
    {
        WalletQueryParams? captured = null;
        var walletManager = WalletManager();
        walletManager
            .Setup(x => x.TransferBetweenWallets(It.IsAny<WalletTransferRequest>(), It.IsAny<WalletQueryParams>()))
            .Callback<WalletTransferRequest, WalletQueryParams>((_, query) => captured = query)
            .ReturnsAsync((true, "ok", new WalletTransferReceipt()));

        var controller = CreateController(walletManager, AuthenticatedUser);

        var result = await controller.TransferBetweenWallets(
            new WalletTransferRequest(),
            new WalletQueryParams { UserId = AnotherUser });

        Assert.IsType<OkObjectResult>(result);
        Assert.NotNull(captured);
        Assert.Equal(AuthenticatedUser, captured!.UserId);
    }

    [Fact]
    public async Task TransferBetweenWallets_surfaces_a_rejected_transfer_in_the_response_body()
    {
        var walletManager = WalletManager();
        walletManager
            .Setup(x => x.TransferBetweenWallets(It.IsAny<WalletTransferRequest>(), It.IsAny<WalletQueryParams>()))
            .ReturnsAsync((false, "insufficient funds", (WalletTransferReceipt?)null));

        var controller = CreateController(walletManager, AuthenticatedUser);

        var result = await controller.TransferBetweenWallets(new WalletTransferRequest(), new WalletQueryParams());

        var ok = Assert.IsType<OkObjectResult>(result);
        var payload = Assert.IsType<Response<WalletTransferReceipt>>(ok.Value);
        Assert.False(payload.Succeeded);
        Assert.Equal("insufficient funds", payload.Message);
    }

    [Fact]
    public async Task TopUpWallet_defaults_to_the_authenticated_user_when_no_user_is_supplied()
    {
        WalletQueryParams? captured = null;
        var walletManager = WalletManager();
        walletManager
            .Setup(x => x.TopUpWallet(It.IsAny<TopUpWalletRequest>(), It.IsAny<WalletQueryParams>()))
            .Callback<TopUpWalletRequest, WalletQueryParams>((_, query) => captured = query)
            .ReturnsAsync(new ProviderResponse { IsSuccess = true });

        var controller = CreateController(walletManager, AuthenticatedUser);

        await controller.TopUpWallet(new TopUpWalletRequest { Amount = 500m }, new WalletQueryParams());

        Assert.NotNull(captured);
        Assert.Equal(AuthenticatedUser, captured!.UserId);
    }

    [Fact]
    public async Task GetUserWallet_passes_the_paging_values_back_to_the_caller()
    {
        var walletManager = WalletManager();
        walletManager
            .Setup(x => x.GetUserWallletsByUserId(It.IsAny<UserWalletParams>()))
            .ReturnsAsync(new PagedListResponse<List<UserWalletResponseModel>>
            {
                Data = new List<UserWalletResponseModel>(),
                Count = 0,
                PageNumber = 2,
                PageSize = 25
            });

        var controller = CreateController(walletManager, AuthenticatedUser);

        var result = await controller.GetUserWallet(new UserWalletParams());

        var ok = Assert.IsType<OkObjectResult>(result);
        var payload = Assert.IsType<PagedListResponse<List<UserWalletResponseModel>>>(ok.Value);
        Assert.Equal(2, payload.PageNumber);
        Assert.Equal(25, payload.PageSize);
        Assert.Equal(0, payload.TotalPages);
    }

    [Fact]
    public async Task GetUserWallet_returns_400_with_the_domain_message_when_the_service_rejects_the_call()
    {
        var walletManager = WalletManager();
        walletManager
            .Setup(x => x.GetUserFinancialSummary(It.IsAny<UserWalletParams>()))
            .ThrowsAsync(new BaseException(ExceptionType.NOTFOUND, "No Record Found"));

        var controller = CreateController(walletManager, AuthenticatedUser);

        var result = await controller.GetUserFinancialSummary(new UserWalletParams());

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, objectResult.StatusCode);
        var payload = Assert.IsType<Response<string>>(objectResult.Value);
        Assert.False(payload.Succeeded);
        Assert.Equal("No Record Found", payload.Message);
    }

    [Fact]
    public async Task SendWalletPinResetOtp_without_a_session_returns_401()
    {
        var walletManager = WalletManager();

        var controller = CreateController(walletManager, authenticatedUserId: null);

        var result = await controller.SendWalletPinResetOtp(new SendPinResetOtpRequest(), new WalletQueryParams());

        var unauthorized = Assert.IsType<UnauthorizedObjectResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, unauthorized.StatusCode);
        walletManager.VerifyNoOtherCalls();
    }
}
