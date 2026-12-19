using Agrovesto.Backend.API.Configuration;
using VaultSharp;
using VaultSharp.Extensions.Configuration;
using VaultSharp.V1.AuthMethods;
using VaultSharp.V1.AuthMethods.AppRole;
using Agrovesto.Backend.API.Vault;

namespace Agrovesto.Backend.API.Extensions;

public static class VaultConfigurationExtensions
{
    public static IConfigurationBuilder AddNomaosVault(this IConfigurationBuilder builder)
    {
        var configuration = builder.Build();
        var options = configuration.GetSection(NomaosVaultOptions.SectionName).Get<NomaosVaultOptions>()
            ?? new NomaosVaultOptions();

        if (!options.Enabled)
            return builder;

        options.Validate();

        IAuthMethodInfo authMethod = options.AuthMethod.Equals("aws", StringComparison.OrdinalIgnoreCase)
            ? VaultAwsIamAuth.Create(options.Address, options.AwsRole, options.AwsRegion, options.AwsIamServerId)
            : new AppRoleAuthMethodInfo(options.RoleId, options.SecretId);

        return builder.AddVaultConfiguration(
            () => new VaultOptions(
                options.Address,
                authMethod,
                reloadOnChange: true,
                reloadCheckIntervalSeconds: options.ReloadIntervalSeconds),
            options.SecretPath,
            "kv");
    }
}
