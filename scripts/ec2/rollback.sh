#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
DEPLOY_DIR="${DEPLOY_DIR:-/opt/nomaos}"
STATE_FILE="${STATE_FILE:-${DEPLOY_DIR}/state/last-deployment.env}"

if [[ ! -f "$STATE_FILE" ]]; then
  echo "No deployment state found at $STATE_FILE" >&2
  exit 1
fi

# shellcheck disable=SC1090
source "$STATE_FILE"

: "${PREVIOUS_WALLET_IMAGE:?Previous wallet image is missing from deployment state}"

echo "Rolling back wallet API to $PREVIOUS_WALLET_IMAGE"

SKIP_PULL=true \
WALLET_IMAGE="$PREVIOUS_WALLET_IMAGE" \
  bash "$SCRIPT_DIR/deploy.sh"
