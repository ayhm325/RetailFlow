#!/bin/sh
set -eu

# The first SAN is the Certbot lineage name; the certificate covers all four portal origins.
: "${PORTAL_PLATFORM_HOSTNAME:?PORTAL_PLATFORM_HOSTNAME is required}"
: "${PORTAL_COMPANY_HOSTNAME:?PORTAL_COMPANY_HOSTNAME is required}"
: "${PORTAL_MERCHANT_HOSTNAME:?PORTAL_MERCHANT_HOSTNAME is required}"
: "${PORTAL_STOREFRONT_HOSTNAME:?PORTAL_STOREFRONT_HOSTNAME is required}"

validate_hostname() {
    name="$1"
    case "$name" in
        *[!A-Za-z0-9.-]*|-*|*-|.*|*.|*..*)
            echo "ERROR: Invalid portal hostname: $name" >&2
            exit 1
            ;;
    esac
    case "$name" in
        *.*) ;;
        *)
            echo "ERROR: Portal hostname must be a fully-qualified DNS name: $name" >&2
            exit 1
            ;;
    esac
}

for host in "$PORTAL_PLATFORM_HOSTNAME" "$PORTAL_COMPANY_HOSTNAME" "$PORTAL_MERCHANT_HOSTNAME" "$PORTAL_STOREFRONT_HOSTNAME"; do
    validate_hostname "$host"
done

if [ "$PORTAL_PLATFORM_HOSTNAME" = "$PORTAL_COMPANY_HOSTNAME" ] ||
   [ "$PORTAL_PLATFORM_HOSTNAME" = "$PORTAL_MERCHANT_HOSTNAME" ] ||
   [ "$PORTAL_PLATFORM_HOSTNAME" = "$PORTAL_STOREFRONT_HOSTNAME" ] ||
   [ "$PORTAL_COMPANY_HOSTNAME" = "$PORTAL_MERCHANT_HOSTNAME" ] ||
   [ "$PORTAL_COMPANY_HOSTNAME" = "$PORTAL_STOREFRONT_HOSTNAME" ] ||
   [ "$PORTAL_MERCHANT_HOSTNAME" = "$PORTAL_STOREFRONT_HOSTNAME" ]; then
    echo "ERROR: Portal hostnames must be unique." >&2
    exit 1
fi

CERT_DIR="/etc/letsencrypt/live/${PORTAL_PLATFORM_HOSTNAME}"
FULLCHAIN="${CERT_DIR}/fullchain.pem"
PRIVKEY="${CERT_DIR}/privkey.pem"
ACTIVE_CONF="/etc/nginx/conf.d/default.conf"
TEMPLATE_DIR="/etc/nginx/templates"
STATE_FILE="/tmp/active_cert_sha256"
PORTAL_ENV="${PORTAL_PLATFORM_HOSTNAME} ${PORTAL_COMPANY_HOSTNAME} ${PORTAL_MERCHANT_HOSTNAME} ${PORTAL_STOREFRONT_HOSTNAME}"

render_config() {
    mode="$1"
    if [ "$mode" = "https" ]; then
        envsubst '${PORTAL_PLATFORM_HOSTNAME} ${PORTAL_COMPANY_HOSTNAME} ${PORTAL_MERCHANT_HOSTNAME} ${PORTAL_STOREFRONT_HOSTNAME}' < "${TEMPLATE_DIR}/https.conf.template" > "${ACTIVE_CONF}.next"
    else
        envsubst '${PORTAL_PLATFORM_HOSTNAME} ${PORTAL_COMPANY_HOSTNAME} ${PORTAL_MERCHANT_HOSTNAME} ${PORTAL_STOREFRONT_HOSTNAME}' < "${TEMPLATE_DIR}/http-bootstrap.conf.template" > "${ACTIVE_CONF}.next"
    fi
    mv "${ACTIVE_CONF}.next" "${ACTIVE_CONF}"
}

certs_ready() {
    [ -r "$FULLCHAIN" ] && [ -r "$PRIVKEY" ]
}

if certs_ready; then
    echo "INFO: SAN TLS certificate found for ${PORTAL_ENV}; starting Nginx in HTTPS mode."
    render_config "https"
    sha256sum "$FULLCHAIN" | awk '{print $1}' > "$STATE_FILE"
else
    echo "WARN: TLS SAN certificate not found at ${FULLCHAIN}; starting Nginx in ACME HTTP-01 bootstrap mode."
    render_config "bootstrap"
    echo "NONE" > "$STATE_FILE"
fi

nginx -t

watch_certs() {
    while :; do
        sleep "${NGINX_CERT_CHECK_INTERVAL_SECONDS:-3600}" &
        wait "$!" || exit 0

        if certs_ready; then
            new_hash="$(sha256sum "$FULLCHAIN" | awk '{print $1}')"
            old_hash="$(cat "$STATE_FILE" 2>/dev/null || echo 'NONE')"
            if [ "$new_hash" != "$old_hash" ]; then
                echo "INFO: Detected new/renewed portal SAN TLS certificate; validating and reloading Nginx."
                render_config "https"
                if nginx -t; then
                    nginx -s reload
                    echo "$new_hash" > "$STATE_FILE"
                    echo "INFO: Nginx reloaded successfully with updated portal SAN TLS certificate."
                else
                    echo "ERROR: Nginx config test failed after certificate change; retaining previous active configuration." >&2
                fi
            fi
        fi
    done
}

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
