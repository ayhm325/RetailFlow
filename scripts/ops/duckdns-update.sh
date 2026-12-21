#!/usr/bin/env bash
set -euo pipefail

# DuckDNS dynamic IP updater.
# Reads DUCKDNS_SUBDOMAIN and DUCKDNS_TOKEN from environment or a protected file (chmod 600).
# Passes credentials to curl via stdin (--config -) so tokens never appear in process arguments or logs.

ENV_FILE="${DUCKDNS_ENV_FILE:-}"
if [[ -n "$ENV_FILE" ]]; then
    if [[ ! -f "$ENV_FILE" ]]; then
        echo "ERROR: DUCKDNS_ENV_FILE not found: ${ENV_FILE}" >&2
        exit 1
    fi
    while IFS='=' read -r key value; do
        [[ -z "$key" || "$key" == \#* ]] && continue
        case "$key" in
            DUCKDNS_SUBDOMAIN) [[ -z "${DUCKDNS_SUBDOMAIN:-}" ]] && DUCKDNS_SUBDOMAIN="$value" ;;
            DUCKDNS_TOKEN) [[ -z "${DUCKDNS_TOKEN:-}" ]] && DUCKDNS_TOKEN="$value" ;;
            DUCKDNS_IP) [[ -z "${DUCKDNS_IP:-}" ]] && DUCKDNS_IP="$value" ;;
        esac
    done < "$ENV_FILE"
fi

if [[ -z "${DUCKDNS_SUBDOMAIN:-}" ]]; then
    echo "ERROR: DUCKDNS_SUBDOMAIN is required." >&2
    exit 1
fi

if [[ -z "${DUCKDNS_TOKEN:-}" ]]; then
    echo "ERROR: DUCKDNS_TOKEN is required." >&2
    exit 1
fi

# Strip optional .duckdns.org suffix if provided.
subdomain="${DUCKDNS_SUBDOMAIN%.duckdns.org}"
if [[ ! "$subdomain" =~ ^[A-Za-z0-9-]+$ ]]; then
    echo "ERROR: Invalid DUCKDNS_SUBDOMAIN format." >&2
    exit 1
fi

ip_param="${DUCKDNS_IP:-}"
if [[ -n "$ip_param" && ! "$ip_param" =~ ^[0-9.]+$ ]]; then
    echo "ERROR: Invalid IPv4 format for DUCKDNS_IP." >&2
    exit 1
fi

# Send URL through curl stdin config to prevent token exposure in /proc/<pid>/cmdline.
response="$(printf 'url = "https://www.duckdns.org/update?domains=%s&token=%s&ip=%s"\n' \
    "$subdomain" "$DUCKDNS_TOKEN" "$ip_param" | \
    curl -sS --fail --max-time 15 --config -)"

if [[ "$response" == "OK" ]]; then
    echo "INFO: DuckDNS update succeeded for ${subdomain}.duckdns.org."
    exit 0
fi

echo "ERROR: DuckDNS update failed for ${subdomain}.duckdns.org (response was not OK)." >&2
exit 1
