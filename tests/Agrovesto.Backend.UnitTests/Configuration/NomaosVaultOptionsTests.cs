using Agrovesto.Backend.API.Configuration;

namespace Agrovesto.Backend.UnitTests.Configuration;

public class NomaosVaultOptionsTests
{
    [Fact]
    public void Validate_DoesNothing_WhenVaultIsDisabled()
    {
        var options = new NomaosVaultOptions { Enabled = false };

        options.Validate();
    }

    [Fact]
    public void Validate_AcceptsCompleteConfiguration()
    {
        var options = CreateValidOptions();

        options.Validate();
    }

    [Theory]
    [InlineData("Address")]
    [InlineData("RoleId")]
    [InlineData("SecretId")]
    [InlineData("SecretPath")]
    public void Validate_Throws_WhenRequiredValueIsMissing(string propertyName)
    {
        var options = CreateValidOptions();
        typeof(NomaosVaultOptions).GetProperty(propertyName)!.SetValue(options, string.Empty);

        var exception = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains(propertyName, exception.Message);
    }

    [Fact]
    public void Validate_Throws_WhenReloadIntervalIsNotPositive()
    {
        var options = CreateValidOptions();
        options.ReloadIntervalSeconds = 0;

        var exception = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("ReloadIntervalSeconds", exception.Message);
    }

    [Fact]
    public void Validate_AcceptsAwsIamWithoutAppRoleCredentials()
    {
        var options = new NomaosVaultOptions
        {
            Enabled = true,
            Address = "https://vault.example.test",
            SecretPath = "wallet/prod/appsettings",
            AuthMethod = "aws",
            AwsRole = "wallet",
            AwsRegion = "eu-west-1",
            AwsIamServerId = "agrovesto-prod-vault"
        };

        options.Validate();
    }

    [Fact]
    public void Validate_RejectsAwsIamWithoutServerId()
    {
        var options = new NomaosVaultOptions
        {
            Enabled = true,
            Address = "https://vault.example.test",
            SecretPath = "wallet/prod/appsettings",
            AuthMethod = "aws",
            AwsRole = "wallet",
            AwsRegion = "eu-west-1"
        };

        var exception = Assert.Throws<InvalidOperationException>(options.Validate);
        Assert.Contains("AwsIamServerId", exception.Message);
    }

    private static NomaosVaultOptions CreateValidOptions() => new()
    {
        Enabled = true,
        Address = "https://vault.example.test",
        RoleId = "role-id",
        SecretId = "secret-id",
        SecretPath = "nomaos/test/appsettings",
        ReloadIntervalSeconds = 300
    };
}
