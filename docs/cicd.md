# CI/CD and deployment

The repository uses the root `Dockerfile` from the `devops` branch as the single image source. It builds and runs `Agrovesto.Backend.Wallet.API`.

| Image | Dockerfile | Container port | Staging host port | Default ECR repository |
| --- | --- | --- | --- | --- |
| Wallet API | `Dockerfile` | `8080` | `5010` | `nomaos-wallet-api` |

The image runs as a non-root user and includes OCI labels for version, commit SHA, and build date. The Docker build context excludes tests, docs, Git metadata, local credentials, and deployment scripts. Google service-account credentials must be supplied through Vault or a mounted file; credential JSON must never be committed.

## Workflows

### `dev.yml`

Triggers on pull requests targeting `dev` and pushes to `dev`.

Pull requests run:

- .NET restore, build, unit tests, and OpenCover coverage
- SonarQube analysis and quality-gate enforcement when Sonar settings are present
- Trivy filesystem/dependency scanning
- A Docker image build from the root `Dockerfile`
- Trivy image scanning
- Git metadata collection and image labeling

Pushes to `dev` additionally tag and push the image to ECR as:

- `sha-<full-commit-sha>`
- `dev`

No AWS credentials are used for pull-request builds.

### `staging.yml`

Triggers on pushes to `staging`. It does not rebuild the image. It resolves the configured ECR tag to an immutable digest, copies the EC2 deployment script to the host, pulls the image, and runs one wallet container.

The container listens on `8080`; the host mapping is `127.0.0.1:5010 -> 8080` by default.

The default image tag is `dev`. A manual dispatch can select another tag or request a rollback.

### `prod.yml`

Triggers on pull requests targeting `prod`, pushes to `prod`, and manual rollback dispatches.

Pull requests from the same repository run the same quality gates as `dev.yml`, then push a production candidate image to ECR with a `pr-<number>-<sha>` tag. Fork pull requests build and scan but do not receive AWS credentials.

Pushes to `prod` push `sha-<full-commit-sha>` and `prod` tags, resolve the immutable digest, register a new ECS task definition, update the wallet container image, and wait for service stability.

## Git metadata

`.github/actions/git-metadata` collects the full/short SHA, branch, ref, author, commit timestamp, subject, run number, and a CI version. These values are exposed as job outputs and passed to the root Dockerfile as `COMMIT_SHA`, `BUILD_VERSION`, and `BUILT_AT`.

## Required GitHub configuration

### Variables

| Variable | Purpose |
| --- | --- |
| `AWS_REGION` | AWS region for ECR, ECS, and EC2 access |
| `ECR_REPOSITORY` | Wallet API ECR repository; defaults to `nomaos-wallet-api` |
| `SONAR_HOST_URL` | SonarQube server URL |
| `SONAR_PROJECT_KEY` | SonarQube project key |
| `ECS_CLUSTER` | Production ECS cluster name |
| `ECS_SERVICE` | Production ECS service name |
| `ECS_WALLET_CONTAINER_NAME` | Wallet container name in the task definition; defaults to `nomaos-wallet-api` |
| `STAGING_IMAGE_TAG` | Optional default staging tag; defaults to `dev` |

### Secrets

| Secret | Purpose |
| --- | --- |
| `SONAR_TOKEN` | SonarQube analysis token |
| `AWS_ROLE_ARN_DEV` | GitHub OIDC role used to push dev images to ECR |
| `AWS_ROLE_ARN_STAGING` | GitHub OIDC role used to read staging ECR images |
| `AWS_ROLE_ARN_PROD` | GitHub OIDC role used to push production images and deploy ECS |
| `EC2_HOST` | Staging EC2 host or DNS name |
| `EC2_USER` | Staging EC2 SSH user |
| `EC2_SSH_KEY` | Staging EC2 SSH private key |
| `EC2_SSH_PORT` | Optional SSH port; defaults to `22` |

Create GitHub environments named `staging` and `production` and apply the required approval/protection rules.

## EC2 staging prerequisites

The staging host must have:

- Docker
- `curl`
- An SSH user with passwordless `sudo` for preparing `/opt/nomaos`
- `/opt/nomaos/wallet.env`
- Security-group or reverse-proxy access to host port `5010`

The deployment script binds the container to `127.0.0.1:5010` by default. Set `BIND_ADDRESS=0.0.0.0` only when the host firewall/security group intentionally exposes the port directly.

The EC2 role or Docker login must allow pulling from the ECR repository. The workflow performs a short-lived ECR login before deployment.

### EC2 rollback

Before replacing the container, the deployment script records the running image ID. If startup or `/health/live` fails, it removes the new container and restores the previous image ID.

For a manual rollback, run the `Staging deploy to EC2` workflow with `rollback=true`. The previous deployment state is stored at `/opt/nomaos/state/last-deployment.env`.

## ECS production prerequisites

The ECS service must already exist and contain a container matching `ECS_WALLET_CONTAINER_NAME`. The task execution role needs ECR pull and CloudWatch Logs permissions. The application task role should use the IAM-role configuration documented in [`aws-credentials.md`](aws-credentials.md).

The deployment script:

1. Captures the current task definition ARN.
2. Replaces the wallet container image reference with the immutable ECR digest.
3. Registers a new task definition.
4. Updates the ECS service and waits for stability.
5. Restores the previous task definition if the new deployment does not stabilize.

For a manual rollback, run the `Production CI/CD` workflow and provide the target `task_definition_arn`.

## Security scan policy

Trivy dependency and image scans fail on fixable `HIGH` or `CRITICAL` vulnerabilities. SARIF results are uploaded to GitHub code scanning for same-repository pull requests and pushes. Add reviewed exceptions to `.trivyignore` only when necessary.
