using Amazon.Extensions.NETCore.Setup;
using Amazon.Rekognition;
using Amazon.S3;
using Amazon.SecretsManager;
using Amazon.SimpleEmail;
using Amazon.SimpleNotificationService;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Agrovesto.Backend.API.Extensions;

public static class AwsServiceExtensions
{
    /// <summary>
    /// Registers AWS SDK clients without supplying static credentials. The SDK resolves
    /// credentials from its default chain, including workload roles, web identity,
    /// container credentials, profiles, and environment variables.
    /// </summary>
    public static IServiceCollection AddNomaosAws(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var options = configuration.GetAWSOptions() ?? new AWSOptions();

        // Never bind AWS:AccessKey, AWS:SecretKey, or AWS:SessionToken. Leaving
        // Credentials unset allows the SDK to use the workload's IAM role.
        options.Credentials = null;

        services.AddDefaultAWSOptions(options);
        services.AddAWSService<IAmazonS3>();
        services.AddAWSService<IAmazonRekognition>();
        services.AddAWSService<IAmazonSimpleEmailService>();
        services.AddAWSService<IAmazonSimpleNotificationService>();
        services.AddAWSService<IAmazonSecretsManager>();

        return services;
    }

    public static string? GetAwsRegion(this IConfiguration configuration)
    {
        var region = configuration["AWS:Region"];
        if (!string.IsNullOrWhiteSpace(region))
            return region;

        region = Environment.GetEnvironmentVariable("AWS_REGION");
        if (!string.IsNullOrWhiteSpace(region))
            return region;

        return Environment.GetEnvironmentVariable("AWS_DEFAULT_REGION");
    }
}
