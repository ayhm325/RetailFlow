#!/usr/bin/env bash
set -euo pipefail

# Bootstrap initial Let's Encrypt certificate via HTTP-01 webroot challenge.
# Usage:
#   scripts/ops/init-letsencrypt.sh [--staging] [--dry-run]
# Required environment variables (or loaded from deploy/.env):
#   PUBLIC_HOSTNAME   e.g. myshop.duckdns.org
#   CERTBOT_EMAIL     email for Let's Encrypt expiry/security notices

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
    # Read only PUBLIC_HOSTNAME and CERTBOT_EMAIL without executing arbitrary shell code.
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
            PUBLIC_HOSTNAME) [[ -z "${PUBLIC_HOSTNAME:-}" ]] && PUBLIC_HOSTNAME="$value" ;;
            CERTBOT_EMAIL) [[ -z "${CERTBOT_EMAIL:-}" ]] && CERTBOT_EMAIL="$value" ;;
        esac
    done < "$ENV_FILE"
fi

if [[ -z "${PUBLIC_HOSTNAME:-}" ]]; then
    echo "ERROR: PUBLIC_HOSTNAME is required (set in environment or ${ENV_FILE})." >&2
    exit 1
fi

if [[ -z "${CERTBOT_EMAIL:-}" ]]; then
    echo "ERROR: CERTBOT_EMAIL is required (set in environment or ${ENV_FILE})." >&2
    exit 1
fi

if [[ ! "$PUBLIC_HOSTNAME" =~ ^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$ || "$PUBLIC_HOSTNAME" == *..* ]]; then
    echo "ERROR: Invalid PUBLIC_HOSTNAME format: ${PUBLIC_HOSTNAME}" >&2
    exit 1
fi

if [[ "$STAGING" -eq 1 && "$DRY_RUN" -eq 0 ]]; then
    echo "ERROR: Refusing to save a staging certificate into the production certbot-certs volume." >&2
    echo "Use '--staging --dry-run' (or '--dry-run') to validate ACME issuance without contaminating production storage." >&2
    exit 1
fi

echo "INFO: Ensuring Nginx is running for ACME HTTP-01 challenge on port 80..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" up -d --no-deps nginx

# Refuse to silently retain a staging/test certificate inside the production certificate volume.
if [[ "$DRY_RUN" -eq 0 ]]; then
    existing_issuer="$(docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" run --rm --entrypoint sh certbot \
        -c "if [ -r '/etc/letsencrypt/live/${PUBLIC_HOSTNAME}/fullchain.pem' ]; then openssl x509 -in '/etc/letsencrypt/live/${PUBLIC_HOSTNAME}/fullchain.pem' -noout -issuer 2>/dev/null || true; fi" || true)"
    if [[ "$existing_issuer" == *"(STAGING)"* || "$existing_issuer" == *"Fake LE"* ]]; then
        echo "ERROR: Existing certificate in production certbot-certs volume was issued by Let's Encrypt STAGING (${existing_issuer})." >&2
        echo "Refusing to continue automatically. Inspect certbot certificates and back up/remove the staging lineage manually before issuing a production certificate." >&2
        exit 1
    fi
fi

CERTBOT_ARGS=(
    certonly
    --webroot
    -w /var/www/certbot
    --email "$CERTBOT_EMAIL"
    -d "$PUBLIC_HOSTNAME"
    --agree-tos
    --no-eff-email
    --non-interactive
    --keep-until-expiring
)

if [[ "$STAGING" -eq 1 ]]; then
    echo "INFO: Using Let's Encrypt STAGING environment."
    CERTBOT_ARGS+=(--staging)
fi

if [[ "$DRY_RUN" -eq 1 ]]; then
    echo "INFO: Running Certbot in DRY-RUN mode (no certificate files will be saved)."
    CERTBOT_ARGS+=(--dry-run)
fi

echo "INFO: Requesting certificate for ${PUBLIC_HOSTNAME}..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" run --rm --entrypoint certbot certbot "${CERTBOT_ARGS[@]}"

if [[ "$DRY_RUN" -eq 1 ]]; then
    echo "INFO: Dry-run succeeded."
    exit 0
fi

echo "INFO: Restarting Nginx to activate HTTPS configuration immediately..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" restart nginx

echo "INFO: Verifying Nginx configuration..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" exec -T nginx nginx -t

echo "INFO: Initial certificate bootstrap complete for ${PUBLIC_HOSTNAME}."
