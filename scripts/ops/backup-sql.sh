#!/usr/bin/env bash
set -euo pipefail

# RetailFlow Automated SQL Server Backup Script (Finding 03 / GAP-011)
# Supports FULL, DIFF, and LOG backups with CHECKSUM, RESTORE VERIFYONLY,
# retention cleanup, optional encryption/off-site upload, and Prometheus-style metrics.

BACKUP_TYPE="${1:-${BACKUP_TYPE:-FULL}}"
SQL_HOST="${SQL_HOST:-sqlserver}"
SQL_PORT="${SQL_PORT:-1433}"
SQL_DB="${SQL_DB:-RetailFlowProduct}"
SQL_USER="${SQL_BACKUP_USER:-retailflow_backup}"
SQL_PASS="${SQL_BACKUP_PASSWORD:?SQL_BACKUP_PASSWORD must be set}"
SQL_ENCRYPT="${SQL_ENCRYPT:-Mandatory}"
SQL_TRUST_CERT="${SQL_TRUST_CERT:-false}"

BACKUP_DIR="${BACKUP_DIR:-/var/opt/mssql/backup}"
METRICS_DIR="${METRICS_DIR:-${BACKUP_DIR}/metrics}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-14}"
LOG_RETENTION_DAYS="${BACKUP_LOG_RETENTION_DAYS:-7}"
BACKUP_CERT_NAME="${BACKUP_CERT_NAME:-}"
REQUIRE_BACKUP_ENCRYPTION="${REQUIRE_BACKUP_ENCRYPTION:-false}"
BACKUP_OFFSITE_COMMAND="${BACKUP_OFFSITE_COMMAND:-}"
REQUIRE_OFFSITE_BACKUP="${REQUIRE_OFFSITE_BACKUP:-false}"

SQLCMD_BIN="${SQLCMD_BIN:-/opt/mssql-tools18/bin/sqlcmd}"
TIMESTAMP_UTC="$(date -u +%Y%m%dT%H%M%SZ)"
START_EPOCH="$(date -u +%s)"

mkdir -p "${BACKUP_DIR}/full" "${BACKUP_DIR}/diff" "${BACKUP_DIR}/log" "${METRICS_DIR}"

TRUST_FLAG=""
if [[ "${SQL_TRUST_CERT}" == "true" ]]; then
  TRUST_FLAG="-C"
fi

write_metrics() {
  local status="$1"
  local size_bytes="${2:-0}"
  local end_epoch
  end_epoch="$(date -u +%s)"
  local duration=$((end_epoch - START_EPOCH))
  local type_lower
  type_lower="$(echo "${BACKUP_TYPE}" | tr '[:upper:]' '[:lower:]')"
  cat > "${METRICS_DIR}/backup_${type_lower}.prom" <<EOF
# HELP retailflow_backup_last_status 1 if last backup succeeded, 0 if failed
# TYPE retailflow_backup_last_status gauge
retailflow_backup_last_status{type="${type_lower}",database="${SQL_DB}"} ${status}
# HELP retailflow_backup_last_success_timestamp_seconds Unix timestamp of last backup attempt
# TYPE retailflow_backup_last_success_timestamp_seconds gauge
retailflow_backup_last_timestamp_seconds{type="${type_lower}",database="${SQL_DB}"} ${end_epoch}
# HELP retailflow_backup_last_duration_seconds Duration of last backup in seconds
# TYPE retailflow_backup_last_duration_seconds gauge
retailflow_backup_last_duration_seconds{type="${type_lower}",database="${SQL_DB}"} ${duration}
# HELP retailflow_backup_last_size_bytes Size of last backup file in bytes
# TYPE retailflow_backup_last_size_bytes gauge
retailflow_backup_last_size_bytes{type="${type_lower}",database="${SQL_DB}"} ${size_bytes}
EOF
}

on_error() {
  local exit_code=$?
  echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"ERROR\",\"event\":\"backup_failed\",\"type\":\"${BACKUP_TYPE}\",\"database\":\"${SQL_DB}\",\"exit_code\":${exit_code}}" >&2
  write_metrics 0 0
  exit "${exit_code}"
}
trap on_error ERR

ENCRYPTION_CLAUSE=""
if [[ -n "${BACKUP_CERT_NAME}" ]]; then
  ENCRYPTION_CLAUSE=", ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = [${BACKUP_CERT_NAME}])"
elif [[ "${REQUIRE_BACKUP_ENCRYPTION}" == "true" ]]; then
  echo "ERROR: REQUIRE_BACKUP_ENCRYPTION=true but BACKUP_CERT_NAME is not set." >&2
  exit 2
fi

case "${BACKUP_TYPE}" in
  FULL)
    OUT_FILE="${BACKUP_DIR}/full/${SQL_DB}_FULL_${TIMESTAMP_UTC}.bak"
    TSQL="BACKUP DATABASE [${SQL_DB}] TO DISK = N'${OUT_FILE}' WITH CHECKSUM, COMPRESSION, INIT${ENCRYPTION_CLAUSE};"
    ;;
  DIFF)
    OUT_FILE="${BACKUP_DIR}/diff/${SQL_DB}_DIFF_${TIMESTAMP_UTC}.bak"
    TSQL="BACKUP DATABASE [${SQL_DB}] TO DISK = N'${OUT_FILE}' WITH DIFFERENTIAL, CHECKSUM, COMPRESSION, INIT${ENCRYPTION_CLAUSE};"
    ;;
  LOG)
    OUT_FILE="${BACKUP_DIR}/log/${SQL_DB}_LOG_${TIMESTAMP_UTC}.trn"
    TSQL="BACKUP LOG [${SQL_DB}] TO DISK = N'${OUT_FILE}' WITH CHECKSUM, COMPRESSION, INIT${ENCRYPTION_CLAUSE};"
    ;;
  *)
    echo "ERROR: Unsupported BACKUP_TYPE '${BACKUP_TYPE}'. Expected FULL, DIFF, or LOG." >&2
    exit 2
    ;;
esac

"${SQLCMD_BIN}" -S "${SQL_HOST},${SQL_PORT}" -U "${SQL_USER}" -P "${SQL_PASS}" -d master -b ${TRUST_FLAG} -Q "${TSQL}"
"${SQLCMD_BIN}" -S "${SQL_HOST},${SQL_PORT}" -U "${SQL_USER}" -P "${SQL_PASS}" -d master -b ${TRUST_FLAG} -Q "RESTORE VERIFYONLY FROM DISK = N'${OUT_FILE}' WITH CHECKSUM;"

FILE_SIZE=0
if [[ -f "${OUT_FILE}" ]]; then
  FILE_SIZE="$(wc -c < "${OUT_FILE}" | tr -d ' ')"
fi

if [[ -n "${BACKUP_OFFSITE_COMMAND}" ]]; then
  export BACKUP_FILE_PATH="${OUT_FILE}"
  export BACKUP_TYPE="${BACKUP_TYPE}"
  bash -c "${BACKUP_OFFSITE_COMMAND}"
elif [[ "${REQUIRE_OFFSITE_BACKUP}" == "true" ]]; then
  echo "ERROR: REQUIRE_OFFSITE_BACKUP=true but BACKUP_OFFSITE_COMMAND is not configured." >&2
  exit 3
fi

# Retention cleanup (only after verified backup & off-site step succeed)
find "${BACKUP_DIR}/full" -type f -name "*.bak" -mtime +"${RETENTION_DAYS}" -delete
find "${BACKUP_DIR}/diff" -type f -name "*.bak" -mtime +"${RETENTION_DAYS}" -delete
find "${BACKUP_DIR}/log"  -type f -name "*.trn" -mtime +"${LOG_RETENTION_DAYS}" -delete

write_metrics 1 "${FILE_SIZE}"
echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"backup_succeeded\",\"type\":\"${BACKUP_TYPE}\",\"database\":\"${SQL_DB}\",\"file\":\"${OUT_FILE}\",\"size_bytes\":${FILE_SIZE}}"
