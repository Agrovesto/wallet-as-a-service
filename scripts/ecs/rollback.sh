#!/usr/bin/env bash
set -euo pipefail

export AWS_PAGER=""

: "${AWS_REGION:?AWS_REGION is required}"
: "${ECS_CLUSTER:?ECS_CLUSTER is required}"
: "${ECS_SERVICE:?ECS_SERVICE is required}"
: "${TASK_DEFINITION_ARN:?TASK_DEFINITION_ARN is required}"

echo "Rolling back ECS service $ECS_SERVICE to $TASK_DEFINITION_ARN"

aws ecs update-service \
  --cluster "$ECS_CLUSTER" \
  --service "$ECS_SERVICE" \
  --task-definition "$TASK_DEFINITION_ARN" \
  --force-new-deployment >/dev/null

aws ecs wait services-stable \
  --cluster "$ECS_CLUSTER" \
  --services "$ECS_SERVICE"

echo "ECS rollback completed successfully."
