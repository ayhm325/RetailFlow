#!/usr/bin/env bash
# Trusted parser and path validation for RetailFlow SQL backup operations.
# State and manifest files are data, never executable shell programs.
declare -gA RF_BACKUP_RECORD=()
rf_is_safe_integer() { [[ ${1:-} =~ ^(0|[1-9][0-9]{0,11})$ ]]; }

rf_load_backup_record() {
  local file_path="${1:-}" record_kind="${2:-}" byte_count line key value line_count=0
  [[ -n "$file_path" ]] || return 1
  [[ "$record_kind" == "manifest" || "$record_kind" == "state" ]] || return 1
  [[ -f "$file_path" && ! -L "$file_path" && -r "$file_path" ]] || return 1
  byte_count="$(wc -c < "$file_path")" || return 1
  byte_count="${byte_count//[[:space:]]/}"
  rf_is_safe_integer "$byte_count" || return 1
  (( byte_count <= 16384 )) || return 1
  RF_BACKUP_RECORD=()
  while IFS= read -r line || [[ -n "$line" ]]; do
    line_count=$((line_count + 1))
    [[ -n "$line" && "$line" == *=* ]] || return 1
    key="${line%%=*}"
    value="${line#*=}"
    value="${value%$'\r'}"
    [[ "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]] || return 1
    [[ -z "${RF_BACKUP_RECORD[$key]+present}" ]] || return 1
    case "$record_kind:$key" in
      manifest:backup_id|manifest:database|manifest:backup_type|manifest:file_path|manifest:size_bytes|manifest:sha256|manifest:created_utc|manifest:completed_epoch|manifest:first_lsn|manifest:last_lsn|manifest:checkpoint_lsn|manifest:database_backup_lsn|manifest:encryption_cert|manifest:local_verified|manifest:offsite_status|manifest:retry_count|manifest:next_retry_epoch|manifest:last_failure_category)
        ;;
      state:LAST_FULL_EPOCH|state:LAST_DIFF_EPOCH|state:LAST_LOG_EPOCH|state:LAST_OFFSITE_SUCCESS_EPOCH)
        ;;
      *) return 1 ;;
    esac
    RF_BACKUP_RECORD["$key"]="$value"
  done < "$file_path"
  (( line_count > 0 ))
}
rf_load_backup_manifest() { rf_load_backup_record "$1" manifest; }
rf_load_backup_schedule_state() { rf_load_backup_record "$1" state; }

rf_resolve_backup_file() {
  local backup_root="${1:-}" candidate="${2:-}" backup_type="${3:-}"
  local resolved_root resolved_file expected_dir extension file_name
  [[ -n "$backup_root" && -n "$candidate" && "$candidate" == /* ]] || return 1
  [[ "$candidate" != *$'\n'* && "$candidate" != *$'\r'* ]] || return 1
  [[ -f "$candidate" && ! -L "$candidate" ]] || return 1
  resolved_root="$(realpath -e -- "$backup_root")" || return 1
  resolved_file="$(realpath -e -- "$candidate")" || return 1
  [[ "$candidate" == "$resolved_file" ]] || return 1
  case "$backup_type" in
    FULL) expected_dir="$resolved_root/full"; extension=".bak" ;;
    DIFF) expected_dir="$resolved_root/diff"; extension=".bak" ;;
    LOG) expected_dir="$resolved_root/log"; extension=".trn" ;;
    *) return 1 ;;
  esac
  [[ -d "$expected_dir" && ! -L "$expected_dir" ]] || return 1
  [[ "$(dirname -- "$resolved_file")" == "$expected_dir" ]] || return 1
  file_name="${resolved_file##*/}"
  [[ "$file_name" == *"$extension" ]] || return 1
  printf '%s\n' "$resolved_file"
}
