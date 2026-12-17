#!/usr/bin/env bash
set -euo pipefail

# Centralized Redis 8 CI image pull, container startup, and readiness check.
# Consumes the immutable GHCR mirror without Docker Hub credentials.

DEFAULT_REDIS_IMAGE="ghcr.io/ayhm325/retailflow-ci-redis@sha256:e490f9a6ba3361161b216cfd6f2fc4126c6e41d63b4c3611fb36dd3f14757030"
CONTAINER_NAME="${1:?Container name is required}"
REDIS_IMAGE="${2:-$DEFAULT_REDIS_IMAGE}"

MAX_PULL_ATTEMPTS=4
BACKOFF_SECONDS=2

if [[ ! "$REDIS_IMAGE" =~ ^ghcr\.io/ayhm325/retailflow-ci-redis@sha256:[a-f0-9]{64}$ ]]; then
  echo "::error::Invalid or non-immutable Redis image reference: '$REDIS_IMAGE'. Expected 'ghcr.io/ayhm325/retailflow-ci-redis@sha256:<64-hex>'."
  exit 1
fi

is_transient_pull_error() {
  local err_text="$1"

  # Permanent failures must fail immediately without retrying.
  if printf '%s' "$err_text" | grep -Eqi \
    'unauthorized|incorrect username or password|too many failed login attempts|denied|forbidden|manifest unknown|not found|invalid reference format|name unknown|no basic auth credentials'; then
    return 1
  fi

  # Recognized transient registry/network failures.
  if printf '%s' "$err_text" | grep -Eqi \
    'toomanyrequests|too many requests|429|500|502|503|504|internal server error|bad gateway|service unavailable|gateway timeout|connection reset|connection refused|i/o timeout|tls handshake timeout|temporary failure in name resolution|no such host|unexpected eof|eof|network is unreachable|context deadline exceeded'; then
    return 0
  fi

  return 1
}

pull_succeeded=false
attempt=1
delay="$BACKOFF_SECONDS"

while [ "$attempt" -le "$MAX_PULL_ATTEMPTS" ]; do
  echo "Pulling Redis image (attempt ${attempt}/${MAX_PULL_ATTEMPTS}): $REDIS_IMAGE"
  pull_log="$(mktemp)"

  pull_exit=0
  docker pull "$REDIS_IMAGE" >"$pull_log" 2>&1 || pull_exit=$?

  if [ "$pull_exit" -eq 0 ]; then
    cat "$pull_log"
    rm -f "$pull_log"
    pull_succeeded=true
    break
  fi

  err_output="$(cat "$pull_log")"
  rm -f "$pull_log"

  echo "$err_output" >&2

  if [ "$attempt" -lt "$MAX_PULL_ATTEMPTS" ] && is_transient_pull_error "$err_output"; then
    echo "Transient registry/network error detected (exit $pull_exit). Retrying in ${delay}s..." >&2
    sleep "$delay"
    delay=$((delay * 2))
    attempt=$((attempt + 1))
    continue
  fi

  echo "::error::Failed to pull Redis image '$REDIS_IMAGE' (exit $pull_exit)." >&2
  exit "$pull_exit"
done

if [ "$pull_succeeded" != "true" ]; then
  echo "::error::Exhausted $MAX_PULL_ATTEMPTS attempts pulling '$REDIS_IMAGE'." >&2
  exit 1
fi

docker rm -f "$CONTAINER_NAME" >/dev/null 2>&1 || true

docker run --pull=never -d \
  --name "$CONTAINER_NAME" \
  -p 127.0.0.1:6379:6379 \
  "$REDIS_IMAGE"

for i in $(seq 1 15); do
  if [ "$(docker inspect -f '{{.State.Running}}' "$CONTAINER_NAME" 2>/dev/null || echo false)" != "true" ]; then
    echo "::error::Redis container ($CONTAINER_NAME) is not running." >&2
    docker logs "$CONTAINER_NAME" 2>&1 | tail -n 80 || true
    exit 1
  fi

  ping_out="$(docker exec "$CONTAINER_NAME" redis-cli ping 2>/dev/null || true)"
  if [ "$ping_out" = "PONG" ]; then
    version_out="$(docker exec "$CONTAINER_NAME" redis-server --version 2>/dev/null || true)"
    echo "Redis container ($CONTAINER_NAME) version: $version_out"

    if [[ ! "$version_out" =~ v=8\. ]]; then
      echo "::error::Expected Redis major version 8, but got: '$version_out'." >&2
      docker logs "$CONTAINER_NAME" 2>&1 | tail -n 80 || true
      exit 1
    fi

    echo "Redis 8 is ready (PONG)."
    exit 0
  fi

  sleep 2
done

echo "::error::Redis 8 ($CONTAINER_NAME) failed readiness check within timeout." >&2
docker logs "$CONTAINER_NAME" 2>&1 | tail -n 80 || true
exit 1
