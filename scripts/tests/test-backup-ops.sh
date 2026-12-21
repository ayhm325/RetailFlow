#!/usr/bin/env bash
set -eEuo pipefail
trap 'rc=$?; case $- in *e*) printf "ERROR: backup test harness failed (exit %s): %s\\n" "$rc" "$BASH_COMMAND" >&2 ;; esac' ERR

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
OPS_DIR="${REPO_ROOT}/scripts/ops"

TMP_ROOT="$(mktemp -d)"
trap 'rm -rf "${TMP_ROOT}"' EXIT

PASS_COUNT=0
FAIL_COUNT=0

assert_eq() {
  local expected="$1" actual="$2" msg="$3"
  if [[ "${expected}" == "${actual}" ]]; then
    PASS_COUNT=$((PASS_COUNT + 1))
  else
    echo "FAIL: ${msg} (expected='${expected}', actual='${actual}')" >&2
    FAIL_COUNT=$((FAIL_COUNT + 1))
  fi
}

assert_file_exists() {
  local path="$1" msg="$2"
  if [[ -f "${path}" ]]; then
    PASS_COUNT=$((PASS_COUNT + 1))
  else
    echo "FAIL: ${msg} (missing file: ${path})" >&2
    FAIL_COUNT=$((FAIL_COUNT + 1))
  fi
}

# Create mock sqlcmd that logs invocations and simulates BACKUP/VERIFYONLY/RESTORE HEADERONLY
MOCK_BIN="${TMP_ROOT}/bin"
mkdir -p "${MOCK_BIN}"
MOCK_LOG="${TMP_ROOT}/sqlcmd.log"

cat > "${MOCK_BIN}/sqlcmd" <<'EOSQL'
#!/usr/bin/env bash
set -euo pipefail
echo "$*" >> "${MOCK_SQLCMD_LOG}"
QUERY=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    -Q) QUERY="$2"; shift 2 ;;
    *) shift ;;
  esac
done

if [[ "${MOCK_FAIL_VERIFY:-0}" == "1" && "${QUERY}" == *"RESTORE VERIFYONLY"* ]]; then
  echo "Simulated VERIFYONLY failure" >&2
  exit 1
fi

if [[ "${QUERY}" == *"BACKUP DATABASE"* || "${QUERY}" == *"BACKUP LOG"* ]]; then
  DISK_PATH="$(echo "${QUERY}" | sed -n "s/.*TO DISK = N'\([^']*\)'.*/\1/p")"
  mkdir -p "$(dirname "${DISK_PATH}")"
  echo "MOCK_SQL_BACKUP:${QUERY}" > "${DISK_PATH}"
fi

if [[ "${QUERY}" == *"dbo.backupset"* ]]; then
  # Output pipe-delimited msdb.dbo.backupset row: type|first_lsn|last_lsn|checkpoint_lsn|database_backup_lsn
  echo "D|1000|1010|1005|0"
fi
EOSQL
chmod +x "${MOCK_BIN}/sqlcmd"

export MOCK_SQLCMD_LOG="${MOCK_LOG}"
export SQLCMD_BIN="${MOCK_BIN}/sqlcmd"
export SQL_BACKUP_PASSWORD="TestOnlyNotASecretPassword123!"
export SQL_HOST="localhost"
export SQL_DB="RetailFlowTest"

# Test 1: Offsite failure preserves local backup, records schedule_state, and retries SAME file without creating duplicate FULL
BACKUP_DIR_1="${TMP_ROOT}/b1"
OFFSITE_DIR_1="${TMP_ROOT}/offsite1"
mkdir -p "${BACKUP_DIR_1}" "${OFFSITE_DIR_1}"
: > "${MOCK_LOG}"

export BACKUP_DIR="${BACKUP_DIR_1}"
export REQUIRE_OFFSITE_BACKUP="true"
export BACKUP_OFFSITE_COMMAND="exit 1"
export BACKUP_RETRY_BASE_SECONDS="0"

set +e
"${OPS_DIR}/backup-sql.sh" FULL >/dev/null 2>&1
RC1=$?
set -e
assert_eq "1" "$([[ ${RC1} -ne 0 ]] && echo 1 || echo 0)" "Test 1a: backup-sql.sh returns non-zero when offsite fails"

FULL_COUNT_AFTER_FAIL="$(find "${BACKUP_DIR_1}/full" -type f -name "*.bak" 2>/dev/null | wc -l | tr -d ' ')"
assert_eq "1" "${FULL_COUNT_AFTER_FAIL}" "Test 1b: local FULL backup file preserved"
assert_file_exists "${BACKUP_DIR_1}/state/schedule_state.env" "Test 1c: durable schedule_state.env created"

# Retry pending offsite uploads with succeeding command -> must upload existing file without running BACKUP DATABASE again
export BACKUP_OFFSITE_COMMAND="cp \"\${BACKUP_FILE_PATH}\" \"${OFFSITE_DIR_1}/\""
"${OPS_DIR}/backup-sql.sh" RETRY_OFFSITE >/dev/null 2>&1
BACKUP_CALLS="$(grep -c "BACKUP DATABASE" "${MOCK_LOG}" || true)"
assert_eq "1" "${BACKUP_CALLS}" "Test 1d: retry-offsite did NOT create a second FULL backup"
OFFSITE_FILES="$(find "${OFFSITE_DIR_1}" -type f -name "*.bak" | wc -l | tr -d ' ')"
assert_eq "1" "${OFFSITE_FILES}" "Test 1e: offsite received the exact preserved FULL backup"

# Test 2: Missing encryption cert updates metrics (does not bypass trap)
BACKUP_DIR_2="${TMP_ROOT}/b2"
mkdir -p "${BACKUP_DIR_2}"
export BACKUP_DIR="${BACKUP_DIR_2}"
export REQUIRE_BACKUP_ENCRYPTION="true"
export BACKUP_CERT_NAME=""
export REQUIRE_OFFSITE_BACKUP="false"
export BACKUP_OFFSITE_COMMAND=""

set +e
"${OPS_DIR}/backup-sql.sh" FULL >/dev/null 2>&1
RC2=$?
set -e
assert_eq "1" "$([[ ${RC2} -ne 0 ]] && echo 1 || echo 0)" "Test 2a: fails fast when encryption required without cert"
assert_file_exists "${BACKUP_DIR_2}/metrics/backup_full.prom" "Test 2b: metrics file written even on explicit config error"

# Test 3: No secrets leaked into manifests or metrics
LEAK_CHECK="$(grep -rn "TestOnlyNotASecretPassword123!" "${BACKUP_DIR_1}/manifest" "${BACKUP_DIR_1}/metrics" "${BACKUP_DIR_1}/state" 2>/dev/null || true)"
assert_eq "" "${LEAK_CHECK}" "Test 3: zero secrets persisted in manifest, state, or metrics"

# Test 4: Chain-safe retention protects FULL base needed by DIFF and protects pending offsite uploads
RET_DIR="${TMP_ROOT}/ret"
mkdir -p "${RET_DIR}/full" "${RET_DIR}/diff" "${RET_DIR}/manifest"
NOW_TS="$(date -u +%s)"
OLD_TS=$((NOW_TS - 20 * 86400))

# Superseded old FULL (ckpt 100) -> SHOULD BE DELETED
touch "${RET_DIR}/full/old_full.bak"
cat > "${RET_DIR}/manifest/01_old_full.manifest" <<EOF
backup_id=01_old_full
backup_type=FULL
file_path=${RET_DIR}/full/old_full.bak
completed_epoch=${OLD_TS}
checkpoint_lsn=100
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

# Active-chain old FULL (ckpt 200) referenced by recent DIFF -> MUST BE PROTECTED
touch "${RET_DIR}/full/base_full.bak"
cat > "${RET_DIR}/manifest/02_base_full.manifest" <<EOF
backup_id=02_base_full
backup_type=FULL
file_path=${RET_DIR}/full/base_full.bak
completed_epoch=${OLD_TS}
checkpoint_lsn=200
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

# Recent DIFF referencing ckpt 200 -> MUST BE PROTECTED
touch "${RET_DIR}/diff/recent_diff.bak"
cat > "${RET_DIR}/manifest/03_recent_diff.manifest" <<EOF
backup_id=03_recent_diff
backup_type=DIFF
file_path=${RET_DIR}/diff/recent_diff.bak
completed_epoch=${NOW_TS}
checkpoint_lsn=250
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

export BACKUP_DIR="${RET_DIR}"
export BACKUP_RETENTION_DAYS="14"
export REQUIRE_OFFSITE_BACKUP="false"
export RETENTION_DRY_RUN="false"
set +e
"${OPS_DIR}/retention-sql.sh" > "${TMP_ROOT}/retention-test.log" 2>&1
RETENTION_TEST_EXIT=$?
set -e
if [[ "${RETENTION_TEST_EXIT}" -ne 0 ]]; then
  cat "${TMP_ROOT}/retention-test.log" >&2
fi
assert_eq "0" "$([[ ${RETENTION_TEST_EXIT} -eq 0 ]] && echo 0 || echo 1)" "Test 4: chain-aware retention completed successfully"

assert_eq "0" "$([[ -f "${RET_DIR}/full/old_full.bak" ]] && echo 1 || echo 0)" "Test 4a: superseded expired FULL deleted"
assert_file_exists "${RET_DIR}/full/base_full.bak" "Test 4b: FULL base referenced by retained DIFF is PROTECTED"
assert_file_exists "${RET_DIR}/diff/recent_diff.bak" "Test 4c: recent DIFF is PROTECTED"


# Test 5: Manifest and schedule-state metadata are data, never executable shell input.
SEC_BACKUP_DIR="${TMP_ROOT}/security-backup"
mkdir -p "${SEC_BACKUP_DIR}/manifest" "${SEC_BACKUP_DIR}/state" "${SEC_BACKUP_DIR}/metrics" "${SEC_BACKUP_DIR}/full" "${SEC_BACKUP_DIR}/diff" "${SEC_BACKUP_DIR}/log"
MANIFEST_MARKER="${TMP_ROOT}/manifest-command-executed"
cat > "${SEC_BACKUP_DIR}/manifest/malicious.manifest" <<EOF
backup_id=malicious
database=RetailFlowTest
backup_type=FULL
file_path=${SEC_BACKUP_DIR}/full/nonexistent.bak
sha256=0000000000000000000000000000000000000000000000000000000000000000
local_verified=true
offsite_status=pending
retry_count=0
next_retry_epoch=0
EOF
printf 'probe=$(touch "%s")\n' "${MANIFEST_MARKER}" >> "${SEC_BACKUP_DIR}/manifest/malicious.manifest"

export BACKUP_DIR="${SEC_BACKUP_DIR}"
export BACKUP_OFFSITE_COMMAND=""
export REQUIRE_OFFSITE_BACKUP="false"
set +e
"${OPS_DIR}/backup-sql.sh" RETRY_OFFSITE >/dev/null 2>&1
MANIFEST_RC=$?
set -e
assert_eq "1" "$([[ ${MANIFEST_RC} -ne 0 ]] && echo 1 || echo 0)" "Test 5a: malformed manifest is rejected"
assert_eq "0" "$([[ -e "${MANIFEST_MARKER}" ]] && echo 1 || echo 0)" "Test 5b: manifest data is never executed"
rm -f "${SEC_BACKUP_DIR}/manifest/malicious.manifest"

STATE_MARKER="${TMP_ROOT}/schedule-command-executed"
printf 'LAST_FULL_EPOCH=0\nprobe=$(touch "%s")\n' "${STATE_MARKER}" > "${SEC_BACKUP_DIR}/state/schedule_state.env"
"${OPS_DIR}/backup-sql.sh" RETRY_OFFSITE >/dev/null 2>&1
assert_eq "0" "$([[ -e "${STATE_MARKER}" ]] && echo 1 || echo 0)" "Test 5c: schedule state data is never executed"

# Test 5d: RETRY_OFFSITE fails on a symlink manifest instead of silently skipping it.
ln -s "${SEC_BACKUP_DIR}/state/schedule_state.env" "${SEC_BACKUP_DIR}/manifest/linked.manifest"
set +e
"${OPS_DIR}/backup-sql.sh" RETRY_OFFSITE >/dev/null 2>&1
SYMLINK_MANIFEST_RC=$?
set -e
assert_eq "1" "$([[ ${SYMLINK_MANIFEST_RC} -ne 0 ]] && echo 1 || echo 0)" "Test 5d: retry rejects symlink manifests"
assert_eq "1" "$([[ -L "${SEC_BACKUP_DIR}/manifest/linked.manifest" ]] && echo 1 || echo 0)" "Test 5e: retry does not follow or remove the symlink manifest"
rm -f "${SEC_BACKUP_DIR}/manifest/linked.manifest"

# Test 5f: corrupt manifest metadata blocks new FULL/DIFF backups before sqlcmd runs.
cat > "${SEC_BACKUP_DIR}/manifest/malicious.manifest" <<EOF
backup_id=malicious
database=RetailFlowTest
backup_type=FULL
file_path=${SEC_BACKUP_DIR}/full/nonexistent.bak
sha256=0000000000000000000000000000000000000000000000000000000000000000
local_verified=true
offsite_status=pending
retry_count=0
next_retry_epoch=0
EOF
printf 'probe=$(touch "%s")\n' "${MANIFEST_MARKER}" >> "${SEC_BACKUP_DIR}/manifest/malicious.manifest"
export REQUIRE_BACKUP_ENCRYPTION="false"
BACKUP_CALLS_BEFORE="$(grep -c "BACKUP DATABASE" "${MOCK_LOG}" || true)"
set +e
"${OPS_DIR}/backup-sql.sh" FULL >/dev/null 2>&1
INVALID_MANIFEST_BACKUP_RC=$?
set -e
BACKUP_CALLS_AFTER="$(grep -c "BACKUP DATABASE" "${MOCK_LOG}" || true)"
assert_eq "6" "${INVALID_MANIFEST_BACKUP_RC}" "Test 5f: invalid manifest blocks FULL backup with fail-closed exit"
assert_eq "${BACKUP_CALLS_BEFORE}" "${BACKUP_CALLS_AFTER}" "Test 5g: invalid manifest prevents any new SQL backup command"
assert_eq "0" "$(grep -F 'retailflow_backup_manifest_validation_status{database=' "${SEC_BACKUP_DIR}/metrics/backup_full.prom" | awk '{print $2}' || true)" "Test 5h: invalid manifest state is exposed in backup metrics"
rm -f "${SEC_BACKUP_DIR}/manifest/malicious.manifest"

# Test 6: Retention refuses a manifest path outside BACKUP_DIR before deleting anything.
SEC_RET_DIR="${TMP_ROOT}/security-retention"
OUTSIDE_FILE="${TMP_ROOT}/must-not-delete.txt"
mkdir -p "${SEC_RET_DIR}/full" "${SEC_RET_DIR}/diff" "${SEC_RET_DIR}/log" "${SEC_RET_DIR}/manifest" "${SEC_RET_DIR}/metrics"
printf 'keep me\n' > "${OUTSIDE_FILE}"
# A valid expired backup would normally be eligible for deletion. It must remain
# untouched when any other manifest fails the preflight.
EXPIRED_BACKUP="${SEC_RET_DIR}/full/expired-valid.bak"
printf 'old backup\n' > "${EXPIRED_BACKUP}"
cat > "${SEC_RET_DIR}/manifest/valid-expired.manifest" <<EOF
backup_id=valid-expired
database=RetailFlowTest
backup_type=FULL
file_path=${EXPIRED_BACKUP}
size_bytes=12
sha256=0000000000000000000000000000000000000000000000000000000000000000
completed_epoch=$(( $(date -u +%s) - 20 * 86400 ))
checkpoint_lsn=100
database_backup_lsn=0
local_verified=true
offsite_status=verified
retry_count=0
next_retry_epoch=0
EOF
cat > "${SEC_RET_DIR}/manifest/z-path-traversal.manifest" <<EOF
backup_id=path-traversal
backup_type=FULL
file_path=${OUTSIDE_FILE}
completed_epoch=$(( $(date -u +%s) - 20 * 86400 ))
checkpoint_lsn=100
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF
export BACKUP_DIR="${SEC_RET_DIR}"
set +e
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
RETENTION_RC=$?
set -e
assert_eq "1" "$([[ ${RETENTION_RC} -ne 0 ]] && echo 1 || echo 0)" "Test 6a: retention rejects paths outside managed backup directories"
assert_file_exists "${OUTSIDE_FILE}" "Test 6b: retention does not delete files outside BACKUP_DIR"
assert_file_exists "${EXPIRED_BACKUP}" "Test 6c: invalid manifest blocks all retention deletions before the sweep"

# Test 7: Retention must not run while another backup operation owns the shared lock.
LOCKED_RET_DIR="${TMP_ROOT}/locked-retention"
mkdir -p "${LOCKED_RET_DIR}/manifest" "${LOCKED_RET_DIR}/full" "${LOCKED_RET_DIR}/diff" "${LOCKED_RET_DIR}/log" "${LOCKED_RET_DIR}/metrics" "${LOCKED_RET_DIR}/locks/backup.lock"
export BACKUP_DIR="${LOCKED_RET_DIR}"
set +e
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
LOCKED_RET_RC=$?
set -e
assert_eq "4" "${LOCKED_RET_RC}" "Test 7a: retention exits safely when backup lock is already held"
assert_eq "1" "$([[ -d "${LOCKED_RET_DIR}/locks/backup.lock" ]] && echo 1 || echo 0)" "Test 7b: retention never removes another process's lock"

# Test 8: numeric metadata uses canonical decimal notation (no Bash octal ambiguity).
source "${OPS_DIR}/backup-state-lib.sh"
assert_eq "0" "$(rf_is_safe_integer "08" >/dev/null 2>&1 && echo 1 || echo 0)" "Test 8a: leading-zero numeric values are rejected"
assert_eq "1" "$(rf_is_safe_integer "0" >/dev/null 2>&1 && echo 1 || echo 0)" "Test 8b: canonical zero is accepted"
assert_eq "1" "$(rf_is_safe_integer "1700000000" >/dev/null 2>&1 && echo 1 || echo 0)" "Test 8c: canonical decimal timestamps are accepted"
assert_eq "0" "$(rf_is_safe_integer "1000000000000" >/dev/null 2>&1 && echo 1 || echo 0)" "Test 8d: oversized numeric values are rejected"

# Test 9: sqlcmd credentials are not passed using the insecure -P argument.
SQLCMD_ARGUMENT_LEAK="$(grep -E -- '(^|[[:space:]])-P([[:space:]]|$)' "${MOCK_LOG}" || true)"
assert_eq "" "${SQLCMD_ARGUMENT_LEAK}" "Test 9: sqlcmd password is not exposed in command arguments"

# Test 10: Separate BACKUP_LOG_RETENTION_DAYS applies to superseded LOG backups without breaking active chains.
LOG_RET_DIR="${TMP_ROOT}/log-retention"
mkdir -p "${LOG_RET_DIR}/full" "${LOG_RET_DIR}/diff" "${LOG_RET_DIR}/log" "${LOG_RET_DIR}/manifest" "${LOG_RET_DIR}/metrics"
TEN_DAYS_AGO=$((NOW_TS - 10 * 86400))
THREE_DAYS_AGO=$((NOW_TS - 3 * 86400))
TWELVE_DAYS_AGO=$((NOW_TS - 12 * 86400))
FIVE_DAYS_AGO=$((NOW_TS - 5 * 86400))

# Superseded FULL (12d old) -> retained because BACKUP_RETENTION_DAYS=14
touch "${LOG_RET_DIR}/full/superseded_full.bak"
cat > "${LOG_RET_DIR}/manifest/01_superseded_full.manifest" <<EOF
backup_id=01_superseded_full
backup_type=FULL
file_path=${LOG_RET_DIR}/full/superseded_full.bak
completed_epoch=${TWELVE_DAYS_AGO}
checkpoint_lsn=100
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

# Superseded DIFF (10d old) -> retained because BACKUP_RETENTION_DAYS=14
touch "${LOG_RET_DIR}/diff/superseded_diff.bak"
cat > "${LOG_RET_DIR}/manifest/02_superseded_diff.manifest" <<EOF
backup_id=02_superseded_diff
backup_type=DIFF
file_path=${LOG_RET_DIR}/diff/superseded_diff.bak
completed_epoch=${TEN_DAYS_AGO}
checkpoint_lsn=150
database_backup_lsn=100
local_verified=true
offsite_status=verified
EOF

# Superseded LOG (10d old, before latest FULL) -> DELETED because BACKUP_LOG_RETENTION_DAYS=7
touch "${LOG_RET_DIR}/log/expired_log.trn"
cat > "${LOG_RET_DIR}/manifest/03_expired_log.manifest" <<EOF
backup_id=03_expired_log
backup_type=LOG
file_path=${LOG_RET_DIR}/log/expired_log.trn
completed_epoch=${TEN_DAYS_AGO}
checkpoint_lsn=160
database_backup_lsn=100
local_verified=true
offsite_status=verified
EOF

# Latest FULL (5d old) -> PROTECTED as active recovery chain base
touch "${LOG_RET_DIR}/full/latest_full.bak"
cat > "${LOG_RET_DIR}/manifest/04_latest_full.manifest" <<EOF
backup_id=04_latest_full
backup_type=FULL
file_path=${LOG_RET_DIR}/full/latest_full.bak
completed_epoch=${FIVE_DAYS_AGO}
checkpoint_lsn=200
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

# Active-chain LOG (3d old, after latest FULL) -> PROTECTED
touch "${LOG_RET_DIR}/log/recent_log.trn"
cat > "${LOG_RET_DIR}/manifest/05_recent_log.manifest" <<EOF
backup_id=05_recent_log
backup_type=LOG
file_path=${LOG_RET_DIR}/log/recent_log.trn
completed_epoch=${THREE_DAYS_AGO}
checkpoint_lsn=210
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

export BACKUP_DIR="${LOG_RET_DIR}"
export BACKUP_RETENTION_DAYS="14"
export BACKUP_LOG_RETENTION_DAYS="7"
export REQUIRE_OFFSITE_BACKUP="false"
export RETENTION_DRY_RUN="false"
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
assert_eq "0" "$([[ -f "${LOG_RET_DIR}/log/expired_log.trn" ]] && echo 1 || echo 0)" "Test 10a: superseded LOG older than BACKUP_LOG_RETENTION_DAYS is deleted"
assert_file_exists "${LOG_RET_DIR}/diff/superseded_diff.bak" "Test 10b: DIFF within BACKUP_RETENTION_DAYS is retained"
assert_file_exists "${LOG_RET_DIR}/full/superseded_full.bak" "Test 10c: FULL within BACKUP_RETENTION_DAYS is retained"
assert_file_exists "${LOG_RET_DIR}/log/recent_log.trn" "Test 10d: recent active-chain LOG is retained"

# Test 10e: Invalid BACKUP_LOG_RETENTION_DAYS fails closed.
export BACKUP_LOG_RETENTION_DAYS="0"
set +e
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
BAD_LOG_RET_RC=$?
set -e
assert_eq "1" "$([[ ${BAD_LOG_RET_RC} -ne 0 ]] && echo 1 || echo 0)" "Test 10e: invalid BACKUP_LOG_RETENTION_DAYS fails closed"
unset BACKUP_LOG_RETENTION_DAYS

# Test 11a-11c: Active chain LOG backups older than BACKUP_LOG_RETENTION_DAYS are retained
# when latest FULL is older than BACKUP_LOG_RETENTION_DAYS.
CHAIN_RET_DIR="${TMP_ROOT}/chain-retention"
mkdir -p "${CHAIN_RET_DIR}/full" "${CHAIN_RET_DIR}/diff" "${CHAIN_RET_DIR}/log" "${CHAIN_RET_DIR}/manifest" "${CHAIN_RET_DIR}/metrics"
NINE_DAYS_AGO=$((NOW_TS - 9 * 86400))
EIGHT_DAYS_AGO=$((NOW_TS - 8 * 86400))
ONE_DAY_AGO=$((NOW_TS - 1 * 86400))

touch "${CHAIN_RET_DIR}/full/active_full_10d.bak"
cat > "${CHAIN_RET_DIR}/manifest/01_active_full.manifest" <<EOF
backup_id=01_active_full
backup_type=FULL
file_path=${CHAIN_RET_DIR}/full/active_full_10d.bak
completed_epoch=${TEN_DAYS_AGO}
first_lsn=200
last_lsn=205
checkpoint_lsn=200
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

touch "${CHAIN_RET_DIR}/log/active_log_9d.trn"
cat > "${CHAIN_RET_DIR}/manifest/02_active_log_9d.manifest" <<EOF
backup_id=02_active_log_9d
backup_type=LOG
file_path=${CHAIN_RET_DIR}/log/active_log_9d.trn
completed_epoch=${NINE_DAYS_AGO}
first_lsn=200
last_lsn=210
checkpoint_lsn=200
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

touch "${CHAIN_RET_DIR}/log/active_log_8d.trn"
cat > "${CHAIN_RET_DIR}/manifest/03_active_log_8d.manifest" <<EOF
backup_id=03_active_log_8d
backup_type=LOG
file_path=${CHAIN_RET_DIR}/log/active_log_8d.trn
completed_epoch=${EIGHT_DAYS_AGO}
first_lsn=210
last_lsn=220
checkpoint_lsn=200
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

touch "${CHAIN_RET_DIR}/log/active_log_1d.trn"
cat > "${CHAIN_RET_DIR}/manifest/04_active_log_1d.manifest" <<EOF
backup_id=04_active_log_1d
backup_type=LOG
file_path=${CHAIN_RET_DIR}/log/active_log_1d.trn
completed_epoch=${ONE_DAY_AGO}
first_lsn=220
last_lsn=230
checkpoint_lsn=200
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

export BACKUP_DIR="${CHAIN_RET_DIR}"
export BACKUP_RETENTION_DAYS="14"
export BACKUP_LOG_RETENTION_DAYS="7"
export REQUIRE_OFFSITE_BACKUP="false"
export RETENTION_DRY_RUN="false"
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
assert_file_exists "${CHAIN_RET_DIR}/full/active_full_10d.bak" "Test 11a: 10-day-old active FULL is retained"
assert_file_exists "${CHAIN_RET_DIR}/log/active_log_9d.trn" "Test 11b: 9-day-old active-chain LOG is retained despite 7-day log retention"
assert_file_exists "${CHAIN_RET_DIR}/log/active_log_8d.trn" "Test 11c: 8-day-old active-chain LOG is retained despite 7-day log retention"

# Test 11d-11e: Transitive predecessor LOG in a superseded chain is protected when a newer LOG is retained.
TRANS_RET_DIR="${TMP_ROOT}/transitive-log-retention"
mkdir -p "${TRANS_RET_DIR}/full" "${TRANS_RET_DIR}/diff" "${TRANS_RET_DIR}/log" "${TRANS_RET_DIR}/manifest" "${TRANS_RET_DIR}/metrics"
SIX_DAYS_AGO=$((NOW_TS - 6 * 86400))

touch "${TRANS_RET_DIR}/full/old_full.bak"
cat > "${TRANS_RET_DIR}/manifest/01_old_full.manifest" <<EOF
backup_id=01_old_full
backup_type=FULL
file_path=${TRANS_RET_DIR}/full/old_full.bak
completed_epoch=${TWELVE_DAYS_AGO}
first_lsn=100
last_lsn=105
checkpoint_lsn=100
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

touch "${TRANS_RET_DIR}/log/old_pred_log_9d.trn"
cat > "${TRANS_RET_DIR}/manifest/02_old_pred_log.manifest" <<EOF
backup_id=02_old_pred_log
backup_type=LOG
file_path=${TRANS_RET_DIR}/log/old_pred_log_9d.trn
completed_epoch=${NINE_DAYS_AGO}
first_lsn=100
last_lsn=110
checkpoint_lsn=100
database_backup_lsn=100
local_verified=true
offsite_status=verified
EOF

touch "${TRANS_RET_DIR}/log/kept_log_6d.trn"
cat > "${TRANS_RET_DIR}/manifest/03_kept_log.manifest" <<EOF
backup_id=03_kept_log
backup_type=LOG
file_path=${TRANS_RET_DIR}/log/kept_log_6d.trn
completed_epoch=${SIX_DAYS_AGO}
first_lsn=110
last_lsn=120
checkpoint_lsn=100
database_backup_lsn=100
local_verified=true
offsite_status=verified
EOF

touch "${TRANS_RET_DIR}/full/latest_full.bak"
cat > "${TRANS_RET_DIR}/manifest/04_latest_full.manifest" <<EOF
backup_id=04_latest_full
backup_type=FULL
file_path=${TRANS_RET_DIR}/full/latest_full.bak
completed_epoch=${FIVE_DAYS_AGO}
first_lsn=200
last_lsn=205
checkpoint_lsn=200
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

export BACKUP_DIR="${TRANS_RET_DIR}"
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
assert_file_exists "${TRANS_RET_DIR}/log/old_pred_log_9d.trn" "Test 11d: predecessor LOG required by retained LOG is transitively protected"
assert_file_exists "${TRANS_RET_DIR}/full/old_full.bak" "Test 11e: base FULL required by transitively protected LOG is retained"

# Test 11f-11g: LSN gap in the active recovery chain fails closed and blocks deletions.
GAP_RET_DIR="${TMP_ROOT}/gap-retention"
mkdir -p "${GAP_RET_DIR}/full" "${GAP_RET_DIR}/diff" "${GAP_RET_DIR}/log" "${GAP_RET_DIR}/manifest" "${GAP_RET_DIR}/metrics"

touch "${GAP_RET_DIR}/full/expired_superseded.bak"
cat > "${GAP_RET_DIR}/manifest/00_expired.manifest" <<EOF
backup_id=00_expired
backup_type=FULL
file_path=${GAP_RET_DIR}/full/expired_superseded.bak
completed_epoch=${OLD_TS}
first_lsn=10
last_lsn=15
checkpoint_lsn=10
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

touch "${GAP_RET_DIR}/full/gap_full.bak"
cat > "${GAP_RET_DIR}/manifest/01_gap_full.manifest" <<EOF
backup_id=01_gap_full
backup_type=FULL
file_path=${GAP_RET_DIR}/full/gap_full.bak
completed_epoch=${TEN_DAYS_AGO}
first_lsn=200
last_lsn=205
checkpoint_lsn=200
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

touch "${GAP_RET_DIR}/log/gap_log_1.trn"
cat > "${GAP_RET_DIR}/manifest/02_gap_log_1.manifest" <<EOF
backup_id=02_gap_log_1
backup_type=LOG
file_path=${GAP_RET_DIR}/log/gap_log_1.trn
completed_epoch=${NINE_DAYS_AGO}
first_lsn=200
last_lsn=210
checkpoint_lsn=200
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

touch "${GAP_RET_DIR}/log/gap_log_3.trn"
cat > "${GAP_RET_DIR}/manifest/03_gap_log_3.manifest" <<EOF
backup_id=03_gap_log_3
backup_type=LOG
file_path=${GAP_RET_DIR}/log/gap_log_3.trn
completed_epoch=${ONE_DAY_AGO}
first_lsn=220
last_lsn=230
checkpoint_lsn=200
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

export BACKUP_DIR="${GAP_RET_DIR}"
set +e
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
GAP_RET_RC=$?
set -e
assert_eq "1" "$([[ ${GAP_RET_RC} -ne 0 ]] && echo 1 || echo 0)" "Test 11f: active LOG LSN gap fails closed"
assert_file_exists "${GAP_RET_DIR}/full/expired_superseded.bak" "Test 11g: LSN gap blocks all retention deletions"
assert_eq "0" "$(grep -F 'retailflow_backup_chain_validation_status{database=' "${GAP_RET_DIR}/metrics/backup_chain.prom" | awk '{print $2}' || true)" "Test 11h: LSN gap exposes chain validation metric=0"

# Test 11i-11j: Disconnected LSN cycle / reversed range fails closed.
CYCLE_RET_DIR="${TMP_ROOT}/cycle-retention"
mkdir -p "${CYCLE_RET_DIR}/full" "${CYCLE_RET_DIR}/diff" "${CYCLE_RET_DIR}/log" "${CYCLE_RET_DIR}/manifest" "${CYCLE_RET_DIR}/metrics"

touch "${CYCLE_RET_DIR}/full/cycle_full.bak"
cat > "${CYCLE_RET_DIR}/manifest/01_cycle_full.manifest" <<EOF
backup_id=01_cycle_full
backup_type=FULL
file_path=${CYCLE_RET_DIR}/full/cycle_full.bak
completed_epoch=${TEN_DAYS_AGO}
first_lsn=200
last_lsn=205
checkpoint_lsn=200
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

touch "${CYCLE_RET_DIR}/log/cycle_a.trn"
cat > "${CYCLE_RET_DIR}/manifest/02_cycle_a.manifest" <<EOF
backup_id=02_cycle_a
backup_type=LOG
file_path=${CYCLE_RET_DIR}/log/cycle_a.trn
completed_epoch=${NINE_DAYS_AGO}
first_lsn=220
last_lsn=230
checkpoint_lsn=200
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

touch "${CYCLE_RET_DIR}/log/cycle_b.trn"
cat > "${CYCLE_RET_DIR}/manifest/03_cycle_b.manifest" <<EOF
backup_id=03_cycle_b
backup_type=LOG
file_path=${CYCLE_RET_DIR}/log/cycle_b.trn
completed_epoch=${ONE_DAY_AGO}
first_lsn=230
last_lsn=220
checkpoint_lsn=200
database_backup_lsn=200
local_verified=true
offsite_status=verified
EOF

export BACKUP_DIR="${CYCLE_RET_DIR}"
set +e
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
CYCLE_RET_RC=$?
set -e
assert_eq "1" "$([[ ${CYCLE_RET_RC} -ne 0 ]] && echo 1 || echo 0)" "Test 11i: reversed/cyclic active LOG LSNs fail closed"
assert_eq "0" "$(grep -F 'retailflow_backup_chain_validation_status{database=' "${CYCLE_RET_DIR}/metrics/backup_chain.prom" | awk '{print $2}' || true)" "Test 11j: reversed/cyclic LSN exposes chain validation metric=0"

# Test 11k: 40-digit large LSN chain validates cleanly without integer overflow.
BIG_LSN_DIR="${TMP_ROOT}/big-lsn-retention"
mkdir -p "${BIG_LSN_DIR}/full" "${BIG_LSN_DIR}/diff" "${BIG_LSN_DIR}/log" "${BIG_LSN_DIR}/manifest" "${BIG_LSN_DIR}/metrics"
L_FULL_FIRST="1000000000000000000000000000000000000200"
L_FULL_LAST="1000000000000000000000000000000000000205"
L_LOG1_LAST="1000000000000000000000000000000000000210"
L_LOG2_LAST="1000000000000000000000000000000000000220"

touch "${BIG_LSN_DIR}/full/big_full.bak"
cat > "${BIG_LSN_DIR}/manifest/01_big_full.manifest" <<EOF
backup_id=01_big_full
backup_type=FULL
file_path=${BIG_LSN_DIR}/full/big_full.bak
completed_epoch=${TEN_DAYS_AGO}
first_lsn=${L_FULL_FIRST}
last_lsn=${L_FULL_LAST}
checkpoint_lsn=${L_FULL_FIRST}
database_backup_lsn=0
local_verified=true
offsite_status=verified
EOF

touch "${BIG_LSN_DIR}/log/big_log_1.trn"
cat > "${BIG_LSN_DIR}/manifest/02_big_log_1.manifest" <<EOF
backup_id=02_big_log_1
backup_type=LOG
file_path=${BIG_LSN_DIR}/log/big_log_1.trn
completed_epoch=${NINE_DAYS_AGO}
first_lsn=${L_FULL_FIRST}
last_lsn=${L_LOG1_LAST}
checkpoint_lsn=${L_FULL_FIRST}
database_backup_lsn=${L_FULL_FIRST}
local_verified=true
offsite_status=verified
EOF

touch "${BIG_LSN_DIR}/log/big_log_2.trn"
cat > "${BIG_LSN_DIR}/manifest/03_big_log_2.manifest" <<EOF
backup_id=03_big_log_2
backup_type=LOG
file_path=${BIG_LSN_DIR}/log/big_log_2.trn
completed_epoch=${ONE_DAY_AGO}
first_lsn=${L_LOG1_LAST}
last_lsn=${L_LOG2_LAST}
checkpoint_lsn=${L_FULL_FIRST}
database_backup_lsn=${L_FULL_FIRST}
local_verified=true
offsite_status=verified
EOF

export BACKUP_DIR="${BIG_LSN_DIR}"
"${OPS_DIR}/retention-sql.sh" >/dev/null 2>&1
assert_eq "1" "$(grep -F 'retailflow_backup_chain_validation_status{database=' "${BIG_LSN_DIR}/metrics/backup_chain.prom" | awk '{print $2}' || true)" "Test 11k: 40-digit LSN chain validates cleanly"
unset BACKUP_LOG_RETENTION_DAYS

# Test 12a-12e: Strict SQL TLS enforcement (SQL_TRUST_CERT bypass forbidden, -Nm required, no -C or -P).
TLS_TEST_DIR="${TMP_ROOT}/tls_guard"
mkdir -p "${TLS_TEST_DIR}/bin" "${TLS_TEST_DIR}/backup"
TLS_LOG="${TLS_TEST_DIR}/sqlcmd.log"
cat > "${TLS_TEST_DIR}/bin/sqlcmd" <<'MOCK'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "${TLS_MOCK_LOG}"
if [[ -z "${SQLCMDPASSWORD:-}" ]]; then
  echo "MISSING_SQLCMDPASSWORD" >&2
  exit 99
fi
if [[ "$*" == *"FROM dbo.backupset"* ]]; then
  echo "D|1000000000000001|1000000000000002|1000000000000001|1000000000000001"
fi
exit 0
MOCK
chmod +x "${TLS_TEST_DIR}/bin/sqlcmd"

set +e
SQL_BACKUP_PASSWORD="dummy" SQL_TRUST_CERT="true" BACKUP_DIR="${TLS_TEST_DIR}/backup" SQLCMD_BIN="${TLS_TEST_DIR}/bin/sqlcmd" TLS_MOCK_LOG="${TLS_LOG}" \
  REQUIRE_BACKUP_ENCRYPTION="false" REQUIRE_OFFSITE_BACKUP="false" "${OPS_DIR}/backup-sql.sh" FULL >/dev/null 2>&1
RC_LOWER=$?
SQL_BACKUP_PASSWORD="dummy" SQL_TRUST_CERT="TRUE" BACKUP_DIR="${TLS_TEST_DIR}/backup" SQLCMD_BIN="${TLS_TEST_DIR}/bin/sqlcmd" TLS_MOCK_LOG="${TLS_LOG}" \
  REQUIRE_BACKUP_ENCRYPTION="false" REQUIRE_OFFSITE_BACKUP="false" "${OPS_DIR}/backup-sql.sh" FULL >/dev/null 2>&1
RC_UPPER=$?
set -e
assert_eq "1" "$([[ ${RC_LOWER} -ne 0 ]] && echo 1 || echo 0)" "Test 12a: SQL_TRUST_CERT=true fails closed"
assert_eq "1" "$([[ ${RC_UPPER} -ne 0 ]] && echo 1 || echo 0)" "Test 12b: SQL_TRUST_CERT=TRUE fails closed"
assert_eq "0" "$([[ -f "${TLS_LOG}" ]] && wc -l < "${TLS_LOG}" | tr -d ' ' || echo 0)" "Test 12c: sqlcmd is never called when SQL_TRUST_CERT is truthy"

SQL_BACKUP_PASSWORD="dummy" SQL_TRUST_CERT="false" BACKUP_DIR="${TLS_TEST_DIR}/backup" SQLCMD_BIN="${TLS_TEST_DIR}/bin/sqlcmd" TLS_MOCK_LOG="${TLS_LOG}" \
  REQUIRE_BACKUP_ENCRYPTION="false" REQUIRE_OFFSITE_BACKUP="false" "${OPS_DIR}/backup-sql.sh" FULL >/dev/null 2>&1
assert_eq "3" "$(grep -c ' -Nm ' "${TLS_LOG}" || true)" "Test 12d: all 3 sqlcmd invocations pass -Nm"
assert_eq "0" "$(grep -Ec ' (-C|-P)( |$)' "${TLS_LOG}" || true)" "Test 12e: sqlcmd never passes -C or -P"

# Test 12f: Additional truthy SQL_TRUST_CERT values (1, yes, on) also fail closed.
for bad_val in 1 yes on YES; do
  set +e
  SQL_BACKUP_PASSWORD="dummy" SQL_TRUST_CERT="${bad_val}" BACKUP_DIR="${TLS_TEST_DIR}/backup" SQLCMD_BIN="${TLS_TEST_DIR}/bin/sqlcmd" TLS_MOCK_LOG="${TLS_LOG}" \
    REQUIRE_BACKUP_ENCRYPTION="false" REQUIRE_OFFSITE_BACKUP="false" "${OPS_DIR}/backup-sql.sh" FULL >/dev/null 2>&1
  bad_rc=$?
  set -e
  assert_eq "1" "$([[ ${bad_rc} -ne 0 ]] && echo 1 || echo 0)" "Test 12f: SQL_TRUST_CERT=${bad_val} fails closed"
done

# Test 13a-13e: prepare-sql-ca-bundle.sh validation, fingerprint dedup, and private-key rejection.
if command -v openssl >/dev/null 2>&1; then
  CA_TEST_DIR="${TMP_ROOT}/ca_bundle_test"
  mkdir -p "${CA_TEST_DIR}"
  openssl req -x509 -newkey rsa:2048 -nodes -days 2 \
    -subj "/CN=Test-Base-Root" \
    -addext "basicConstraints=critical,CA:TRUE" \
    -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -keyout "${CA_TEST_DIR}/base.key" \
    -out "${CA_TEST_DIR}/base.crt" >/dev/null 2>&1
  openssl req -x509 -newkey rsa:2048 -nodes -days 2 \
    -subj "/CN=Test-SQL-CA" \
    -addext "basicConstraints=critical,CA:TRUE" \
    -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -keyout "${CA_TEST_DIR}/sql.key" \
    -out "${CA_TEST_DIR}/sql.crt" >/dev/null 2>&1
  openssl req -x509 -newkey rsa:2048 -nodes -days 2 \
    -subj "/CN=Not-A-CA" \
    -addext "basicConstraints=critical,CA:FALSE" \
    -keyout "${CA_TEST_DIR}/leaf.key" \
    -out "${CA_TEST_DIR}/leaf.crt" >/dev/null 2>&1

  OUT_BUNDLE="${CA_TEST_DIR}/ca-bundle.crt"
  bash "${OPS_DIR}/prepare-sql-ca-bundle.sh" "${CA_TEST_DIR}/sql.crt" "${OUT_BUNDLE}" "${CA_TEST_DIR}/base.crt" >/dev/null 2>&1
  assert_eq "2" "$(grep -c 'BEGIN CERTIFICATE' "${OUT_BUNDLE}")" "Test 13a: combined bundle contains base + SQL CA"
  assert_eq "0" "$(grep -c 'PRIVATE KEY' "${OUT_BUNDLE}" || true)" "Test 13b: combined bundle contains zero private keys"

  # Re-running with SQL CA already inside bundle keeps single copy (fingerprint dedup).
  OUT_DEDUP="${CA_TEST_DIR}/ca-bundle-dedup.crt"
  bash "${OPS_DIR}/prepare-sql-ca-bundle.sh" "${CA_TEST_DIR}/sql.crt" "${OUT_DEDUP}" "${OUT_BUNDLE}" >/dev/null 2>&1
  assert_eq "2" "$(grep -c 'BEGIN CERTIFICATE' "${OUT_DEDUP}")" "Test 13c: duplicate SQL CA is not appended twice"

  set +e
  bash "${OPS_DIR}/prepare-sql-ca-bundle.sh" "${CA_TEST_DIR}/sql.key" "${CA_TEST_DIR}/should-not-exist.crt" "${CA_TEST_DIR}/base.crt" >/dev/null 2>&1
  RC_KEY=$?
  bash "${OPS_DIR}/prepare-sql-ca-bundle.sh" "${CA_TEST_DIR}/leaf.crt" "${CA_TEST_DIR}/should-not-exist2.crt" "${CA_TEST_DIR}/base.crt" >/dev/null 2>&1
  RC_NONCA=$?
  set -e
  assert_eq "1" "$([[ ${RC_KEY} -ne 0 ]] && echo 1 || echo 0)" "Test 13d: private key input is rejected"
  assert_eq "1" "$([[ ${RC_NONCA} -ne 0 ]] && echo 1 || echo 0)" "Test 13e: non-CA certificate input is rejected"
fi

echo "Backup Ops Test Summary: Passed=${PASS_COUNT}, Failed=${FAIL_COUNT}"
if [[ "${FAIL_COUNT}" -gt 0 ]]; then
  exit 1
fi
