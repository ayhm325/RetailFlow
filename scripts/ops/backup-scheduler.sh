#!/usr/bin/env bash
set -euo pipefail

# RetailFlow SQL Server Backup Scheduler Sidecar (Finding 03 / GAP-011)
# Default cadence:
#   - Full backup: every 24h (configurable via BACKUP_FULL_INTERVAL_SECONDS)
#   - Differential backup: every 6h (BACKUP_DIFF_INTERVAL_SECONDS)
#   - Transaction Log backup: every 15m (BACKUP_LOG_INTERVAL_SECONDS)

FULL_INTERVAL="${BACKUP_FULL_INTERVAL_SECONDS:-86400}"
DIFF_INTERVAL="${BACKUP_DIFF_INTERVAL_SECONDS:-21600}"
LOG_INTERVAL="${BACKUP_LOG_INTERVAL_SECONDS:-900}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

last_full=0
last_diff=0
last_log=0

echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"backup_scheduler_started\",\"full_interval_s\":${FULL_INTERVAL},\"diff_interval_s\":${DIFF_INTERVAL},\"log_interval_s\":${LOG_INTERVAL}}"

while true; do
  now="$(date -u +%s)"

  if (( now - last_full >= FULL_INTERVAL )); then
    if "${SCRIPT_DIR}/backup-sql.sh" FULL; then
      last_full="${now}"
      last_diff="${now}"
    fi
  elif (( now - last_diff >= DIFF_INTERVAL )); then
    if "${SCRIPT_DIR}/backup-sql.sh" DIFF; then
      last_diff="${now}"
    fi
  fi

  if (( now - last_log >= LOG_INTERVAL )); then
    if "${SCRIPT_DIR}/backup-sql.sh" LOG; then
      last_log="${now}"
    fi
  fi

  sleep 60
done
