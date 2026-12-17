#!/usr/bin/env bash
set -euo pipefail

CONTAINER_NAME="${1:?Container name is required}"
REDIS_IMAGE="${2:?Immutable Redis image is required}"
CERT_DIR="${RUNNER_TEMP:-/tmp}/retailflow-e2e-redis-tls"
REDIS_USER="retailflow-e2e"
REDIS_PASSWORD="$(openssl rand -base64 48 | tr -dc 'A-Za-z0-9' | head -c 40)"

if [[ ! "$REDIS_IMAGE" =~ ^ghcr\.io/ayhm325/retailflow-ci-redis@sha256:[a-f0-9]{64}$ ]]; then
  echo "::error::Redis image must be the immutable approved GHCR digest."
  exit 1
fi

echo "::add-mask::$REDIS_PASSWORD"
sudo rm -rf "$CERT_DIR"
mkdir -p "$CERT_DIR/runtime"
chmod 700 "$CERT_DIR" "$CERT_DIR/runtime"

# Create a short-lived, per-run CA and a server certificate bound to localhost/127.0.0.1.
openssl req -x509 -newkey rsa:2048 -nodes \
  -keyout "$CERT_DIR/ca.key" -out "$CERT_DIR/ca.crt" \
  -days 1 -subj "/CN=RetailFlow E2E Redis CA" \
  -addext "basicConstraints=critical,CA:TRUE" \
  -addext "keyUsage=critical,keyCertSign,cRLSign"
openssl req -newkey rsa:2048 -nodes \
  -keyout "$CERT_DIR/runtime/redis.key" -out "$CERT_DIR/redis.csr" \
  -subj "/CN=localhost"
cat > "$CERT_DIR/redis.ext" <<'EOF'
subjectAltName=DNS:localhost,IP:127.0.0.1
basicConstraints=critical,CA:FALSE
extendedKeyUsage=serverAuth
keyUsage=digitalSignature,keyEncipherment
EOF
openssl x509 -req -in "$CERT_DIR/redis.csr" \
  -CA "$CERT_DIR/ca.crt" -CAkey "$CERT_DIR/ca.key" -CAcreateserial \
  -out "$CERT_DIR/runtime/redis.crt" -days 1 -sha256 -extfile "$CERT_DIR/redis.ext"

cat > "$CERT_DIR/runtime/users.acl" <<EOF
user default off
user $REDIS_USER on >$REDIS_PASSWORD ~rl:* +@connection +eval +evalsha +zremrangebyscore +zcard +zrange +zadd +pexpire +exists +pttl +unlink
EOF
chmod 600 "$CERT_DIR/runtime/redis.key" "$CERT_DIR/runtime/users.acl" "$CERT_DIR/ca.key"
chmod 644 "$CERT_DIR/runtime/redis.crt" "$CERT_DIR/ca.crt"
# Redis reads every TLS/ACL file from the mounted runtime directory.
install -m 0644 "$CERT_DIR/ca.crt" "$CERT_DIR/runtime/ca.crt"
sudo chown -R 999:999 "$CERT_DIR/runtime"

# Trust only this run-scoped CA on the ephemeral GitHub-hosted runner.
sudo install -m 0644 "$CERT_DIR/ca.crt" /usr/local/share/ca-certificates/retailflow-e2e-redis-ca.crt
sudo update-ca-certificates

docker pull "$REDIS_IMAGE"
docker rm -f "$CONTAINER_NAME" >/dev/null 2>&1 || true
docker run --pull=never -d \
  --name "$CONTAINER_NAME" \
  -p 127.0.0.1:6379:6379 \
  -v "$CERT_DIR/runtime:/tls:ro" \
  --entrypoint redis-server \
  "$REDIS_IMAGE" \
  --port 0 \
  --tls-port 6379 \
  --tls-cert-file /tls/redis.crt \
  --tls-key-file /tls/redis.key \
  --tls-ca-cert-file /tls/ca.crt \
  --tls-auth-clients no \
  --aclfile /tls/users.acl \
  --appendonly no \
  --save ""

ready=false
for _ in $(seq 1 20); do
  if [ "$(docker inspect -f '{{.State.Running}}' "$CONTAINER_NAME" 2>/dev/null || echo false)" != "true" ]; then
    echo "::error::TLS Redis container exited unexpectedly."
    docker logs "$CONTAINER_NAME" 2>&1 | tail -n 80 || true
    exit 1
  fi

  if docker exec -e REDISCLI_AUTH="$REDIS_PASSWORD" "$CONTAINER_NAME" redis-cli --tls --cacert /tls/ca.crt \
      --user "$REDIS_USER" -p 6379 ping 2>/dev/null | grep -q PONG; then
    ready=true
    break
  fi
  sleep 1
done

if [ "$ready" != "true" ]; then
  echo "::error::TLS + ACL Redis failed readiness check."
  docker logs "$CONTAINER_NAME" 2>&1 | tail -n 80 || true
  exit 1
fi

REDIS_CONNECTION_STRING="127.0.0.1:6379,user=$REDIS_USER,password=$REDIS_PASSWORD,ssl=true,sslHost=localhost,abortConnect=true"
{
  echo "E2E_REDIS_CONNECTION_STRING=$REDIS_CONNECTION_STRING"
  echo "RETAILFLOW_TEST_REDIS_CONNECTION=$REDIS_CONNECTION_STRING"
} >> "$GITHUB_ENV"
rm -f "$CERT_DIR/ca.key" "$CERT_DIR/redis.csr" "$CERT_DIR/redis.ext"
echo "Redis 8 TLS + named ACL is ready."
