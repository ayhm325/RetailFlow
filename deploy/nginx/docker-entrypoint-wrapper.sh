#!/bin/sh
set -eu

# Validate PUBLIC_HOSTNAME before substituting into Nginx configuration.
if [ -z "${PUBLIC_HOSTNAME:-}" ]; then
    echo "ERROR: PUBLIC_HOSTNAME environment variable is required." >&2
    exit 1
fi

case "$PUBLIC_HOSTNAME" in
    *[!A-Za-z0-9.-]*|-*|*-|.*|*.|*..*)
        echo "ERROR: PUBLIC_HOSTNAME contains invalid characters: $PUBLIC_HOSTNAME" >&2
        exit 1
        ;;
esac

CERT_DIR="/etc/letsencrypt/live/${PUBLIC_HOSTNAME}"
FULLCHAIN="${CERT_DIR}/fullchain.pem"
PRIVKEY="${CERT_DIR}/privkey.pem"
ACTIVE_CONF="/etc/nginx/conf.d/default.conf"
TEMPLATE_DIR="/etc/nginx/templates"
STATE_FILE="/tmp/active_cert_sha256"

render_config() {
    mode="$1"
    if [ "$mode" = "https" ]; then
        envsubst '${PUBLIC_HOSTNAME}' < "${TEMPLATE_DIR}/https.conf.template" > "${ACTIVE_CONF}.next"
    else
        envsubst '${PUBLIC_HOSTNAME}' < "${TEMPLATE_DIR}/http-bootstrap.conf.template" > "${ACTIVE_CONF}.next"
    fi
    mv "${ACTIVE_CONF}.next" "${ACTIVE_CONF}"
}

certs_ready() {
    [ -r "$FULLCHAIN" ] && [ -r "$PRIVKEY" ]
}

if certs_ready; then
    echo "INFO: TLS certificate found for ${PUBLIC_HOSTNAME}; starting Nginx in HTTPS mode."
    render_config "https"
    sha256sum "$FULLCHAIN" | awk '{print $1}' > "$STATE_FILE"
else
    echo "WARN: TLS certificate not found at ${FULLCHAIN}; starting Nginx in ACME HTTP-01 bootstrap mode."
    render_config "bootstrap"
    echo "NONE" > "$STATE_FILE"
fi

nginx -t

# Optional certificate watcher: reloads Nginx only when certificates appear or change.
# Avoids mounting /var/run/docker.sock into Certbot.
watch_certs() {
    while :; do
        sleep "${NGINX_CERT_CHECK_INTERVAL_SECONDS:-3600}" &
        wait "$!" || exit 0

        if certs_ready; then
            new_hash="$(sha256sum "$FULLCHAIN" | awk '{print $1}')"
            old_hash="$(cat "$STATE_FILE" 2>/dev/null || echo 'NONE')"
            if [ "$new_hash" != "$old_hash" ]; then
                echo "INFO: Detected new or renewed TLS certificate for ${PUBLIC_HOSTNAME}; validating and reloading Nginx."
                render_config "https"
                if nginx -t; then
                    nginx -s reload
                    echo "$new_hash" > "$STATE_FILE"
                    echo "INFO: Nginx reloaded successfully with updated TLS certificate."
                else
                    echo "ERROR: Nginx config test failed after certificate change; keeping previous active configuration." >&2
                fi
            fi
        fi
    done
}

# Start Nginx in foreground, with background watcher terminated cleanly on shutdown.
watch_certs &
WATCHER_PID=$!

cleanup() {
    kill "$WATCHER_PID" 2>/dev/null || true
    if [ -n "${NGINX_PID:-}" ]; then
        kill -QUIT "$NGINX_PID" 2>/dev/null || true
        wait "$NGINX_PID" 2>/dev/null || true
    fi
}
trap cleanup TERM INT

nginx -g "daemon off;" &
NGINX_PID=$!
wait "$NGINX_PID"
