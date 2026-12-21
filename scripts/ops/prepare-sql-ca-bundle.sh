#!/usr/bin/env bash
set -euo pipefail

# Build a combined public CA bundle (system public roots + private internal SQL CA)
# for RetailFlow API and sql-backup containers.
# Usage:
#   scripts/ops/prepare-sql-ca-bundle.sh <path-to-sql-ca.crt> [output-bundle.crt] [base-system-bundle.crt]
#
# Security guarantees:
#   - Rejects files containing any private key material.
#   - Validates X.509 PEM syntax, CA:TRUE basic constraint, and expiration window.
#   - Preserves existing public trust roots (e.g. for Brevo, managed Redis, SIEM, off-site backups).
#   - Writes atomically with mode 0644 (public trust material only).

SQL_CA_INPUT="${1:?Usage: $0 <path-to-sql-ca.crt> [output-bundle.crt] [base-system-bundle.crt]}"
OUTPUT_BUNDLE="${2:-deploy/certs/sql/ca/ca-bundle.crt}"
BASE_BUNDLE="${3:-/etc/ssl/certs/ca-certificates.crt}"

if [[ ! -f "$SQL_CA_INPUT" || ! -r "$SQL_CA_INPUT" ]]; then
  echo "ERROR: SQL CA certificate file not found or unreadable: ${SQL_CA_INPUT}" >&2
  exit 1
fi

if [[ ! -f "$BASE_BUNDLE" || ! -r "$BASE_BUNDLE" ]]; then
  echo "ERROR: Base system CA bundle not found or unreadable: ${BASE_BUNDLE}" >&2
  exit 1
fi

if grep -q "PRIVATE KEY" "$SQL_CA_INPUT"; then
  echo "ERROR: Refusing input containing a PRIVATE KEY. Supply only the public CA certificate (ca.crt)." >&2
  exit 1
fi

if ! openssl x509 -in "$SQL_CA_INPUT" -noout >/dev/null 2>&1; then
  echo "ERROR: Input is not a valid PEM-encoded X.509 certificate: ${SQL_CA_INPUT}" >&2
  exit 1
fi

if ! openssl x509 -in "$SQL_CA_INPUT" -noout -text | grep -q "CA:TRUE"; then
  echo "ERROR: Input certificate does not have basicConstraints CA:TRUE." >&2
  exit 1
fi

if ! openssl x509 -in "$SQL_CA_INPUT" -checkend 0 -noout >/dev/null 2>&1; then
  echo "ERROR: Input SQL CA certificate is already expired." >&2
  exit 1
fi

OUTPUT_DIR="$(dirname "$OUTPUT_BUNDLE")"
mkdir -p "$OUTPUT_DIR"
TMP_BUNDLE="$(mktemp "${OUTPUT_DIR}/.ca-bundle.XXXXXX")"
trap 'rm -f "$TMP_BUNDLE"' EXIT

cat "$BASE_BUNDLE" > "$TMP_BUNDLE"
printf '\n' >> "$TMP_BUNDLE"

SQL_CA_FP="$(openssl x509 -in "$SQL_CA_INPUT" -noout -fingerprint -sha256 | cut -d= -f2)"
already_present=0
CERT_SCAN_DIR="$(mktemp -d)"
awk -v dir="$CERT_SCAN_DIR" '
  /-----BEGIN CERTIFICATE-----/ { file = sprintf("%s/cert-%05d.pem", dir, ++n); inside = 1 }
  inside { print > file }
  /-----END CERTIFICATE-----/ { close(file); inside = 0 }
' "$BASE_BUNDLE"
for existing_cert in "$CERT_SCAN_DIR"/cert-*.pem; do
  [[ -f "$existing_cert" ]] || continue
  existing_fp="$(openssl x509 -in "$existing_cert" -noout -fingerprint -sha256 2>/dev/null | cut -d= -f2 || true)"
  if [[ "$existing_fp" == "$SQL_CA_FP" ]]; then
    already_present=1
    break
  fi
done
rm -rf "$CERT_SCAN_DIR"

if [[ "$already_present" -eq 1 ]]; then
  echo "INFO: SQL CA certificate (SHA-256 ${SQL_CA_FP}) is already present in base bundle; keeping single copy."
else
  cat "$SQL_CA_INPUT" >> "$TMP_BUNDLE"
  printf '\n' >> "$TMP_BUNDLE"
fi

if grep -q "PRIVATE KEY" "$TMP_BUNDLE"; then
  echo "ERROR: Generated bundle unexpectedly contains a PRIVATE KEY; aborting." >&2
  exit 1
fi

chmod 0644 "$TMP_BUNDLE"
mv -f "$TMP_BUNDLE" "$OUTPUT_BUNDLE"
trap - EXIT

echo "INFO: Combined CA bundle created atomically at ${OUTPUT_BUNDLE} (SHA-256 fingerprint: ${SQL_CA_FP})."
