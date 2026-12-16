using System.Text;
using Agrovesto.Backend.Core.Models.Businesses.Wallets;
using Agrovesto.Backend.Infrastructure.ExternalServices.BGService;
using Agrovesto.Backend.Infrastructure.V2.Internal;
using Microsoft.AspNetCore.Http;
using Moq;

namespace Agrovesto.Backend.UnitTests.Wallet;

public class WebhookRouterTests
{
    private const string RawPayload = "{\"reference\":\"txn-123\"}";

    private readonly Mock<IProviderWebhookHandler> _handler = new();
    private readonly Mock<INomaOSWalletService> _walletService = new();
    private readonly DefaultHttpContext _httpContext = new();

    public WebhookRouterTests()
    {
        _handler.SetupGet(x => x.ProviderName).Returns("MTN");
        _httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(RawPayload));
    }

    [Fact]
    public async Task RouteAsync_RoutesMatchingProvider_AndAttachesRawPayload()
    {
        var parsed = new ProviderWebhookRequest
        {
            TransactionReference = "txn-123",
            Status = "SUCCESS"
        };

        _handler.Setup(x => x.ValidateSignatureAsync(_httpContext.Request, RawPayload))
            .ReturnsAsync(true);
        _handler.Setup(x => x.ParseAsync(_httpContext.Request))
            .ReturnsAsync(parsed);

        var router = CreateRouter(_handler.Object);

        await router.RouteAsync("mtn", _httpContext.Request);

        _walletService.Verify(x => x.HandleTopUpWebhook(It.Is<ProviderWebhookRequest>(request =>
            request.TransactionReference == "txn-123" &&
            request.Status == "SUCCESS" &&
            request.Provider == "mtn" &&
            request.RawPayload == RawPayload)), Times.Once);
        Assert.Equal(0, _httpContext.Request.Body.Position);
    }

    [Fact]
    public async Task RouteAsync_Throws_WhenProviderHasNoHandler()
    {
        var router = CreateRouter(_handler.Object);

        var exception = await Assert.ThrowsAsync<Exception>(() =>
            router.RouteAsync("PAYSTACK", _httpContext.Request));

        Assert.Contains("No webhook handler", exception.Message);
        _walletService.Verify(x => x.HandleTopUpWebhook(It.IsAny<ProviderWebhookRequest>()), Times.Never);
    }

    [Fact]
    public async Task RouteAsync_RejectsInvalidSignature_BeforeParsingOrRouting()
    {
        _handler.Setup(x => x.ValidateSignatureAsync(_httpContext.Request, RawPayload))
            .ReturnsAsync(false);

        var router = CreateRouter(_handler.Object);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            router.RouteAsync("MTN", _httpContext.Request));

        _handler.Verify(x => x.ParseAsync(It.IsAny<HttpRequest>()), Times.Never);
        _walletService.Verify(x => x.HandleTopUpWebhook(It.IsAny<ProviderWebhookRequest>()), Times.Never);
    }

    [Fact]
    public async Task RouteAsync_DoesNotRoute_WhenHandlerThrowsDuringParsing()
    {
        _handler.Setup(x => x.ValidateSignatureAsync(_httpContext.Request, RawPayload))
            .ReturnsAsync(true);
        _handler.Setup(x => x.ParseAsync(_httpContext.Request))
            .ThrowsAsync(new InvalidOperationException("invalid payload"));

        var router = CreateRouter(_handler.Object);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            router.RouteAsync("MTN", _httpContext.Request));

        _walletService.Verify(x => x.HandleTopUpWebhook(It.IsAny<ProviderWebhookRequest>()), Times.Never);
    }

    private WebhookRouter CreateRouter(params IProviderWebhookHandler[] handlers) =>
        new(handlers, _walletService.Object);
}
