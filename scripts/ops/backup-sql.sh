#!/usr/bin/env bash
set -euo pipefail

# RetailFlow Durable SQL Server Backup & Off-site Upload Script (WS-02 / WS-03)
# Modes: FULL | DIFF | LOG | RETRY_OFFSITE
# Features:
#   - Atomic directory lock (prevents overlapping runs)
#   - Local backup -> RESTORE VERIFYONLY -> RESTORE HEADERONLY LSN metadata -> SHA-256 manifest
#   - Durable schedule_state.env updated on local verification (prevents duplicate backups on offsite failure)
#   - Exponential backoff with jitter for pending offsite retries
#   - Atomic Prometheus textfile metrics (.tmp -> mv) distinguishing attempt vs success

MODE="${1:-${BACKUP_TYPE:-FULL}}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SQL_HOST="${SQL_HOST:-sqlserver}"
SQL_PORT="${SQL_PORT:-1433}"
SQL_DB="${SQL_DB:-RetailFlowProduct}"
SQL_USER="${SQL_BACKUP_USER:-retailflow_backup}"
SQL_PASS="${SQL_BACKUP_PASSWORD:-}"
SQL_TRUST_CERT="${SQL_TRUST_CERT:-false}"

BACKUP_DIR="${BACKUP_DIR:-/var/opt/mssql/backup}"
MANIFEST_DIR="${BACKUP_DIR}/manifest"
STATE_DIR="${BACKUP_DIR}/state"
METRICS_DIR="${METRICS_DIR:-${BACKUP_DIR}/metrics}"
LOCK_DIR="${BACKUP_DIR}/locks/backup.lock"

BACKUP_CERT_NAME="${BACKUP_CERT_NAME:-}"
REQUIRE_BACKUP_ENCRYPTION="${REQUIRE_BACKUP_ENCRYPTION:-false}"
BACKUP_OFFSITE_COMMAND="${BACKUP_OFFSITE_COMMAND:-}"
REQUIRE_OFFSITE_BACKUP="${REQUIRE_OFFSITE_BACKUP:-false}"
MAX_PENDING_OFFSITE="${BACKUP_MAX_PENDING_OFFSITE:-50}"
RETRY_BASE_SECONDS="${BACKUP_RETRY_BASE_SECONDS:-60}"
MAX_RETRY_BACKOFF_SECONDS="${BACKUP_MAX_RETRY_BACKOFF_SECONDS:-3600}"

SQLCMD_BIN="${SQLCMD_BIN:-/opt/mssql-tools18/bin/sqlcmd}"
TIMESTAMP_UTC="$(date -u +%Y%m%dT%H%M%SZ)"
START_EPOCH="$(date -u +%s)"

mkdir -p "${BACKUP_DIR}/full" "${BACKUP_DIR}/diff" "${BACKUP_DIR}/log" "${MANIFEST_DIR}" "${STATE_DIR}" "${METRICS_DIR}" "${BACKUP_DIR}/locks"
BACKUP_DIR="$(realpath -e -- "${BACKUP_DIR}")"
MANIFEST_DIR="${BACKUP_DIR}/manifest"
STATE_DIR="${BACKUP_DIR}/state"
LOCK_DIR="${BACKUP_DIR}/locks/backup.lock"
METRICS_DIR="$(realpath -e -- "${METRICS_DIR}")"
for managed_dir in full diff log manifest state locks; do
  if [[ ! -d "${BACKUP_DIR}/${managed_dir}" || -L "${BACKUP_DIR}/${managed_dir}" ]]; then
    echo "ERROR: Managed backup directory '${managed_dir}' must be a real directory, not a symlink." >&2
    exit 2
  fi
done
source "${SCRIPT_DIR}/backup-state-lib.sh"

JOB_SUCCEEDED=0
LAST_SIZE_BYTES=0
OFFSITE_LAST_STATUS=1
LOCK_ACQUIRED=0

atomic_write() {
  local target="$1"
  local content="$2"
  local tmp="${target}.tmp.$$"
  printf '%s\n' "${content}" > "${tmp}"
  mv -f "${tmp}" "${target}"
}

count_pending_offsite() {
  local count=0
  local invalid=0
  local m status backup_type local_verified

  for m in "${MANIFEST_DIR}"/*.manifest; do
    [[ -e "${m}" || -L "${m}" ]] || continue
    if [[ -L "${m}" || ! -f "${m}" ]] || ! rf_load_backup_manifest "${m}"; then
      invalid=1
      continue
    fi

    status="${RF_BACKUP_RECORD[offsite_status]:-}"
    backup_type="${RF_BACKUP_RECORD[backup_type]:-}"
    local_verified="${RF_BACKUP_RECORD[local_verified]:-}"

    if [[ ( "$status" != "pending" && "$status" != "verified" && "$status" != "not_required" ) ||
          ( "$backup_type" != "FULL" && "$backup_type" != "DIFF" && "$backup_type" != "LOG" ) ||
          "$local_verified" != "true" ]]; then
      invalid=1
      continue
    fi

    if [[ "$status" == "pending" ]]; then
      count=$((count + 1))
    fi
  done

  echo "${count}"
  if [[ "$invalid" -eq 1 ]]; then
    return 1
  fi
  return 0
}

write_metrics() {
  local end_epoch
  end_epoch="$(date -u +%s)"
  local duration=$((end_epoch - START_EPOCH))
  local mode_lower
  mode_lower="$(echo "${MODE}" | tr '[:upper:]' '[:lower:]')"
  local pending_count manifest_validation_status
  if pending_count="$(count_pending_offsite)"; then
    manifest_validation_status=1
  else
    manifest_validation_status=0
  fi

  local state_file="${STATE_DIR}/schedule_state.env"
  local last_full=0 last_diff=0 last_log=0 last_offsite=0
  if [[ -f "${state_file}" ]]; then
    if rf_load_backup_schedule_state "${state_file}"; then
      last_full="${RF_BACKUP_RECORD[LAST_FULL_EPOCH]:-0}"
      last_diff="${RF_BACKUP_RECORD[LAST_DIFF_EPOCH]:-0}"
      last_log="${RF_BACKUP_RECORD[LAST_LOG_EPOCH]:-0}"
      last_offsite="${RF_BACKUP_RECORD[LAST_OFFSITE_SUCCESS_EPOCH]:-0}"
      if ! rf_is_safe_integer "$last_full" || ! rf_is_safe_integer "$last_diff" ||
         ! rf_is_safe_integer "$last_log" || ! rf_is_safe_integer "$last_offsite"; then
        echo "Invalid numeric backup schedule state; metrics use zero timestamps." >&2
        last_full=0; last_diff=0; last_log=0; last_offsite=0
      fi
    else
      echo "Rejected invalid backup schedule state while writing metrics." >&2
    fi
  fi

  local metrics_payload
  metrics_payload="# HELP retailflow_backup_job_status 1 if last backup job succeeded, 0 if failed
# TYPE retailflow_backup_job_status gauge
retailflow_backup_job_status{type=\"${mode_lower}\",database=\"${SQL_DB}\"} ${JOB_SUCCEEDED}
# HELP retailflow_backup_last_attempt_timestamp_seconds Unix timestamp of last backup attempt
# TYPE retailflow_backup_last_attempt_timestamp_seconds gauge
retailflow_backup_last_attempt_timestamp_seconds{type=\"${mode_lower}\",database=\"${SQL_DB}\"} ${end_epoch}
# HELP retailflow_backup_duration_seconds Duration of last backup job in seconds
# TYPE retailflow_backup_duration_seconds gauge
retailflow_backup_duration_seconds{type=\"${mode_lower}\",database=\"${SQL_DB}\"} ${duration}
# HELP retailflow_backup_size_bytes Size of last backup file in bytes
# TYPE retailflow_backup_size_bytes gauge
retailflow_backup_size_bytes{type=\"${mode_lower}\",database=\"${SQL_DB}\"} ${LAST_SIZE_BYTES}
# HELP retailflow_backup_last_full_success_timestamp_seconds Unix timestamp of last local FULL backup success
# TYPE retailflow_backup_last_full_success_timestamp_seconds gauge
retailflow_backup_last_full_success_timestamp_seconds{database=\"${SQL_DB}\"} ${last_full}
# HELP retailflow_backup_last_diff_success_timestamp_seconds Unix timestamp of last local DIFF backup success
# TYPE retailflow_backup_last_diff_success_timestamp_seconds gauge
retailflow_backup_last_diff_success_timestamp_seconds{database=\"${SQL_DB}\"} ${last_diff}
# HELP retailflow_backup_last_log_success_timestamp_seconds Unix timestamp of last local LOG backup success
# TYPE retailflow_backup_last_log_success_timestamp_seconds gauge
retailflow_backup_last_log_success_timestamp_seconds{database=\"${SQL_DB}\"} ${last_log}
# HELP retailflow_backup_offsite_upload_status 1 if last offsite upload succeeded, 0 if failed
# TYPE retailflow_backup_offsite_upload_status gauge
retailflow_backup_offsite_upload_status{database=\"${SQL_DB}\"} ${OFFSITE_LAST_STATUS}
# HELP retailflow_backup_offsite_last_success_timestamp_seconds Unix timestamp of last verified offsite upload
# TYPE retailflow_backup_offsite_last_success_timestamp_seconds gauge
retailflow_backup_offsite_last_success_timestamp_seconds{database=\"${SQL_DB}\"} ${last_offsite}
# HELP retailflow_backup_pending_offsite_count Count of locally verified backups pending offsite upload
# TYPE retailflow_backup_pending_offsite_count gauge
retailflow_backup_pending_offsite_count{database=\"${SQL_DB}\"} ${pending_count}
# HELP retailflow_backup_manifest_validation_status 1 if all backup manifests are structurally valid, 0 otherwise
# TYPE retailflow_backup_manifest_validation_status gauge
retailflow_backup_manifest_validation_status{database=\"${SQL_DB}\"} ${manifest_validation_status}"

  atomic_write "${METRICS_DIR}/backup_${mode_lower}.prom" "${metrics_payload}"
}

cleanup_and_metrics() {
  local exit_code=$?
  if [[ ${exit_code} -ne 0 ]]; then
    JOB_SUCCEEDED=0
    echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"ERROR\",\"event\":\"backup_job_failed\",\"mode\":\"${MODE}\",\"database\":\"${SQL_DB}\",\"exit_code\":${exit_code}}" >&2
  fi
  if [[ ${LOCK_ACQUIRED} -eq 1 ]]; then
    write_metrics || true
    rmdir "${LOCK_DIR}" 2>/dev/null || true
  fi
  exit "${exit_code}"
}
trap cleanup_and_metrics EXIT

if ! mkdir "${LOCK_DIR}" 2>/dev/null; then
  echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"WARN\",\"event\":\"backup_lock_busy\",\"mode\":\"${MODE}\"}" >&2
  exit 4
fi
LOCK_ACQUIRED=1

update_schedule_state() {
  local key="$1"
  local val="$2"
  local state_file="${STATE_DIR}/schedule_state.env"
  local tmp="${state_file}.tmp.$$"
  if [[ -f "${state_file}" ]]; then
    grep -v "^${key}=" "${state_file}" > "${tmp}" || true
  else
    : > "${tmp}"
  fi
  printf '%s=%s\n' "${key}" "${val}" >> "${tmp}"
  mv -f "${tmp}" "${state_file}"
}

update_manifest_field() {
  local mfile="$1"
  local key="$2"
  local val="$3"
  local tmp="${mfile}.tmp.$$"
  grep -v "^${key}=" "${mfile}" > "${tmp}" || true
  printf '%s=%s\n' "${key}" "${val}" >> "${tmp}"
  mv -f "${tmp}" "${mfile}"
}

retry_pending_offsite() {
  local now_epoch
  now_epoch="$(date -u +%s)"
  local any_failed=0 m
  for m in "${MANIFEST_DIR}"/*.manifest; do
    [[ -e "${m}" || -L "${m}" ]] || continue
    if [[ -L "${m}" || ! -f "${m}" ]]; then
      echo "Rejected symlink or non-regular backup manifest." >&2
      any_failed=1
      continue
    fi
    if ! rf_load_backup_manifest "${m}"; then
      echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"ERROR\",\"event\":\"offsite_manifest_rejected\"}" >&2
      any_failed=1
      continue
    fi

    local offsite_status="${RF_BACKUP_RECORD[offsite_status]:-}"
    local file_path="${RF_BACKUP_RECORD[file_path]:-}"
    local sha256="${RF_BACKUP_RECORD[sha256]:-}"
    local backup_type="${RF_BACKUP_RECORD[backup_type]:-}"
    local retry_count="${RF_BACKUP_RECORD[retry_count]:-0}"
    local next_retry_epoch="${RF_BACKUP_RECORD[next_retry_epoch]:-0}"
    local resolved_file_path=""
    [[ "$offsite_status" == "pending" ]] || continue

    if ! rf_is_safe_integer "$next_retry_epoch" || ! rf_is_safe_integer "$retry_count"; then
      echo "Rejected invalid retry metadata in backup manifest." >&2
      any_failed=1
      continue
    fi
    if (( now_epoch < next_retry_epoch )); then continue; fi

    if ! resolved_file_path="$(rf_resolve_backup_file "${BACKUP_DIR}" "$file_path" "$backup_type")"; then
      echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"ERROR\",\"event\":\"offsite_backup_path_rejected\"}" >&2
      any_failed=1
      continue
    fi
    if [[ ! "$sha256" =~ ^[[:xdigit:]]{64}$ ]]; then
      echo "Rejected invalid SHA-256 value in backup manifest." >&2
      any_failed=1
      continue
    fi

    local actual_sha
    actual_sha="$(sha256sum "$resolved_file_path" | awk '{print $1}')"
    if [[ "$actual_sha" != "$sha256" ]]; then
      echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"ERROR\",\"event\":\"offsite_checksum_mismatch\",\"manifest\":\"${m}\"}" >&2
      update_manifest_field "${m}" "last_failure_category" "checksum_mismatch"
      any_failed=1
      continue
    fi

    if [[ -z "${BACKUP_OFFSITE_COMMAND}" ]]; then
      if [[ "${REQUIRE_OFFSITE_BACKUP}" == "true" ]]; then
        echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"ERROR\",\"event\":\"offsite_command_missing\"}" >&2
        OFFSITE_LAST_STATUS=0
        return 3
      fi
      update_manifest_field "${m}" "offsite_status" "not_required"
      continue
    fi

    export BACKUP_FILE_PATH="$resolved_file_path"
    export BACKUP_TYPE="$backup_type"
    export BACKUP_SHA256="$sha256"
    if bash -c "${BACKUP_OFFSITE_COMMAND}"; then
      update_manifest_field "${m}" "offsite_status" "verified"
      update_manifest_field "${m}" "last_failure_category" "none"
      update_schedule_state "LAST_OFFSITE_SUCCESS_EPOCH" "$(date -u +%s)"
      OFFSITE_LAST_STATUS=1
      echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"offsite_upload_verified\",\"file\":\"$resolved_file_path\"}"
    else
      local next_retry_count=$((retry_count + 1))
      local exp=$((1 << (next_retry_count > 6 ? 6 : next_retry_count)))
      local backoff=$((RETRY_BASE_SECONDS * exp))
      if (( backoff > MAX_RETRY_BACKOFF_SECONDS )); then backoff="${MAX_RETRY_BACKOFF_SECONDS}"; fi
      local jitter=$((RETRY_BASE_SECONDS > 0 ? RANDOM % 30 : 0))
      local next_ts=$((now_epoch + backoff + jitter))
      update_manifest_field "${m}" "retry_count" "$next_retry_count"
      update_manifest_field "${m}" "next_retry_epoch" "$next_ts"
      update_manifest_field "${m}" "last_failure_category" "upload_failed"
      OFFSITE_LAST_STATUS=0
      any_failed=1
      echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"WARN\",\"event\":\"offsite_upload_failed_scheduled_retry\",\"file\":\"$resolved_file_path\",\"retry_count\":$next_retry_count,\"next_retry_epoch\":$next_ts}" >&2
    fi
  done
  if [[ ${any_failed} -ne 0 ]]; then return 3; fi
  return 0
}

if [[ "${MODE}" == "RETRY_OFFSITE" ]]; then
  retry_pending_offsite
  JOB_SUCCEEDED=1
  exit 0
fi

if [[ -z "${SQL_PASS}" ]]; then
  echo "ERROR: SQL_BACKUP_PASSWORD must be set." >&2
  exit 2
fi

# M0-R17: Strict identifier validation before any T-SQL construction.
if [[ ! "${SQL_DB}" =~ ^[A-Za-z][A-Za-z0-9_]{0,127}$ ]]; then
  echo "ERROR: SQL_DB contains invalid identifier characters." >&2
  exit 2
fi
if [[ -n "${BACKUP_CERT_NAME}" && ! "${BACKUP_CERT_NAME}" =~ ^[A-Za-z][A-Za-z0-9_]{0,127}$ ]]; then
  echo "ERROR: BACKUP_CERT_NAME contains invalid identifier characters." >&2
  exit 2
fi

case "$(echo "${SQL_TRUST_CERT}" | tr '[:upper:]' '[:lower:]')" in
  true|1|yes|on)
    echo "ERROR: SQL_TRUST_CERT=${SQL_TRUST_CERT} (-C certificate validation bypass) is forbidden. Configure a trusted SQL CA bundle instead." >&2
    exit 2
    ;;
esac
ENCRYPT_FLAG="-Nm"

ENCRYPTION_CLAUSE=""
if [[ -n "${BACKUP_CERT_NAME}" ]]; then
  ENCRYPTION_CLAUSE=", ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = [${BACKUP_CERT_NAME}])"
elif [[ "${REQUIRE_BACKUP_ENCRYPTION}" == "true" ]]; then
  echo "ERROR: REQUIRE_BACKUP_ENCRYPTION=true but BACKUP_CERT_NAME is not set." >&2
  exit 2
fi

# Disk safety gate for FULL/DIFF when pending offsite uploads accumulate (never block LOG chain)
if PENDING_NOW="$(count_pending_offsite)"; then
  MANIFEST_VALIDATION_STATUS=1
else
  MANIFEST_VALIDATION_STATUS=0
fi
if [[ "${MODE}" != "LOG" && "${MANIFEST_VALIDATION_STATUS}" -ne 1 ]]; then
  echo "ERROR: Backup manifest validation failed; refusing new ${MODE} backup." >&2
  exit 6
fi
if [[ "${MODE}" != "LOG" ]] && (( PENDING_NOW >= MAX_PENDING_OFFSITE )); then
  echo "ERROR: Pending offsite uploads (${PENDING_NOW}) reached safety threshold (${MAX_PENDING_OFFSITE}); refusing new ${MODE} backup." >&2
  exit 5
fi

case "${MODE}" in
  FULL)
    OUT_FILE="${BACKUP_DIR}/full/${SQL_DB}_FULL_${TIMESTAMP_UTC}.bak"
    TSQL="BACKUP DATABASE [${SQL_DB}] TO DISK = N'${OUT_FILE}' WITH CHECKSUM, COMPRESSION, INIT${ENCRYPTION_CLAUSE};"
    STATE_KEY="LAST_FULL_EPOCH"
    ;;
  DIFF)
    OUT_FILE="${BACKUP_DIR}/diff/${SQL_DB}_DIFF_${TIMESTAMP_UTC}.bak"
    TSQL="BACKUP DATABASE [${SQL_DB}] TO DISK = N'${OUT_FILE}' WITH DIFFERENTIAL, CHECKSUM, COMPRESSION, INIT${ENCRYPTION_CLAUSE};"
    STATE_KEY="LAST_DIFF_EPOCH"
    ;;
  LOG)
    OUT_FILE="${BACKUP_DIR}/log/${SQL_DB}_LOG_${TIMESTAMP_UTC}.trn"
    TSQL="BACKUP LOG [${SQL_DB}] TO DISK = N'${OUT_FILE}' WITH CHECKSUM, COMPRESSION, INIT${ENCRYPTION_CLAUSE};"
    STATE_KEY="LAST_LOG_EPOCH"
    ;;
  *)
    echo "ERROR: Unsupported mode '${MODE}'. Expected FULL, DIFF, LOG, or RETRY_OFFSITE." >&2
    exit 2
    ;;
esac

# M0-R17: Reject SQL literal quote or control characters in OUT_FILE.
if [[ "${OUT_FILE}" == *"'"* || "${OUT_FILE}" == *$'\n'* || "${OUT_FILE}" == *$'\r'* ]]; then
  echo "ERROR: OUT_FILE contains forbidden SQL literal or control characters." >&2
  exit 2
fi

SQLCMDPASSWORD="${SQL_PASS}" "${SQLCMD_BIN}" -S "${SQL_HOST},${SQL_PORT}" -U "${SQL_USER}" -d master -b "${ENCRYPT_FLAG}" -Q "${TSQL}"
SQLCMDPASSWORD="${SQL_PASS}" "${SQLCMD_BIN}" -S "${SQL_HOST},${SQL_PORT}" -U "${SQL_USER}" -d master -b "${ENCRYPT_FLAG}" -Q "RESTORE VERIFYONLY FROM DISK = N'${OUT_FILE}' WITH CHECKSUM;"

# M0-R16: Do not suppress msdb LSN query failures or silently default LSNs to zero.
if ! HEADER_LINE="$(SQLCMDPASSWORD="${SQL_PASS}" "${SQLCMD_BIN}" -S "${SQL_HOST},${SQL_PORT}" -U "${SQL_USER}" -d msdb -b "${ENCRYPT_FLAG}" -h -1 -W -s "|" -Q "SET NOCOUNT ON; SELECT TOP (1) [type], CAST([first_lsn] AS VARCHAR(40)), CAST([last_lsn] AS VARCHAR(40)), CAST([checkpoint_lsn] AS VARCHAR(40)), CAST([database_backup_lsn] AS VARCHAR(40)) FROM dbo.backupset WHERE [database_name] = N'${SQL_DB}' ORDER BY [backup_set_id] DESC;" | head -n 1)"; then
  echo "ERROR: Failed to query msdb.dbo.backupset LSN metadata for ${SQL_DB}." >&2
  exit 7
fi
if [[ -z "${HEADER_LINE}" ]]; then
  echo "ERROR: msdb.dbo.backupset returned no backup header metadata for ${SQL_DB}." >&2
  exit 7
fi
IFS='|' read -r H_BTYPE H_FIRST_LSN H_LAST_LSN H_CKPT_LSN H_BASE_LSN _ <<< "${HEADER_LINE}"

LAST_SIZE_BYTES=0
SHA256_VAL=""
if [[ -f "${OUT_FILE}" ]]; then
  LAST_SIZE_BYTES="$(wc -c < "${OUT_FILE}" | tr -d ' ')"
  SHA256_VAL="$(sha256sum "${OUT_FILE}" | awk '{print $1}')"
fi

BACKUP_ID="${SQL_DB}_${MODE}_${TIMESTAMP_UTC}"
INITIAL_OFFSITE="not_required"
if [[ "${REQUIRE_OFFSITE_BACKUP}" == "true" || -n "${BACKUP_OFFSITE_COMMAND}" ]]; then
  INITIAL_OFFSITE="pending"
fi

MANIFEST_CONTENT="backup_id=${BACKUP_ID}
database=${SQL_DB}
backup_type=${MODE}
file_path=${OUT_FILE}
size_bytes=${LAST_SIZE_BYTES}
sha256=${SHA256_VAL}
created_utc=${TIMESTAMP_UTC}
completed_epoch=$(date -u +%s)
first_lsn=${H_FIRST_LSN:-0}
last_lsn=${H_LAST_LSN:-0}
checkpoint_lsn=${H_CKPT_LSN:-0}
database_backup_lsn=${H_BASE_LSN:-0}
encryption_cert=${BACKUP_CERT_NAME:-none}
local_verified=true
offsite_status=${INITIAL_OFFSITE}
retry_count=0
next_retry_epoch=0
last_failure_category=none"

atomic_write "${MANIFEST_DIR}/${BACKUP_ID}.manifest" "${MANIFEST_CONTENT}"
update_schedule_state "${STATE_KEY}" "$(date -u +%s)"
echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"local_backup_verified\",\"type\":\"${MODE}\",\"file\":\"${OUT_FILE}\",\"size_bytes\":${LAST_SIZE_BYTES}}"

retry_pending_offsite
JOB_SUCCEEDED=1
