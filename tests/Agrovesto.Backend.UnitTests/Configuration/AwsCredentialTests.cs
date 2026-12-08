using Agrovesto.Backend.API.Extensions;
using Agrovesto.Backend.Core.Models.Common;
using Agrovesto.Backend.Infrastructure.ExternalServices.NotificationService;
using Amazon.Rekognition;
using Amazon.S3;
using Amazon.SecretsManager;
using Amazon.SimpleEmail;
using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using AwsSdkOptions = Amazon.Extensions.NETCore.Setup.AWSOptions;

namespace Agrovesto.Backend.UnitTests.Configuration;

public class AwsCredentialTests
{
    [Fact]
    public void AddNomaosAws_RegistersClientsWithoutStaticCredentials()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AWS:Region"] = "eu-west-1",
                ["AWS:AccessKey"] = "ignored-access-key",
                ["AWS:SecretKey"] = "ignored-secret-key",
                ["AWS:SessionToken"] = "ignored-session-token"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddNomaosAws(configuration);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<AwsSdkOptions>();
        Assert.Null(options.Credentials);
        Assert.Equal("eu-west-1", options.Region.SystemName);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IAmazonS3));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IAmazonRekognition));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IAmazonSimpleEmailService));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IAmazonSimpleNotificationService));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IAmazonSecretsManager));
    }

    [Fact]
    public async Task AWSService_UsesInjectedAwsClients()
    {
        var sesClient = new Mock<IAmazonSimpleEmailService>();
        var snsClient = new Mock<IAmazonSimpleNotificationService>();
        snsClient
            .Setup(client => client.PublishAsync(It.IsAny<PublishRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublishResponse());

        var service = new AWSService(
            sesClient.Object,
            snsClient.Object,
            Options.Create(new ReconciliationEmailSettings()),
            NullLogger<AWSService>.Instance);

        await service.SendSignupSms("+2348000000000", "Test User");

        snsClient.Verify(
            client => client.PublishAsync(
                It.Is<PublishRequest>(request => request.PhoneNumber == "+2348000000000"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
