#!/usr/bin/env bash
set -euo pipefail

export AWS_PAGER=""

: "${AWS_REGION:?AWS_REGION is required}"
: "${ECS_CLUSTER:?ECS_CLUSTER is required}"
: "${ECS_SERVICE:?ECS_SERVICE is required}"
: "${WALLET_CONTAINER_NAME:?WALLET_CONTAINER_NAME is required}"
: "${WALLET_IMAGE:?WALLET_IMAGE is required}"

for command in aws jq; do
  if ! command -v "$command" >/dev/null 2>&1; then
    echo "Required command not found: $command" >&2
    exit 1
  fi
done

work_dir="$(mktemp -d)"
trap 'rm -rf "$work_dir"' EXIT

current_task_definition="$(
  aws ecs describe-services \
    --cluster "$ECS_CLUSTER" \
    --services "$ECS_SERVICE" \
    --query 'services[0].taskDefinition' \
    --output text
)"

if [[ -z "$current_task_definition" || "$current_task_definition" == "None" ]]; then
  echo "ECS service $ECS_SERVICE has no task definition." >&2
  exit 1
fi

aws ecs describe-task-definition \
  --task-definition "$current_task_definition" \
  --query 'taskDefinition' \
  --output json > "$work_dir/current.json"

jq \
  --arg walletName "$WALLET_CONTAINER_NAME" \
  --arg walletImage "$WALLET_IMAGE" '
    del(
      .taskDefinitionArn,
      .revision,
      .status,
      .requiresAttributes,
      .compatibilities,
      .registeredAt,
      .registeredBy,
      .deregisteredAt
    )
    | .containerDefinitions |= map(
        if .name == $walletName then .image = $walletImage
        else .
        end
      )
  ' "$work_dir/current.json" > "$work_dir/new.json"

if ! jq -e --arg name "$WALLET_CONTAINER_NAME" \
  '.containerDefinitions | any(.name == $name)' "$work_dir/new.json" >/dev/null; then
  echo "Container $WALLET_CONTAINER_NAME was not found in task definition $current_task_definition." >&2
  exit 1
fi

new_task_definition="$(
  aws ecs register-task-definition \
    --cli-input-json "file://$work_dir/new.json" \
    --query 'taskDefinition.taskDefinitionArn' \
    --output text
)"

echo "Deploying ECS task definition: $new_task_definition"
echo "Previous task definition: $current_task_definition"

if [[ -n "${GITHUB_OUTPUT:-}" ]]; then
  {
    echo "previous_task_definition=$current_task_definition"
    echo "new_task_definition=$new_task_definition"
  } >> "$GITHUB_OUTPUT"
fi

if ! aws ecs update-service \
  --cluster "$ECS_CLUSTER" \
  --service "$ECS_SERVICE" \
  --task-definition "$new_task_definition" \
  --force-new-deployment >/dev/null; then
  echo "Failed to update ECS service $ECS_SERVICE." >&2
  exit 1
fi

if ! aws ecs wait services-stable \
  --cluster "$ECS_CLUSTER" \
  --services "$ECS_SERVICE"; then
  echo "ECS deployment did not become stable; rolling back to $current_task_definition." >&2
  aws ecs update-service \
    --cluster "$ECS_CLUSTER" \
    --service "$ECS_SERVICE" \
    --task-definition "$current_task_definition" \
    --force-new-deployment >/dev/null
  aws ecs wait services-stable \
    --cluster "$ECS_CLUSTER" \
    --services "$ECS_SERVICE"
  exit 1
fi

echo "ECS deployment completed successfully."
