#!/usr/bin/env bash
set -euo pipefail
# Backup manifests are untrusted data; parse them with the fixed helper, never source them.
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "${SCRIPT_DIR}/backup-state-lib.sh"

BACKUP_DIR="${BACKUP_DIR:-/var/opt/mssql/backup}"
METRICS_DIR="${METRICS_DIR:-${BACKUP_DIR}/metrics}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-14}"
LOG_RETENTION_DAYS="${BACKUP_LOG_RETENTION_DAYS:-${RETENTION_DAYS}}"
REQUIRE_OFFSITE_BACKUP="${REQUIRE_OFFSITE_BACKUP:-false}"
DRY_RUN="${RETENTION_DRY_RUN:-false}"
SQL_DB="${SQL_DB:-RetailFlowProduct}"

if ! rf_is_safe_integer "$RETENTION_DAYS" || (( RETENTION_DAYS < 1 )); then
  echo "ERROR: BACKUP_RETENTION_DAYS must be a positive canonical integer." >&2
  exit 1
fi
if ! rf_is_safe_integer "$LOG_RETENTION_DAYS" || (( LOG_RETENTION_DAYS < 1 )); then
  echo "ERROR: BACKUP_LOG_RETENTION_DAYS must be a positive canonical integer." >&2
  exit 1
fi

mkdir -p "${BACKUP_DIR}/manifest" "${BACKUP_DIR}/locks" "${METRICS_DIR}"
BACKUP_DIR="$(realpath -e -- "${BACKUP_DIR}")"
MANIFEST_DIR="${BACKUP_DIR}/manifest"
LOCK_DIR="${BACKUP_DIR}/locks/backup.lock"
METRICS_DIR="$(realpath -e -- "${METRICS_DIR}")"
if [[ ! -d "${BACKUP_DIR}/locks" || -L "${BACKUP_DIR}/locks" ]]; then
  echo "ERROR: Backup locks directory must be a real directory." >&2
  exit 1
fi

LOCK_ACQUIRED=0
cleanup_retention_lock() {
  local exit_code=$?
  if [[ "$LOCK_ACQUIRED" -eq 1 ]]; then
    rmdir "${LOCK_DIR}" 2>/dev/null || true
  fi
  return "$exit_code"
}
trap cleanup_retention_lock EXIT

if ! mkdir "${LOCK_DIR}" 2>/dev/null; then
  echo "Backup operation lock is already held; retention will not run concurrently." >&2
  exit 4
fi
LOCK_ACQUIRED=1
if [[ ! -d "$MANIFEST_DIR" || -L "$MANIFEST_DIR" ]]; then
  echo "ERROR: Manifest directory must be a real directory, not a symlink." >&2
  exit 1
fi

NOW_EPOCH="$(date -u +%s)"
CUTOFF_EPOCH=$((NOW_EPOCH - RETENTION_DAYS * 86400))
LOG_CUTOFF_EPOCH=$((NOW_EPOCH - LOG_RETENTION_DAYS * 86400))
CHAIN_VALID=1

write_chain_metric() {
  local status="$1"
  local tmp="${METRICS_DIR}/backup_chain.prom.tmp.$$"
  printf '# HELP retailflow_backup_chain_validation_status 1 if backup chain is valid, 0 otherwise\n# TYPE retailflow_backup_chain_validation_status gauge\nretailflow_backup_chain_validation_status{database="%s"} %d\n' "$SQL_DB" "$status" > "$tmp"
  mv -f -- "$tmp" "${METRICS_DIR}/backup_chain.prom"
}

if find "$MANIFEST_DIR" -maxdepth 1 -type l -name '*.manifest' -print -quit | grep -q .; then
  echo "ERROR: Symlink manifest detected; retention deletion is blocked." >&2
  write_chain_metric 0
  exit 1
fi
mapfile -t MANIFESTS < <(find "$MANIFEST_DIR" -maxdepth 1 -type f -name '*.manifest' | sort)
if [[ ${#MANIFESTS[@]} -eq 0 ]]; then
  write_chain_metric 1
  exit 0
fi

declare -a BACKUP_IDS=() BACKUP_TYPES=() COMPLETED_EPOCHS=() CHECKPOINT_LSNS=()
declare -a FIRST_LSNS=() LAST_LSNS=() DATABASE_BACKUP_LSNS=() OFFSITE_STATUSES=() BACKUP_FILES=()

normalize_lsn() {
  local v="$1"
  v="${v#"${v%%[!0]*}"}"
  echo "${v:-0}"
}

lsn_le() {
  local a b
  a="$(normalize_lsn "$1")"
  b="$(normalize_lsn "$2")"
  if (( ${#a} < ${#b} )); then return 0; fi
  if (( ${#a} > ${#b} )); then return 1; fi
  [[ "$a" < "$b" || "$a" == "$b" ]]
}

# Validate every record and path before the first deletion (fail closed).
for m in "${MANIFESTS[@]}"; do
  if ! rf_load_backup_manifest "$m"; then
    echo "ERROR: Invalid backup manifest; retention deletion is blocked." >&2
    CHAIN_VALID=0
    break
  fi
  backup_id="${RF_BACKUP_RECORD[backup_id]:-}"
  backup_type="${RF_BACKUP_RECORD[backup_type]:-}"
  completed_epoch="${RF_BACKUP_RECORD[completed_epoch]:-}"
  checkpoint_lsn="${RF_BACKUP_RECORD[checkpoint_lsn]:-0}"
  first_lsn="${RF_BACKUP_RECORD[first_lsn]:-0}"
  last_lsn="${RF_BACKUP_RECORD[last_lsn]:-0}"
  database_backup_lsn="${RF_BACKUP_RECORD[database_backup_lsn]:-0}"
  offsite_status="${RF_BACKUP_RECORD[offsite_status]:-}"
  file_path="${RF_BACKUP_RECORD[file_path]:-}"
  local_verified="${RF_BACKUP_RECORD[local_verified]:-}"

  if [[ ! "$backup_id" =~ ^[A-Za-z0-9._-]{1,128}$ ]] ||
     ! rf_is_safe_integer "$completed_epoch" ||
     [[ ! "$checkpoint_lsn" =~ ^[0-9]{1,40}$ ]] ||
     [[ ! "$first_lsn" =~ ^[0-9]{1,40}$ ]] ||
     [[ ! "$last_lsn" =~ ^[0-9]{1,40}$ ]] ||
     [[ ! "$database_backup_lsn" =~ ^[0-9]{1,40}$ ]] ||
     [[ "$backup_type" != "FULL" && "$backup_type" != "DIFF" && "$backup_type" != "LOG" ]] ||
     [[ "$offsite_status" != "pending" && "$offsite_status" != "verified" && "$offsite_status" != "not_required" ]] ||
     [[ "$local_verified" != "true" ]]; then
    echo "ERROR: Invalid backup manifest metadata; retention deletion is blocked." >&2
    CHAIN_VALID=0
    break
  fi
  if ! resolved_file="$(rf_resolve_backup_file "$BACKUP_DIR" "$file_path" "$backup_type")"; then
    echo "ERROR: Backup manifest path is outside managed backup directories; retention deletion is blocked." >&2
    CHAIN_VALID=0
    break
  fi

  BACKUP_IDS+=("$backup_id")
  BACKUP_TYPES+=("$backup_type")
  COMPLETED_EPOCHS+=("$completed_epoch")
  CHECKPOINT_LSNS+=("$(normalize_lsn "$checkpoint_lsn")")
  FIRST_LSNS+=("$(normalize_lsn "$first_lsn")")
  LAST_LSNS+=("$(normalize_lsn "$last_lsn")")
  DATABASE_BACKUP_LSNS+=("$(normalize_lsn "$database_backup_lsn")")
  OFFSITE_STATUSES+=("$offsite_status")
  BACKUP_FILES+=("$resolved_file")
done

if [[ "$CHAIN_VALID" -ne 1 ]]; then write_chain_metric 0; exit 1; fi

LATEST_FULL_INDEX=-1
LATEST_FULL_EPOCH=0
LATEST_FULL_CKPT=""
for i in "${!MANIFESTS[@]}"; do
  if [[ "${BACKUP_TYPES[$i]}" == "FULL" ]] && (( COMPLETED_EPOCHS[$i] >= LATEST_FULL_EPOCH )); then
    LATEST_FULL_EPOCH="${COMPLETED_EPOCHS[$i]}"
    LATEST_FULL_INDEX="$i"
    LATEST_FULL_CKPT="${CHECKPOINT_LSNS[$i]}"
  fi
done
if [[ "$LATEST_FULL_INDEX" -lt 0 ]]; then CHAIN_VALID=0; fi
if [[ "$CHAIN_VALID" -ne 1 ]]; then write_chain_metric 0; exit 1; fi

LATEST_FULL_LAST_LSN="${LAST_LSNS[$LATEST_FULL_INDEX]}"

# Verify active LOG chain integrity: forward LSN bounds (first_lsn <= last_lsn) and
# reachability from LATEST_FULL so gaps, reversed ranges, and disconnected cycles fail closed.
declare -a ACTIVE_LOG_REACHABLE=()
for i in "${!MANIFESTS[@]}"; do
  ACTIVE_LOG_REACHABLE[$i]=0
  if [[ "${BACKUP_TYPES[$i]}" == "LOG" ]] &&
     (( COMPLETED_EPOCHS[$i] >= LATEST_FULL_EPOCH )) &&
     [[ "${FIRST_LSNS[$i]}" != "0" && "${LAST_LSNS[$i]}" != "0" ]]; then
    f_lsn="${FIRST_LSNS[$i]}"
    l_lsn="${LAST_LSNS[$i]}"
    if ! lsn_le "$f_lsn" "$l_lsn"; then
      echo "ERROR: Reversed LOG LSN range detected at ${BACKUP_IDS[$i]} (first_lsn=${f_lsn} > last_lsn=${l_lsn}); retention deletion is blocked." >&2
      CHAIN_VALID=0
      break
    fi
    if [[ "${DATABASE_BACKUP_LSNS[$i]}" == "$LATEST_FULL_CKPT" ]]; then
      if [[ "$LATEST_FULL_LAST_LSN" == "0" ]] ||
         ( lsn_le "$f_lsn" "$LATEST_FULL_LAST_LSN" && lsn_le "$LATEST_FULL_LAST_LSN" "$l_lsn" ); then
        ACTIVE_LOG_REACHABLE[$i]=1
      fi
    fi
  fi
done
if [[ "$CHAIN_VALID" -ne 1 ]]; then write_chain_metric 0; exit 1; fi

reach_changed=1
while [[ "$reach_changed" -eq 1 ]]; do
  reach_changed=0
  for i in "${!MANIFESTS[@]}"; do
    [[ "${BACKUP_TYPES[$i]}" == "LOG" ]] || continue
    (( COMPLETED_EPOCHS[$i] >= LATEST_FULL_EPOCH )) || continue
    [[ "${FIRST_LSNS[$i]}" != "0" && "${LAST_LSNS[$i]}" != "0" ]] || continue
    [[ "${ACTIVE_LOG_REACHABLE[$i]}" -eq 0 ]] || continue
    f_lsn="${FIRST_LSNS[$i]}"
    for j in "${!MANIFESTS[@]}"; do
      if [[ "$j" -ne "$i" && "${ACTIVE_LOG_REACHABLE[$j]}" -eq 1 && "${LAST_LSNS[$j]}" == "$f_lsn" ]] &&
         (( COMPLETED_EPOCHS[$j] <= COMPLETED_EPOCHS[$i] )); then
        ACTIVE_LOG_REACHABLE[$i]=1
        reach_changed=1
        break
      fi
    done
  done
done

for i in "${!MANIFESTS[@]}"; do
  if [[ "${BACKUP_TYPES[$i]}" == "LOG" ]] &&
     (( COMPLETED_EPOCHS[$i] >= LATEST_FULL_EPOCH )) &&
     [[ "${FIRST_LSNS[$i]}" != "0" && "${LAST_LSNS[$i]}" != "0" ]] &&
     [[ "${ACTIVE_LOG_REACHABLE[$i]}" -eq 0 ]]; then
    echo "ERROR: Active LOG recovery chain gap or disconnected cycle detected at ${BACKUP_IDS[$i]} (first_lsn=${FIRST_LSNS[$i]}); retention deletion is blocked." >&2
    CHAIN_VALID=0
    break
  fi
done
if [[ "$CHAIN_VALID" -ne 1 ]]; then write_chain_metric 0; exit 1; fi

# Seed protected set: pending offsite, latest FULL, active chain, and items inside their retention window.
declare -a PROTECTED=()
for i in "${!MANIFESTS[@]}"; do
  PROTECTED[$i]=0
  item_cutoff="$CUTOFF_EPOCH"
  if [[ "${BACKUP_TYPES[$i]}" == "LOG" ]]; then
    item_cutoff="$LOG_CUTOFF_EPOCH"
  fi
  if [[ "$REQUIRE_OFFSITE_BACKUP" == "true" && "${OFFSITE_STATUSES[$i]}" == "pending" ]]; then
    PROTECTED[$i]=1
  elif [[ "$i" == "$LATEST_FULL_INDEX" ]]; then
    PROTECTED[$i]=1
  elif (( COMPLETED_EPOCHS[$i] > LATEST_FULL_EPOCH )); then
    PROTECTED[$i]=1
  elif [[ "${BACKUP_TYPES[$i]}" == "LOG" ]] && (( COMPLETED_EPOCHS[$i] >= LATEST_FULL_EPOCH )); then
    PROTECTED[$i]=1
  elif (( COMPLETED_EPOCHS[$i] >= item_cutoff )); then
    PROTECTED[$i]=1
  fi
done

# Transitively protect FULL bases and predecessor LOG backups required by any protected backup.
changed=1
while [[ "$changed" -eq 1 ]]; do
  changed=0
  for i in "${!MANIFESTS[@]}"; do
    [[ "${PROTECTED[$i]}" -eq 1 ]] || continue
    base_lsn="${DATABASE_BACKUP_LSNS[$i]}"
    if [[ "$base_lsn" != "0" ]]; then
      for j in "${!MANIFESTS[@]}"; do
        if [[ "${PROTECTED[$j]}" -eq 0 && "${BACKUP_TYPES[$j]}" == "FULL" && "${CHECKPOINT_LSNS[$j]}" == "$base_lsn" ]]; then
          PROTECTED[$j]=1
          changed=1
        fi
      done
    fi
    if [[ "${BACKUP_TYPES[$i]}" == "LOG" ]]; then
      f_lsn="${FIRST_LSNS[$i]}"
      if [[ "$f_lsn" != "0" ]]; then
        for j in "${!MANIFESTS[@]}"; do
          if [[ "$j" -ne "$i" && "${PROTECTED[$j]}" -eq 0 && "${BACKUP_TYPES[$j]}" == "LOG" && "${LAST_LSNS[$j]}" == "$f_lsn" ]]; then
            PROTECTED[$j]=1
            changed=1
          fi
        done
      elif [[ "$base_lsn" != "0" ]]; then
        # Conservative fallback when legacy manifests omit first_lsn/last_lsn.
        for j in "${!MANIFESTS[@]}"; do
          if [[ "$j" -ne "$i" && "${PROTECTED[$j]}" -eq 0 && "${BACKUP_TYPES[$j]}" == "LOG" &&
                "${DATABASE_BACKUP_LSNS[$j]}" == "$base_lsn" &&
                "${FIRST_LSNS[$j]}" == "0" && "${LAST_LSNS[$j]}" == "0" ]] &&
             (( COMPLETED_EPOCHS[$j] <= COMPLETED_EPOCHS[$i] )); then
            PROTECTED[$j]=1
            changed=1
          fi
        done
      fi
    fi
  done
done

for i in "${!MANIFESTS[@]}"; do
  manifest_path="${MANIFESTS[$i]}"
  backup_file="${BACKUP_FILES[$i]}"
  backup_id="${BACKUP_IDS[$i]}"

  if [[ "${PROTECTED[$i]}" -eq 1 ]]; then continue; fi

  if [[ "$DRY_RUN" == "true" ]]; then
    echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"retention_dry_run_would_delete\",\"backup_id\":\"$backup_id\",\"reason\":\"expired_superseded_chain\"}"
  else
    rm -f -- "$backup_file" "$manifest_path"
    echo "{\"ts\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"level\":\"INFO\",\"event\":\"retention_deleted\",\"backup_id\":\"$backup_id\",\"reason\":\"expired_superseded_chain\"}"
  fi
done
write_chain_metric "$CHAIN_VALID"
