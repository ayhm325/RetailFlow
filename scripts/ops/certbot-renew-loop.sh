#!/bin/sh
set -eu

# Automated Certbot renewal loop without mounting /var/run/docker.sock.
# Nginx detects certificate updates via its internal SHA-256 watcher and reloads safely.

INTERVAL_SECONDS="${CERTBOT_RENEW_INTERVAL_SECONDS:-43200}"
case "$INTERVAL_SECONDS" in
    ''|*[!0-9]*|0*)
        echo "ERROR: CERTBOT_RENEW_INTERVAL_SECONDS must be a positive integer >= 60." >&2
        exit 1
        ;;
esac
if [ "$INTERVAL_SECONDS" -lt 60 ]; then
    echo "ERROR: CERTBOT_RENEW_INTERVAL_SECONDS must be a positive integer >= 60." >&2
    exit 1
fi
STATUS_DIR="/var/lib/letsencrypt/status"
STATUS_FILE="${STATUS_DIR}/renewal-status.env"
mkdir -p "$STATUS_DIR"

consecutive_failures=0

write_status() {
    status="$1"
    exit_code="$2"
    timestamp="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
    tmp_file="${STATUS_FILE}.tmp"
    cat > "$tmp_file" <<EOF
LAST_ATTEMPT_UTC=${timestamp}
RENEWAL_STATUS=${status}
LAST_EXIT_CODE=${exit_code}
CONSECUTIVE_FAILURES=${consecutive_failures}
EOF
    mv "$tmp_file" "$STATUS_FILE"
}

trap 'echo "INFO: Stopping Certbot renewal loop."; exit 0' TERM INT

echo "INFO: Starting Certbot renewal loop (interval=${INTERVAL_SECONDS}s)."

while :; do
    if certbot renew --webroot -w /var/www/certbot --non-interactive; then
        consecutive_failures=0
        write_status "OK" "0"
        echo "INFO: Certbot renewal check completed successfully."
    else
        exit_code=$?
        consecutive_failures=$((consecutive_failures + 1))
        write_status "FAIL" "$exit_code"
        echo "ERROR: Certbot renewal check failed (exit_code=${exit_code}, consecutive_failures=${consecutive_failures})." >&2
    fi

    sleep "$INTERVAL_SECONDS" &
    wait "$!" || exit 0
done
