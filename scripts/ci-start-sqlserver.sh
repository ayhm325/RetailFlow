#!/usr/bin/env bash
set -euo pipefail

CONTAINER_NAME="${1:?Container name is required}"
SA_PASSWORD="${2:?SA password is required}"
SQL_IMAGE="${3:-retailflow-sqlserver:prod}"

TLS_DIR="/tmp/${CONTAINER_NAME}-tls"
SSL_DIR="$TLS_DIR/sslcert"
rm -rf "$TLS_DIR"
mkdir -p "$SSL_DIR"

# Generate an ephemeral CA and a localhost server certificate so Microsoft.Data.SqlClient
# validates both the trust chain and hostname (TrustServerCertificate=False) in CI.
# Build the hardened SQL Server image when this isolated CI job has not built it yet.
if ! docker image inspect "$SQL_IMAGE" >/dev/null 2>&1; then
  if [[ "${SKIP_SQL_BUILD:-0}" == "1" ]]; then
    echo "SQL Server image '$SQL_IMAGE' is missing and SKIP_SQL_BUILD=1." >&2
    exit 1
  fi
  if [[ "$SQL_IMAGE" == retailflow-sqlserver:* ]]; then
    docker build --pull -f deploy/Dockerfile.sqlserver -t "$SQL_IMAGE" .
  fi
fi

openssl genrsa -out "$TLS_DIR/ca.key" 2048 >/dev/null 2>&1
openssl req -x509 -new -nodes -key "$TLS_DIR/ca.key" -sha256 -days 2 \
  -subj "/CN=RetailFlow-CI-SQL-CA" \
  -addext "basicConstraints=critical,CA:TRUE" \
  -addext "keyUsage=critical,keyCertSign,cRLSign" \
  -out "$SSL_DIR/ca.crt" >/dev/null 2>&1

openssl genrsa -out "$SSL_DIR/mssql.key" 2048 >/dev/null 2>&1
openssl req -new -key "$SSL_DIR/mssql.key" -subj "/CN=localhost" -out "$TLS_DIR/mssql.csr" >/dev/null 2>&1
cat > "$TLS_DIR/mssql.ext" <<'EOF'
basicConstraints=CA:FALSE
keyUsage=digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:localhost,IP:127.0.0.1
EOF
openssl x509 -req -in "$TLS_DIR/mssql.csr" -CA "$SSL_DIR/ca.crt" -CAkey "$TLS_DIR/ca.key" \
  -CAcreateserial -out "$SSL_DIR/mssql.crt" -days 2 -sha256 -extfile "$TLS_DIR/mssql.ext" >/dev/null 2>&1
rm -f "$TLS_DIR/ca.key" "$TLS_DIR/mssql.csr" "$TLS_DIR/mssql.ext" "$SSL_DIR/ca.srl"

sudo cp "$SSL_DIR/ca.crt" /usr/local/share/ca-certificates/retailflow-ci-sql-ca.crt
sudo update-ca-certificates >/dev/null

cat > "$TLS_DIR/mssql.conf" <<'EOF'
[network]
tlscert = /var/opt/mssql/sslcert/mssql.crt
tlskey = /var/opt/mssql/sslcert/mssql.key
tlsprotocols = 1.2
forceencryption = 1
EOF

# SQL Server 2022 Linux container runs as non-root mssql user (UID 10001, GID 0 per Microsoft Learn).
sudo chown -R 10001:0 "$SSL_DIR"
sudo chmod 700 "$SSL_DIR"
sudo chmod 600 "$SSL_DIR/mssql.key"
sudo chmod 644 "$SSL_DIR/mssql.crt" "$SSL_DIR/ca.crt"
sudo chown 10001:0 "$TLS_DIR/mssql.conf"
sudo chmod 644 "$TLS_DIR/mssql.conf"

docker run -d \
  --name "$CONTAINER_NAME" \
  -e ACCEPT_EULA=Y \
  -e "MSSQL_SA_PASSWORD=$SA_PASSWORD" \
  -p 1433:1433 \
  -v "$TLS_DIR/mssql.conf:/var/opt/mssql/mssql.conf:ro" \
  -v "$SSL_DIR:/var/opt/mssql/sslcert:ro" \
  "$SQL_IMAGE"

for i in $(seq 1 120); do
  if [ "$(docker inspect -f '{{.State.Running}}' "$CONTAINER_NAME" 2>/dev/null || echo false)" != "true" ]; then
    echo "SQL Server ($CONTAINER_NAME) exited during startup."
    break
  fi

  if docker exec -e SSL_CERT_FILE=/var/opt/mssql/sslcert/ca.crt -e SQLCMDPASSWORD="$SA_PASSWORD" "$CONTAINER_NAME" \
    /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -Nm -Q "IF EXISTS (SELECT 1 FROM sys.configurations WHERE name = N'external scripts enabled' AND value_in_use <> 0) THROW 51000, N'External scripts must remain disabled for RetailFlow SQL image', 1; SELECT 1;" >/dev/null 2>&1; then
    echo "SQL Server ($CONTAINER_NAME) is ready with strict TLS validation."
    exit 0
  fi
  sleep 1
done

echo "SQL Server ($CONTAINER_NAME) failed to become ready. Recent container logs:"
docker logs "$CONTAINER_NAME" 2>&1 | tail -n 80 || true
exit 1
