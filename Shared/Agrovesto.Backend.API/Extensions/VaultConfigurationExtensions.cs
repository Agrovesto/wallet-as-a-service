using Agrovesto.Backend.API.Configuration;
using VaultSharp;
using VaultSharp.Extensions.Configuration;
using VaultSharp.V1.AuthMethods.AppRole;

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

        return builder.AddVaultConfiguration(
            () => new VaultOptions(
                options.Address,
                new AppRoleAuthMethodInfo(options.RoleId, options.SecretId),
                reloadOnChange: true,
                reloadCheckIntervalSeconds: options.ReloadIntervalSeconds),
            options.SecretPath,
            "kv");
    }
}
