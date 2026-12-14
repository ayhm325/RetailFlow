#!/usr/bin/env bash
set -euo pipefail

CONTAINER_NAME="${1:?Container name is required}"
SA_PASSWORD="${2:?SA password is required}"

TLS_DIR="/tmp/${CONTAINER_NAME}-tls"
rm -rf "$TLS_DIR"
mkdir -p "$TLS_DIR"

# Generate an ephemeral CA and a localhost server certificate so Microsoft.Data.SqlClient
# validates both the trust chain and hostname (TrustServerCertificate=False) in CI.
openssl genrsa -out "$TLS_DIR/ca.key" 2048 >/dev/null 2>&1
openssl req -x509 -new -nodes -key "$TLS_DIR/ca.key" -sha256 -days 2 \
  -subj "/CN=RetailFlow-CI-SQL-CA" \
  -out "$TLS_DIR/ca.crt" >/dev/null 2>&1

openssl genrsa -out "$TLS_DIR/mssql.key" 2048 >/dev/null 2>&1
openssl req -new -key "$TLS_DIR/mssql.key" -subj "/CN=localhost" -out "$TLS_DIR/mssql.csr" >/dev/null 2>&1
cat > "$TLS_DIR/mssql.ext" <<'EOF'
basicConstraints=CA:FALSE
keyUsage=digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:localhost,IP:127.0.0.1
EOF
openssl x509 -req -in "$TLS_DIR/mssql.csr" -CA "$TLS_DIR/ca.crt" -CAkey "$TLS_DIR/ca.key" \
  -CAcreateserial -out "$TLS_DIR/mssql.crt" -days 2 -sha256 -extfile "$TLS_DIR/mssql.ext" >/dev/null 2>&1

sudo cp "$TLS_DIR/ca.crt" /usr/local/share/ca-certificates/retailflow-ci-sql-ca.crt
sudo update-ca-certificates >/dev/null

cat > "$TLS_DIR/mssql.conf" <<'EOF'
[network]
tlscert = /etc/ssl/certs/mssql.crt
tlskey = /etc/ssl/private/mssql.key
tlsprotocols = 1.2
forceencryption = 1
EOF

chmod 644 "$TLS_DIR/mssql.conf" "$TLS_DIR/mssql.crt" "$TLS_DIR/mssql.key"

docker run -d \
  --name "$CONTAINER_NAME" \
  -e ACCEPT_EULA=Y \
  -e "MSSQL_SA_PASSWORD=$SA_PASSWORD" \
  -p 1433:1433 \
  -v "$TLS_DIR/mssql.conf:/var/opt/mssql/mssql.conf:ro" \
  -v "$TLS_DIR/mssql.crt:/etc/ssl/certs/mssql.crt:ro" \
  -v "$TLS_DIR/mssql.key:/etc/ssl/private/mssql.key:ro" \
  mcr.microsoft.com/mssql/server:2022-latest

for i in $(seq 1 24); do
  if docker exec "$CONTAINER_NAME" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA_PASSWORD" -C -Q "SELECT 1" >/dev/null 2>&1; then
    echo "SQL Server ($CONTAINER_NAME) is ready with TLS enabled."
    exit 0
  fi
  sleep 5
done

echo "SQL Server ($CONTAINER_NAME) failed to become ready."
exit 1
