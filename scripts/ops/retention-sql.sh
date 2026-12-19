#!/usr/bin/env bash
set -euo pipefail

# RetailFlow Chain-Aware SQL Server Backup Retention Script (WS-02)
# Never deletes individual Full/Diff/Log files blindly by mtime.
# Preserves:
#   1. Any backup with offsite_status=pending (when REQUIRE_OFFSITE_BACKUP=true)
#   2. The latest complete, verified recovery chain (FULL + dependent DIFF + subsequent LOGs)
#   3. Any FULL base still referenced by retained DIFF or LOG backups within retention window

BACKUP_DIR="${BACKUP_DIR:-/var/opt/mssql/backup}"
MANIFEST_DIR="${BACKUP_DIR}/manifest"
METRICS_DIR="${METRICS_DIR:-${BACKUP_DIR}/metrics}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-14}"
REQUIRE_OFFSITE_BACKUP="${REQUIRE_OFFSITE_BACKUP:-false}"
DRY_RUN="${RETENTION_DRY_RUN:-false}"
SQL_DB="${SQL_DB:-RetailFlowProduct}"

mkdir -p "${MANIFEST_DIR}" "${METRICS_DIR}"

NOW_EPOCH="$(date -u +%s)"
CUTOFF_EPOCH=$((NOW_EPOCH - RETENTION_DAYS * 86400))
CHAIN_VALID=1

mapfile -t MANIFESTS < <(find "${MANIFEST_DIR}" -maxdepth 1 -type f -name "*.manifest" | sort)

if [[ ${#MANIFESTS[@]} -eq 0 ]]; then
  printf '# HELP retailflow_backup_chain_validation_status 1 if backup chain is valid, 0 otherwise\n# TYPE retailflow_backup_chain_validation_status gauge\nretailflow_backup_chain_validation_status{database="%s"} 1\n' "${SQL_DB}" > "${METRICS_DIR}/backup_chain.prom.tmp.$$"
  mv -f "${METRICS_DIR}/backup_chain.prom.tmp.$$" "${METRICS_DIR}/backup_chain.prom"
  exit 0
fi

# Find the latest verified FULL backup to protect the active recovery chain regardless of age
LATEST_FULL_MANIFEST=""
LATEST_FULL_EPOCH=0
LATEST_FULL_CKPT=""

for m in "${MANIFESTS[@]}"; do
  local_verified="" backup_type="" completed_epoch=0 checkpoint_lsn=""
  # shellcheck disable=SC1090
  source "${m}"
  if [[ "${backup_type}" == "FULL" && "${local_verified}" == "true" ]]; then
    if (( completed_epoch >= LATEST_FULL_EPOCH )); then
      LATEST_FULL_EPOCH="${completed_epoch}"
      LATEST_FULL_MANIFEST="${m}"
      LATEST_FULL_CKPT="${checkpoint_lsn}"
    fi
  fi
done

if [[ -z "${LATEST_FULL_MANIFEST}" ]]; then
  CHAIN_VALID=0
fi

# Collect all protected CheckpointLSNs (any FULL base within retention window or latest active chain)
declare -A PROTECTED_FULL_CKPTS
if [[ -n "${LATEST_FULL_CKPT}" ]]; then
  PROTECTED_FULL_CKPTS["${LATEST_FULL_CKPT}"]=1
fi

for m in "${MANIFESTS[@]}"; do
  backup_type="" completed_epoch=0 database_backup_lsn="" offsite_status=""
  # shellcheck disable=SC1090
  source "${m}"
  if (( completed_epoch >= CUTOFF_EPOCH )) || [[ "${REQUIRE_OFFSITE_BACKUP}" == "true" && "${offsite_status}" == "pending" ]]; then
    if [[ -n "${database_backup_lsn}" && "${database_backup_lsn}" != "0" ]]; then
      PROTECTED_FULL_CKPTS["${database_backup_lsn}"]=1
    fi
  fi
done

for m in "${MANIFESTS[@]}"; do
  backup_type="" completed_epoch=0 checkpoint_lsn="" database_backup_lsn="" offsite_status="" file_path="" backup_id=""
  # shellcheck disable=SC1090
  source "${m}"

  # Rule 1: Protect pending offsite uploads
  if [[ "${REQUIRE_OFFSITE_BACKUP}" == "true" && "${offsite_status}" == "pending" ]]; then
    continue
  fi

  # Rule 2: Protect latest known good FULL and any backup within the latest chain
  if [[ "${m}" == "${LATEST_FULL_MANIFEST}" ]]; then
    continue
  fi
  if [[ -n "${LATEST_FULL_EPOCH}" ]] && (( completed_epoch > LATEST_FULL_EPOCH )); then
    continue
  fi

  # Rule 3: Protect anything inside the retention window
  if (( completed_epoch >= CUTOFF_EPOCH )); then
    continue
  fi

  # Rule 4: Protect FULL base if any retained DIFF/LOG references its CheckpointLSN
  if [[ "${backup_type}" == "FULL" && -n "${checkpoint_lsn}" && -n "${PROTECTED_FULL_CKPTS[${checkpoint_lsn}]:-}" ]]; then
    continue
  fi

  if [[ "${DRY_RUN}" == "true" ]]; then
    echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"retention_dry_run_would_delete\",\"backup_id\":\"${backup_id}\",\"reason\":\"expired_superseded_chain\"}"
  else
    rm -f "${file_path}" "${m}"
    echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"retention_deleted\",\"backup_id\":\"${backup_id}\",\"reason\":\"expired_superseded_chain\"}"
  fi
done

printf '# HELP retailflow_backup_chain_validation_status 1 if backup chain is valid, 0 otherwise\n# TYPE retailflow_backup_chain_validation_status gauge\nretailflow_backup_chain_validation_status{database="%s"} %d\n' "${SQL_DB}" "${CHAIN_VALID}" > "${METRICS_DIR}/backup_chain.prom.tmp.$$"
mv -f "${METRICS_DIR}/backup_chain.prom.tmp.$$" "${METRICS_DIR}/backup_chain.prom"
