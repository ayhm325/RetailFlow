#!/usr/bin/env bash
set -euo pipefail

# Request/expand one Let's Encrypt SAN certificate for the four RetailFlow portal origins.
# DNS for all four names must resolve to this edge and inbound TCP/80 must reach Nginx.
# Usage: scripts/ops/init-letsencrypt.sh [--staging] [--dry-run]

COMPOSE_FILE="${COMPOSE_FILE:-deploy/docker-compose.prod.yml}"
ENV_FILE="${ENV_FILE:-deploy/.env}"
STAGING=0
DRY_RUN=0

for arg in "$@"; do
    case "$arg" in
        --staging) STAGING=1 ;;
        --dry-run) DRY_RUN=1 ;;
        -h|--help)
            echo "Usage: $0 [--staging] [--dry-run]"
            exit 0
            ;;
        *)
            echo "ERROR: Unknown argument: $arg" >&2
            exit 1
            ;;
    esac
done

if [[ -f "$ENV_FILE" ]]; then
    # Read only the four portal hostnames and CERTBOT_EMAIL; never execute the .env file as shell code.
    while IFS='=' read -r key value || [[ -n "$key" ]]; do
        key="${key%$'\r'}"
        value="${value%$'\r'}"
        [[ -z "$key" || "$key" == \#* ]] && continue
        if [[ "$value" == \"* && "$value" == *\" && ${#value} -ge 2 ]]; then
            value="${value:1:${#value}-2}"
        elif [[ "$value" == \'*\' && "$value" == *\' && ${#value} -ge 2 ]]; then
            value="${value:1:${#value}-2}"
        fi
        case "$key" in
            PORTAL_PLATFORM_HOSTNAME|PORTAL_COMPANY_HOSTNAME|PORTAL_MERCHANT_HOSTNAME|PORTAL_STOREFRONT_HOSTNAME|CERTBOT_EMAIL)
                if [[ -z "${!key:-}" ]]; then
                    printf -v "$key" '%s' "$value"
                fi
                ;;
        esac
    done < "$ENV_FILE"
fi

required_vars=(PORTAL_PLATFORM_HOSTNAME PORTAL_COMPANY_HOSTNAME PORTAL_MERCHANT_HOSTNAME PORTAL_STOREFRONT_HOSTNAME CERTBOT_EMAIL)
for name in "${required_vars[@]}"; do
    if [[ -z "${!name:-}" ]]; then
        echo "ERROR: $name is required (environment or $ENV_FILE)." >&2
        exit 1
    fi
done

portal_hosts=("$PORTAL_PLATFORM_HOSTNAME" "$PORTAL_COMPANY_HOSTNAME" "$PORTAL_MERCHANT_HOSTNAME" "$PORTAL_STOREFRONT_HOSTNAME")
for host in "${portal_hosts[@]}"; do
    if [[ ! "$host" =~ ^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$ || "$host" == *..* || "$host" != *.* ]]; then
        echo "ERROR: Invalid fully-qualified portal hostname: $host" >&2
        exit 1
    fi
done

if [[ "${#portal_hosts[@]}" -ne "$(printf '%s\n' "${portal_hosts[@]}" | sort -fu | wc -l | tr -d ' ')" ]]; then
    echo "ERROR: Portal hostnames must be four unique names." >&2
    exit 1
fi

if [[ "$STAGING" -eq 1 && "$DRY_RUN" -eq 0 ]]; then
    echo "ERROR: Refusing to save a staging certificate into the production certbot-certs volume." >&2
    echo "Use '--staging --dry-run' to validate ACME without contaminating production storage." >&2
    exit 1
fi

CERT_LINEAGE="$PORTAL_PLATFORM_HOSTNAME"
CERT_PATH="/etc/letsencrypt/live/$CERT_LINEAGE/fullchain.pem"

echo "INFO: Starting Nginx ACME HTTP-01 bootstrap for all four portal origins..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" up -d --no-deps nginx

if [[ "$DRY_RUN" -eq 0 ]]; then
    existing_issuer="$(docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" run --rm --entrypoint sh certbot \
        -c "if [ -r '$CERT_PATH' ]; then openssl x509 -in '$CERT_PATH' -noout -issuer 2>/dev/null || true; fi" || true)"
    if [[ "$existing_issuer" == *"(STAGING)"* || "$existing_issuer" == *"Fake LE"* ]]; then
        echo "ERROR: Existing production lineage is a Let's Encrypt STAGING certificate: $existing_issuer" >&2
        echo "Inspect and remove the staging lineage only after backing up the certbot-certs volume." >&2
        exit 1
    fi
fi

CERTBOT_ARGS=(
    certonly
    --webroot -w /var/www/certbot
    --cert-name "$CERT_LINEAGE"
    --expand
    --email "$CERTBOT_EMAIL"
    -d "$PORTAL_PLATFORM_HOSTNAME"
    -d "$PORTAL_COMPANY_HOSTNAME"
    -d "$PORTAL_MERCHANT_HOSTNAME"
    -d "$PORTAL_STOREFRONT_HOSTNAME"
    --agree-tos
    --no-eff-email
    --non-interactive
)

if [[ "$STAGING" -eq 1 ]]; then
    CERTBOT_ARGS+=(--staging)
fi
if [[ "$DRY_RUN" -eq 1 ]]; then
    CERTBOT_ARGS+=(--dry-run)
fi

echo "INFO: Requesting SAN certificate for: ${portal_hosts[*]}"
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" run --rm --entrypoint certbot certbot "${CERTBOT_ARGS[@]}"

if [[ "$DRY_RUN" -eq 1 ]]; then
    echo "INFO: Certbot dry-run succeeded."
    exit 0
fi

echo "INFO: Restarting Nginx to activate the portal SAN certificate..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" restart nginx
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" exec -T nginx nginx -t

echo "INFO: Four-portal TLS certificate bootstrap completed."
