namespace Agrovesto.Backend.API.Configuration;

public sealed class NomaosVaultOptions
{
    public const string SectionName = "Vault";

    public bool Enabled { get; set; }
    public string Address { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
    public string SecretId { get; set; } = string.Empty;
    public string SecretPath { get; set; } = string.Empty;
    public string AuthMethod { get; set; } = "approle";
    public string AwsRole { get; set; } = string.Empty;
    public string AwsRegion { get; set; } = string.Empty;
    public string AwsIamServerId { get; set; } = string.Empty;
    public int ReloadIntervalSeconds { get; set; } = 300;

    public void Validate()
    {
        if (!Enabled)
            return;

        if (string.IsNullOrWhiteSpace(Address))
            throw new InvalidOperationException("Vault:Address must be configured when Vault is enabled.");

        if (!AuthMethod.Equals("approle", StringComparison.OrdinalIgnoreCase) &&
            !AuthMethod.Equals("aws", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Vault:AuthMethod must be either 'approle' or 'aws'.");

        if (AuthMethod.Equals("aws", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(AwsRole))
                throw new InvalidOperationException("Vault:AwsRole must be configured for AWS IAM authentication.");
            if (string.IsNullOrWhiteSpace(AwsRegion))
                throw new InvalidOperationException("Vault:AwsRegion must be configured for AWS IAM authentication.");
            if (string.IsNullOrWhiteSpace(AwsIamServerId))
                throw new InvalidOperationException("Vault:AwsIamServerId must be configured for AWS IAM authentication.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(RoleId))
                throw new InvalidOperationException("Vault:RoleId must be configured when AppRole authentication is enabled.");
            if (string.IsNullOrWhiteSpace(SecretId))
                throw new InvalidOperationException("Vault:SecretId must be configured when AppRole authentication is enabled.");
        }

        if (string.IsNullOrWhiteSpace(SecretPath))
            throw new InvalidOperationException("Vault:SecretPath must be configured when Vault is enabled.");

        if (ReloadIntervalSeconds <= 0)
            throw new InvalidOperationException("Vault:ReloadIntervalSeconds must be greater than zero when Vault is enabled.");
    }
}
