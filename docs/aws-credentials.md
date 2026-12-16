# AWS credentials and IAM roles

All AWS integrations use the AWS SDK for .NET default credential chain. The application does not read `AWS:AccessKey`, `AWS:SecretKey`, or `AWS:SessionToken`, and it does not construct `BasicAWSCredentials` or `SessionAWSCredentials`.

This applies to:

- S3 document/image storage
- Rekognition image and face comparison
- SES email delivery
- SNS SMS and outbox event publishing
- Secrets Manager configuration loading
- The optional Serilog CloudWatch Logs sink
- The legacy S3 health check

## Client registration

Both hosts call `AddNomaosAws`, which registers singleton AWS SDK clients for S3, Rekognition, SES, SNS, and Secrets Manager. `AWSService`, `AWSRekgnitionManager`, and `SnsOutboxDispatcher` receive these clients through dependency injection instead of creating clients with static credentials.

The CloudWatch sink is created before DI is built. Its `AWSLoggerConfig.Credentials` property is intentionally unset, so `AWS.Logger.SeriLog` also uses the SDK default credential chain.

## Configuration

Only non-secret AWS settings belong in appsettings:

```json
{
  "AWS": {
    "Region": "",
    "BucketName": ""
  }
}
```

Set the region through `AWS__Region`, `AWS_REGION`, `AWS_DEFAULT_REGION`, or the AWS shared configuration. The S3 health check and CloudWatch sink also accept their existing region settings and fall back to the standard AWS region sources.

Do not add access keys to appsettings, Vault, CI variables, or container images. For production, attach an IAM role to the workload.

## Supported workload identities

### Amazon ECS

Assign a task role to the ECS task definition. The SDK obtains and refreshes temporary credentials from the ECS container credential provider. Do not also configure an IAM user access key on the task.

### Amazon EC2

Attach an instance profile with the required permissions. The SDK obtains temporary credentials from EC2 instance metadata.

### Amazon EKS with IRSA

Annotate the Kubernetes service account with the IAM role ARN. EKS injects `AWS_ROLE_ARN` and `AWS_WEB_IDENTITY_TOKEN_FILE`, and the SDK exchanges the web identity token for temporary role credentials.

The project includes `AWSSDK.SecurityToken`, which is required by the .NET SDK for the IRSA/web-identity flow.

### Amazon EKS Pod Identity

Associate the Kubernetes service account with an IAM role through EKS Pod Identity. The SDK reads the container credential provider endpoints supplied by the Pod Identity agent.

## Local development

Use an AWS CLI SSO/profile session rather than adding keys to the repository:

```bash
aws sso login --profile agrovesto-dev
export AWS_PROFILE=agrovesto-dev
export AWS_REGION=eu-west-1
dotnet run --project Agrovesto.Backend.Wallet.API
```

Alternatively, use an existing named profile through `AWS__Profile`. Shared credentials and SSO cache files must remain outside the repository.

## Required IAM permissions

Grant least-privilege permissions for the features that are enabled:

| Feature | Typical actions |
| --- | --- |
| S3 objects | `s3:GetObject`, `s3:PutObject`, `s3:DeleteObject`, `s3:ListBucket` |
| Rekognition | `rekognition:CompareFaces`, `rekognition:DetectFaces` |
| SES | `ses:SendEmail`, `ses:SendTemplatedEmail`, `ses:CreateTemplate`, `ses:GetTemplate`, `ses:ListTemplates` |
| SNS | `sns:Publish` |
| Secrets Manager | `secretsmanager:GetSecretValue` |
| CloudWatch Logs | `logs:CreateLogGroup`, `logs:CreateLogStream`, `logs:PutLogEvents`, `logs:DescribeLogGroups` |

Scope resource-level permissions to the relevant bucket, identities, topics, secrets, and log groups wherever the AWS service supports it.

## Verification

Run these checks from the same task or pod that runs the application:

```bash
aws sts get-caller-identity
```

Confirm that the returned ARN is the expected workload role. Also confirm that `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY` are absent, because credentials earlier in the default chain take precedence over the workload role.
