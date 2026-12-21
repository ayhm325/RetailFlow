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
    while IFS='=' read -r key value || [[ -n "$key" ]]; do
        key="${key%$'\r'}"
        value="${value%$'\r'}"
        [[ -z "$key" || "$key" == \#* ]] && continue
        if [[ "$value" == \"*\" && "$value" == *\" && ${#value} -ge 2 ]]; then
            value="${value:1:${#value}-2}"
        elif [[ "$value" == \'*\' && "$value" == *\' && ${#value} -ge 2 ]]; then
            value="${value:1:${#value}-2}"
        fi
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

if [[ ! "$DUCKDNS_TOKEN" =~ ^[A-Za-z0-9-]+$ ]]; then
    echo "ERROR: Invalid DUCKDNS_TOKEN format." >&2
    exit 1
fi

ip_param="${DUCKDNS_IP:-}"
if [[ -n "$ip_param" ]]; then
    if [[ ! "$ip_param" =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]]; then
        echo "ERROR: Invalid IPv4 format for DUCKDNS_IP." >&2
        exit 1
    fi
    IFS='.' read -r o1 o2 o3 o4 <<< "$ip_param"
    for octet in "$o1" "$o2" "$o3" "$o4"; do
        if (( 10#$octet > 255 )); then
            echo "ERROR: Invalid IPv4 format for DUCKDNS_IP." >&2
            exit 1
        fi
    done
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
