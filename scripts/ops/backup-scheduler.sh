#!/usr/bin/env bash
set -euo pipefail

# RetailFlow Durable SQL Server Backup Scheduler Sidecar (WS-02)
# Persists schedule timestamps in ${BACKUP_DIR}/state/schedule_state.env across restarts,
# retries pending offsite uploads without creating duplicate backups, and keeps LOG chain running.

FULL_INTERVAL="${BACKUP_FULL_INTERVAL_SECONDS:-86400}"
DIFF_INTERVAL="${BACKUP_DIFF_INTERVAL_SECONDS:-21600}"
LOG_INTERVAL="${BACKUP_LOG_INTERVAL_SECONDS:-900}"
BACKUP_DIR="${BACKUP_DIR:-/var/opt/mssql/backup}"
STATE_FILE="${BACKUP_DIR}/state/schedule_state.env"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "${SCRIPT_DIR}/backup-state-lib.sh"

echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"backup_scheduler_started\",\"full_interval_s\":${FULL_INTERVAL},\"diff_interval_s\":${DIFF_INTERVAL},\"log_interval_s\":${LOG_INTERVAL}}"

while true; do
  now="$(date -u +%s)"
  last_full=0
  last_diff=0
  last_log=0

  if [[ -f "${STATE_FILE}" ]]; then
    if rf_load_backup_schedule_state "${STATE_FILE}"; then
      last_full="${RF_BACKUP_RECORD[LAST_FULL_EPOCH]:-0}"
      last_diff="${RF_BACKUP_RECORD[LAST_DIFF_EPOCH]:-0}"
      last_log="${RF_BACKUP_RECORD[LAST_LOG_EPOCH]:-0}"
      if ! rf_is_safe_integer "$last_full" || ! rf_is_safe_integer "$last_diff" || ! rf_is_safe_integer "$last_log"; then
        echo "ERROR: Invalid numeric scheduler state; schedule timestamps reset to zero." >&2
        last_full=0; last_diff=0; last_log=0
      fi
    else
      echo "ERROR: Invalid scheduler state; schedule timestamps reset to zero." >&2
    fi
  fi

  # Always retry any pending offsite uploads first without duplicating backups
  "${SCRIPT_DIR}/backup-sql.sh" RETRY_OFFSITE || true

  if (( now - last_full >= FULL_INTERVAL )); then
    "${SCRIPT_DIR}/backup-sql.sh" FULL || true
    "${SCRIPT_DIR}/retention-sql.sh" || true
  elif (( now - last_diff >= DIFF_INTERVAL )); then
    "${SCRIPT_DIR}/backup-sql.sh" DIFF || true
  fi

  if (( now - last_log >= LOG_INTERVAL )); then
    "${SCRIPT_DIR}/backup-sql.sh" LOG || true
  fi

  sleep 60
done
