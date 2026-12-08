#!/usr/bin/env bash
set -euo pipefail

DEPLOY_DIR="${DEPLOY_DIR:-/opt/nomaos}"
WALLET_CONTAINER="${WALLET_CONTAINER:-nomaos-wallet-api}"
WALLET_PORT="${WALLET_PORT:-5010}"
CONTAINER_PORT="${CONTAINER_PORT:-8080}"
BIND_ADDRESS="${BIND_ADDRESS:-127.0.0.1}"
WALLET_ENV_FILE="${WALLET_ENV_FILE:-${DEPLOY_DIR}/wallet.env}"
HEALTHCHECK_PATH="${HEALTHCHECK_PATH:-/health/live}"
HEALTHCHECK_TIMEOUT="${HEALTHCHECK_TIMEOUT:-180}"
HEALTHCHECK_INTERVAL="${HEALTHCHECK_INTERVAL:-5}"
SKIP_PULL="${SKIP_PULL:-false}"
STATE_FILE="${STATE_FILE:-${DEPLOY_DIR}/state/last-deployment.env}"

: "${WALLET_IMAGE:?WALLET_IMAGE is required}"

for command in docker curl; do
  if ! command -v "$command" >/dev/null 2>&1; then
    echo "Required command not found: $command" >&2
    exit 1
  fi
done

if [[ ! -f "$WALLET_ENV_FILE" ]]; then
  echo "Environment file is required at $WALLET_ENV_FILE" >&2
  exit 1
fi

pull_image() {
  local image="$1"
  if [[ "$SKIP_PULL" == "true" ]]; then
    return
  fi

  if ! docker image inspect "$image" >/dev/null 2>&1; then
    echo "Pulling $image"
    docker pull "$image"
  fi
}

current_image() {
  docker inspect --format '{{.Image}}' "$WALLET_CONTAINER" 2>/dev/null || true
}

run_container() {
  local image="$1"

  docker run --detach \
    --name "$WALLET_CONTAINER" \
    --restart unless-stopped \
    --publish "${BIND_ADDRESS}:${WALLET_PORT}:${CONTAINER_PORT}" \
    --env-file "$WALLET_ENV_FILE" \
    --label "nomaos.deployment=$(date -u +%Y-%m-%dT%H:%M:%SZ)" \
    "$image"
}

stop_container() {
  docker rm --force "$WALLET_CONTAINER" >/dev/null 2>&1 || true
}

wait_for_health() {
  local deadline=$((SECONDS + HEALTHCHECK_TIMEOUT))

  while (( SECONDS < deadline )); do
    if curl --fail --silent --show-error --max-time 5 \
        "http://127.0.0.1:${WALLET_PORT}${HEALTHCHECK_PATH}" >/dev/null; then
      return 0
    fi
    sleep "$HEALTHCHECK_INTERVAL"
  done

  return 1
}

show_failure_logs() {
  echo "Wallet API logs:" >&2
  docker logs --tail 200 "$WALLET_CONTAINER" >&2 || true
}

rollback() {
  echo "Rolling back to the previous image." >&2
  show_failure_logs
  stop_container

  if [[ -z "$previous_wallet_image" ]]; then
    echo "No previous deployment was available for rollback." >&2
    return 1
  fi

  if ! run_container "$previous_wallet_image"; then
    echo "Failed to start the previous image." >&2
    return 1
  fi

  if wait_for_health; then
    echo "Rollback completed successfully." >&2
    return 0
  fi

  echo "Rollback health check also failed." >&2
  show_failure_logs
  return 1
}

pull_image "$WALLET_IMAGE"
previous_wallet_image="$(current_image)"

echo "Deploying wallet API image: $WALLET_IMAGE"
echo "Port mapping: ${BIND_ADDRESS}:${WALLET_PORT} -> ${CONTAINER_PORT}"

stop_container

if ! run_container "$WALLET_IMAGE"; then
  echo "Container startup failed." >&2
  rollback || true
  exit 1
fi

if ! wait_for_health; then
  echo "Health check failed." >&2
  rollback || true
  exit 1
fi

mkdir -p "$(dirname "$STATE_FILE")"
state_tmp="$(mktemp)"
{
  printf 'PREVIOUS_WALLET_IMAGE=%q\n' "$previous_wallet_image"
  printf 'CURRENT_WALLET_IMAGE=%q\n' "$WALLET_IMAGE"
  printf 'DEPLOYED_AT=%q\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} > "$state_tmp"
mv "$state_tmp" "$STATE_FILE"

echo "Deployment completed successfully."
