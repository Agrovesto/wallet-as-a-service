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

        if (string.IsNullOrWhiteSpace(RoleId))
            throw new InvalidOperationException("Vault:RoleId must be configured when Vault is enabled.");

        if (string.IsNullOrWhiteSpace(SecretId))
            throw new InvalidOperationException("Vault:SecretId must be configured when Vault is enabled.");

        if (string.IsNullOrWhiteSpace(SecretPath))
            throw new InvalidOperationException("Vault:SecretPath must be configured when Vault is enabled.");

        if (ReloadIntervalSeconds <= 0)
            throw new InvalidOperationException("Vault:ReloadIntervalSeconds must be greater than zero when Vault is enabled.");
    }
}
