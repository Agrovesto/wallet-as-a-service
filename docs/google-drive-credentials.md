# Google Drive credentials

Google Drive uploads use the `GoogleDriveService` and the `GoogleDrive:SharedDriveId` setting.

## Configure credentials

Use a newly rotated service-account key. Do not use the key that was committed in an earlier revision.

The preferred configuration is to store the complete service-account JSON document as the Vault-backed configuration value:

- `GoogleDrive:CredentialsJson`: the full JSON document as a string.
- `GoogleDrive:SharedDriveId`: the target shared-drive ID.

The application loads `GoogleDrive:CredentialsJson` through its existing Vault configuration provider. Do not put the JSON into source files, Docker build arguments, workflow logs, or GitHub Actions output.

Alternatively, mount a rotated service-account JSON file outside the repository and container build context, then set:

```text
GOOGLE_APPLICATION_CREDENTIALS=/run/secrets/google-drive-service-account.json
```

The legacy `GoogleDrive:CredentialsPath` setting remains supported as a fallback. Relative paths are resolved against the application content root; absolute paths are used directly.

## Required security actions

1. Revoke/delete the exposed service-account key in Google Cloud IAM and create a replacement key only if the integration still requires a JSON key.
2. Put the replacement JSON in the wallet service's appropriate Vault secret/configuration path as `GoogleDrive:CredentialsJson`, or mount it outside the repository and set `GOOGLE_APPLICATION_CREDENTIALS`.
3. Confirm the service account has only the Drive permissions needed by the application.
4. Deploy only after the new credential has been configured and the Google Drive upload flow has been smoke-tested.

Removing the file from the current branch does not remove it from earlier Git history or previously created clones, caches, or images. Key rotation is mandatory.
