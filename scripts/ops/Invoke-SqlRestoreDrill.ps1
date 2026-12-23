<#
.SYNOPSIS
    RetailFlow Isolated SQL Server Real-Backup Restore Drill & Integrity Validator (M0.2.3 Final).

.DESCRIPTION
    Production-safety hardened SQL Server restore validator closing all eight M0.2.2 findings:
      M0-R01: Proper encryption metadata state (Unencrypted / Encrypted / Unknown) — handles
              KeyAlgorithm = 'NO_ENCRYPTION', NULL/empty, and requires EncryptorType/Thumbprint.
      M0-R02: Resolves actual destination volume free space per target directory via longest
              volume_mount_point match across sys.master_files + sys.dm_os_volume_stats.
      M0-R03: Paired with genuine executable Test-SqlRestoreDrillIntegration.ps1 harness.
      M0-R04: Independent target-policy trust anchor read from owner-controlled env var or
              anchor file (never silently trusting an operator-supplied hash alone).
      M0-R05: Validates allowedPurpose, ownerApproved, and optional allowedDestinationDbPrefix
              on the matched approvedTargets entry.
      M0-R06: Derives expected Migration IDs directly from the exact 40-char Git commit SHA
              via read-only `git ls-tree` (fail-closed if commit unavailable or mismatched).
      M0-R07: Companion scripts/ops/backup-sql.sh directly remediated (M0-R16..M0-R18).
      M0-R08: Evidence JSON strictly tags evidenceCategory and never promotes unit/static
              checks to integration or operational recovery proof.

    Safety invariants:
      - Uses Microsoft.Data.SqlClient (never System.Data.SqlClient).
      - Enforces TLS validation by default (Encrypt=Mandatory/Strict, TrustServerCertificate=False).
      - Verifies control connection targets master via SqlConnectionStringBuilder + SELECT DB_NAME().
      - Never uses WITH REPLACE or DBCC CHECKDB ... REPAIR_ALLOW_DATA_LOSS.
      - Never suppresses DBCC informational summary (omits NO_INFOMSGS), requires explicit 0/0 match.
      - Never drops the restored database or deletes source backups automatically.
      - Global top-level try/catch persists redacted JSON evidence on both success and failure.
#>
[CmdletBinding(SupportsShouldProcess = $false)]
param(
    [Parameter(Mandatory = $true)]
    [string]$FullBackupPath,

    [int]$FullBackupPosition = 0,

    [string]$DifferentialBackupPath = "",

    [int]$DifferentialBackupPosition = 0,

    [string[]]$LogBackupPaths = @(),

    [int[]]$LogBackupPositions = @(),

    [Parameter(Mandatory = $true)]
    [string]$TargetPolicyPath,

    [string]$TrustedPolicyAnchorEnvVar = "RETAILFLOW_TRUSTED_POLICY_SHA256",

    [string]$TrustedPolicyAnchorFile = "",

    [Parameter(Mandatory = $true)]
    [string]$TargetEnvironment,

    [string]$RequestedPurpose = "M0-Restore-Drill",

    [Parameter(Mandatory = $true)]
    [string]$DestinationDatabase,

    [string]$ExpectedSourceDatabase = "RetailFlowProduct",

    [string]$ExpectedBaselineSha = "",

    [string]$RepositoryRoot = "",

    [string]$ConnectionStringEnvVar = "RETAILFLOW_RESTORE_DRILL_CONNECTION",

    [string]$SqlClientAssemblyPath = "",

    [string]$ExpectedEncryptionCertName = "",

    [int]$MinimumExpectedTables = 48,

    [double]$CapacitySafetyMargin = 1.15,

    [string]$RestoreDataDirectory = "",

    [string]$RestoreLogDirectory = "",

    [string]$LinuxContainerName = "",

    [string]$EvidenceOutputPath = "",

    [int]$CommandTimeoutSeconds = 600,

    [switch]$AllowUnchecksummedBackup,

    [switch]$AllowLocalDevInsecureTls,

    [switch]$OfflinePreflightOnly,

    [switch]$RestoreOnly,

    [switch]$DbccOnly,

    [string]$ExpectedRegisteredIdentityJson = "",

    [string]$ExpectedRegisteredIdentityPath = "",

    [string]$RunId = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

. (Join-Path $PSScriptRoot "RestoreSafetyLib.ps1")

$script:StartUtc = [DateTimeOffset]::UtcNow
$script:LogEntries = New-Object System.Collections.Generic.List[object]

function Write-DrillLog {
    param(
        [Parameter(Mandatory = $true)][ValidateSet("INFO", "WARN", "ERROR")][string]$Level,
        [Parameter(Mandatory = $true)][string]$Event,
        [hashtable]$Data = @{}
    )
    $entry = [ordered]@{
        ts    = [DateTimeOffset]::UtcNow.ToString("o")
        level = $Level
        event = $Event
        data  = $Data
    }
    $script:LogEntries.Add($entry) | Out-Null
    $json = $entry | ConvertTo-Json -Compress -Depth 8
    if ($Level -eq "ERROR") { [Console]::Error.WriteLine($json) } else { Write-Output $json }
}

function Save-Evidence {
    param([int]$ExitCode, [string]$Summary, [hashtable]$Details = @{})
    if ([string]::IsNullOrWhiteSpace($EvidenceOutputPath)) { return }
    $parent = Split-Path -Parent $EvidenceOutputPath
    if ($parent -and -not (Test-Path $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
    $endUtc = [DateTimeOffset]::UtcNow
    $outcomeVal = if ($ExitCode -eq 0 -and $OfflinePreflightOnly) { "OFFLINE_PREFLIGHT_PASS" } elseif ($ExitCode -eq 0 -and $RestoreOnly) { "RESTORE_READY" } elseif ($ExitCode -eq 0 -and $DbccOnly) { "DBCC_CHECK_PASS" } elseif ($ExitCode -eq 0) { "LIVE_RESTORE_PASS" } else { "FAILED" }
    $report = [ordered]@{
        exitCode            = $ExitCode
        evidenceCategory    = if ($OfflinePreflightOnly) { "OFFLINE_PREFLIGHT" } else { "LIVE_RESTORE_EXECUTION" }
        outcome             = $outcomeVal
        summary             = $Summary
        targetEnv           = $TargetEnvironment
        requestedPurpose    = $RequestedPurpose
        expectedBaselineSha = $ExpectedBaselineSha
        destinationDb       = $DestinationDatabase
        startedUtc          = $script:StartUtc.ToString("o")
        completedUtc        = $endUtc.ToString("o")
        durationSeconds     = [Math]::Round(($endUtc - $script:StartUtc).TotalSeconds, 3)
        details             = $Details
        events              = $script:LogEntries
    }
    $pub = Publish-EvidenceAtomicNoOverwrite -DestinationPath $EvidenceOutputPath -EvidenceObject $report -RunId $script:StartUtc.ToString("yyyyMMddHHmmssfff")
    if (-not $pub.Ok) {
        Write-DrillLog -Level "ERROR" -Event "evidence_publish_failed" -Data @{ reason = $pub.Reason; tempPath = $pub.TempPath }
        return $false
    }
    return $true
}

function Exit-WithCode {
    param([int]$Code, [string]$Event, [string]$Message, [hashtable]$Details = @{})
    Write-DrillLog -Level $(if ($Code -eq 0) { "INFO" } else { "ERROR" }) -Event $Event -Data (@{ message = $Message } + $Details)
    if (-not [string]::IsNullOrWhiteSpace($EvidenceOutputPath)) {
        $evSaved = Save-Evidence -ExitCode $Code -Summary $Message -Details $Details
        if (-not $evSaved) {
            if ($Code -eq 0) { $Code = 19 }
        }
    }
    exit $Code
}

# Shared authoritative helpers live in RestoreSafetyLib.ps1 (F-03: zero duplicated definitions).
function Test-ExactGitCommitSha {
    param([string]$Sha)
    return (-not [string]::IsNullOrWhiteSpace($Sha)) -and ($Sha -match '^[0-9a-fA-F]{40}$')
}

function Escape-SqlStringLiteral { param([string]$Value) return $Value.Replace("'", "''") }
function Escape-SqlIdentifier { param([string]$Value) return "[" + $Value.Replace("]", "]]") + "]" }

# M0-R04: Resolve independent trust anchor (never raw inline caller hash param).
function Resolve-TrustedPolicyAnchorSha256 {
    param([string]$AnchorEnvVar, [string]$AnchorFilePath)
    if (-not [string]::IsNullOrWhiteSpace($AnchorFilePath)) {
        if (-not (Test-Path -LiteralPath $AnchorFilePath -PathType Leaf)) {
            return @{ Ok = $false; Reason = "TrustedPolicyAnchorFile '$AnchorFilePath' does not exist." }
        }
        $item = Get-Item -LiteralPath $AnchorFilePath -Force
        if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
            return @{ Ok = $false; Reason = "TrustedPolicyAnchorFile must not be a symlink/reparse point." }
        }
        $raw = (Get-Content -LiteralPath $AnchorFilePath -Raw).Trim()
        if ($raw -notmatch '^[0-9a-fA-F]{64}$') {
            return @{ Ok = $false; Reason = "TrustedPolicyAnchorFile does not contain a valid 64-hex SHA-256 hash." }
        }
        return @{ Ok = $true; Sha256 = $raw.ToLowerInvariant(); Source = "anchor_file" }
    }
    if (-not [string]::IsNullOrWhiteSpace($AnchorEnvVar)) {
        $envVal = [Environment]::GetEnvironmentVariable($AnchorEnvVar)
        if (-not [string]::IsNullOrWhiteSpace($envVal) -and $envVal.Trim() -match '^[0-9a-fA-F]{64}$') {
            return @{ Ok = $true; Sha256 = $envVal.Trim().ToLowerInvariant(); Source = "env:$AnchorEnvVar" }
        }
        return @{ Ok = $false; Reason = "Independent trust anchor env var '$AnchorEnvVar' is missing or not a valid 64-hex SHA-256 hash." }
    }
    return @{ Ok = $false; Reason = "No independent policy trust anchor configured." }
}

function Read-AndVerifyTargetPolicy {
    param(
        [Parameter(Mandatory = $true)][string]$PolicyPath,
        [Parameter(Mandatory = $true)][string]$ExpectedSha256
    )
    if ([string]::IsNullOrWhiteSpace($PolicyPath) -or -not (Test-Path -LiteralPath $PolicyPath -PathType Leaf)) {
        return @{ Ok = $false; Reason = "Trusted target policy file does not exist." }
    }
    $item = Get-Item -LiteralPath $PolicyPath -Force
    if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
        return @{ Ok = $false; Reason = "Trusted target policy file must not be a symlink/reparse point." }
    }
    $actualSha = (Get-FileHash -LiteralPath $PolicyPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualSha -ne $ExpectedSha256.ToLowerInvariant()) {
        return @{ Ok = $false; Reason = "Target policy SHA-256 mismatch against independent trust anchor." }
    }
    try { $policy = Get-Content -LiteralPath $PolicyPath -Raw | ConvertFrom-Json }
    catch { return @{ Ok = $false; Reason = "Target policy JSON is malformed." } }
    if (-not $policy.policyId -or -not $policy.version -or $null -eq $policy.approvedTargets -or @($policy.approvedTargets).Count -eq 0) {
        return @{ Ok = $false; Reason = "Target policy missing required policyId/version/approvedTargets entries." }
    }
    if ($policy.ownerApproved -ne $true) {
        return @{ Ok = $false; Reason = "Target policy ownerApproved is not true." }
    }
    return @{ Ok = $true; Policy = $policy; Sha256 = $actualSha }
}

# M0-R05: Full policy field validation including allowedPurpose and destination DB prefix.
function Test-ServerAgainstTrustedPolicy {
    param(
        [Parameter(Mandatory = $true)]$Policy,
        [Parameter(Mandatory = $true)][string]$ObservedServerName,
        [Parameter(Mandatory = $true)][string]$ObservedMachineName,
        [Parameter(Mandatory = $true)][string]$ObservedInstanceName,
        [Parameter(Mandatory = $true)][string]$TargetEnv,
        [Parameter(Mandatory = $true)][string]$Purpose,
        [Parameter(Mandatory = $true)][string]$DestDb
    )
    if ([string]::IsNullOrWhiteSpace($ObservedServerName) -or [string]::IsNullOrWhiteSpace($ObservedMachineName)) {
        return @{ Ok = $false; Reason = "Observed SQL Server identity metadata is incomplete." }
    }
    if ($ObservedServerName -match '(^|[^A-Za-z0-9])(prod|production|live)([^A-Za-z0-9]|$)') {
        return @{ Ok = $false; Reason = "Observed server identity '$ObservedServerName' carries a production marker." }
    }
    foreach ($t in @($Policy.approvedTargets)) {
        if (-not $t.serverName -or -not $t.machineName -or -not $t.instanceName -or -not $t.environment -or -not $t.allowedPurpose) {
            return @{ Ok = $false; Reason = "Policy entry in '$($Policy.policyId)' is missing required identity/purpose fields." }
        }
        $matchAll =
            [string]::Equals([string]$t.serverName, $ObservedServerName.Trim(), [System.StringComparison]::OrdinalIgnoreCase) -and
            [string]::Equals([string]$t.machineName, $ObservedMachineName.Trim(), [System.StringComparison]::OrdinalIgnoreCase) -and
            [string]::Equals([string]$t.instanceName, $ObservedInstanceName.Trim(), [System.StringComparison]::OrdinalIgnoreCase) -and
            [string]::Equals([string]$t.environment, $TargetEnv.Trim(), [System.StringComparison]::OrdinalIgnoreCase) -and
            [string]::Equals([string]$t.allowedPurpose, $Purpose.Trim(), [System.StringComparison]::OrdinalIgnoreCase)
        if ($matchAll) {
            if ($t.PSObject.Properties.Name -contains "allowedDestinationDbPrefix" -and -not [string]::IsNullOrWhiteSpace([string]$t.allowedDestinationDbPrefix)) {
                if (-not $DestDb.StartsWith([string]$t.allowedDestinationDbPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                    return @{ Ok = $false; Reason = "DestinationDatabase '$DestDb' does not match policy prefix '$($t.allowedDestinationDbPrefix)'." }
                }
            }
            return @{ Ok = $true; MatchedTarget = $t }
        }
    }
    return @{ Ok = $false; Reason = "Target server/machine/instance/env/purpose not authorized in policy '$($Policy.policyId)'." }
}

# M0-R02: Longest mount-point match helper for actual destination volume resolution.
function Resolve-MatchingVolumeEntry {
    param(
        [Parameter(Mandatory = $true)][string]$DestinationDir,
        [Parameter(Mandatory = $true)][array]$VolumeStatsRows
    )
    $normDest = $DestinationDir.Trim().Replace('\', '/').TrimEnd('/') + "/"
    $best = $null
    $bestLen = -1
    foreach ($v in $VolumeStatsRows) {
        if ([string]::IsNullOrWhiteSpace($v.MountPoint)) { continue }
        $normMount = $v.MountPoint.Trim().Replace('\', '/').TrimEnd('/') + "/"
        if ($normDest.StartsWith($normMount, [System.StringComparison]::OrdinalIgnoreCase) -and $normMount.Length -gt $bestLen) {
            $best = $v
            $bestLen = $normMount.Length
        }
    }
    if ($null -eq $best) {
        return @{ Ok = $false; Reason = "No SQL Server volume mount point matched destination directory '$DestinationDir'." }
    }
    return @{ Ok = $true; Volume = $best }
}

# M0-R06: Derive expected ordered EF Core migration IDs directly from immutable Git commit SHA.
function Get-ExpectedMigrationsFromGitCommit {
    param(
        [Parameter(Mandatory = $true)][string]$CommitSha,
        [Parameter(Mandatory = $true)][string]$RepoRoot
    )
    if (-not (Test-ExactGitCommitSha $CommitSha)) {
        return @{ Ok = $false; Reason = "ExpectedBaselineSha must be an exact 40-char hexadecimal Git commit SHA." }
    }
    $migPath = "src/RetailFlow.Infrastructure/Persistence/Migrations"
    $rawOutput = & git -C $RepoRoot ls-tree --name-only $CommitSha "$migPath/" 2>&1
    if ($LASTEXITCODE -ne 0) {
        return @{ Ok = $false; Reason = "Unable to list migrations from Git commit '$CommitSha'." }
    }
    $ids = @($rawOutput | ForEach-Object { [System.IO.Path]::GetFileName([string]$_) } |
        Where-Object { $_ -like "*.cs" -and $_ -notlike "*.Designer.cs" -and $_ -notlike "*ModelSnapshot.cs" } |
        ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_) } |
        Sort-Object)
    if ($ids.Count -eq 0) {
        return @{ Ok = $false; Reason = "Git commit '$CommitSha' returned 0 EF Core migration files under '$migPath'." }
    }
    return @{ Ok = $true; MigrationIds = $ids; CommitSha = $CommitSha }
}

# Use shared Test-SqlConnectionPreflight from RestoreSafetyLib.ps1 (F-06).

function Select-BackupHeaderSet {
    param([Parameter(Mandatory = $true)][array]$Headers, [int]$RequestedPosition = 0)
    if ($null -eq $Headers -or $Headers.Count -eq 0) { return @{ Ok = $false; Reason = "RESTORE HEADERONLY returned 0 backup sets." } }
    if ($RequestedPosition -gt 0) {
        $match = @($Headers | Where-Object { $_.Position -eq $RequestedPosition })
        if ($match.Count -ne 1) { return @{ Ok = $false; Reason = "Requested FILE = $RequestedPosition not found ($($Headers.Count) set(s) present)." } }
        return @{ Ok = $true; Header = $match[0] }
    }
    if ($Headers.Count -gt 1) { return @{ Ok = $false; Reason = "Media has $($Headers.Count) backup sets; explicit FILE = n position is required." } }
    return @{ Ok = $true; Header = $Headers[0] }
}

function Test-SingleHeaderIntegrity {
    param(
        [Parameter(Mandatory = $true)][hashtable]$Header,
        [Parameter(Mandatory = $true)][int]$ExpectedBackupType,
        [Parameter(Mandatory = $true)][string]$ExpectedSourceDb,
        [string]$CertName = "",
        [bool]$AllowUnchecksummed = $false,
        [string]$Label = "backup"
    )
    if ($Header.BackupType -ne $ExpectedBackupType) { return @{ Ok = $false; Reason = "$Label BackupType must be $ExpectedBackupType, got $($Header.BackupType)." } }
    if ($Header.DatabaseName -ne $ExpectedSourceDb) { return @{ Ok = $false; Reason = "$Label DatabaseName '$($Header.DatabaseName)' != '$ExpectedSourceDb'." } }
    if ($Header.IsDamaged -or $Header.HasIncompleteMetaData) { return @{ Ok = $false; Reason = "$Label is flagged IsDamaged or HasIncompleteMetaData." } }
    if (-not $AllowUnchecksummed -and -not $Header.HasBackupChecksums) { return @{ Ok = $false; Reason = "$Label lacks backup checksums." } }
    if ([string]::IsNullOrWhiteSpace($Header.FamilyGUID)) { return @{ Ok = $false; Reason = "$Label missing mandatory FamilyGUID." } }
    if ([string]::IsNullOrWhiteSpace($Header.BackupSetGUID)) { return @{ Ok = $false; Reason = "$Label missing mandatory BackupSetGUID." } }
    if ([string]::IsNullOrWhiteSpace($Header.RecoveryForkID)) { return @{ Ok = $false; Reason = "$Label missing mandatory RecoveryForkID." } }
    if ([string]::IsNullOrWhiteSpace($Header.FirstLSN) -or $Header.FirstLSN -eq "0" -or [string]::IsNullOrWhiteSpace($Header.LastLSN) -or $Header.LastLSN -eq "0") {
        return @{ Ok = $false; Reason = "$Label missing mandatory FirstLSN/LastLSN." }
    }
    $encState = Get-BackupEncryptionState -Header $Header
    if (-not $encState.Ok) { return @{ Ok = $false; Reason = "$Label : $($encState.Reason)" } }
    if ($encState.State -eq "Encrypted" -and [string]::IsNullOrWhiteSpace($CertName)) {
        return @{ Ok = $false; IsEncrypted = $true; Reason = "$Label is encrypted ($($encState.Algorithm)/$($encState.EncryptorType)) but ExpectedEncryptionCertName was not provided." }
    }
    return @{ Ok = $true; IsEncrypted = ($encState.State -eq "Encrypted"); EncryptionState = $encState.State }
}

function Test-BackupChainSemantics {
    param(
        [Parameter(Mandatory = $true)][hashtable]$FullHeader,
        [hashtable]$DiffHeader = $null,
        [array]$LogHeaders = @(),
        [Parameter(Mandatory = $true)][string]$ExpectedSourceDb,
        [string]$CertName = "",
        [bool]$AllowUnchecksummed = $false
    )
    $fChk = Test-SingleHeaderIntegrity -Header $FullHeader -ExpectedBackupType 1 -ExpectedSourceDb $ExpectedSourceDb -CertName $CertName -AllowUnchecksummed $AllowUnchecksummed -Label "FULL"
    if (-not $fChk.Ok) { return $fChk }

    $familyGuid = [string]$FullHeader.FamilyGUID
    $currentFork = [string]$FullHeader.RecoveryForkID
    $targetLsn = [decimal]$FullHeader.LastLSN
    $anyEnc = $fChk.IsEncrypted

    if ($null -ne $DiffHeader) {
        $dChk = Test-SingleHeaderIntegrity -Header $DiffHeader -ExpectedBackupType 5 -ExpectedSourceDb $ExpectedSourceDb -CertName $CertName -AllowUnchecksummed $AllowUnchecksummed -Label "DIFF"
        if (-not $dChk.Ok) { return $dChk }
        if ($dChk.IsEncrypted) { $anyEnc = $true }
        if ($FullHeader.IsCopyOnly) { return @{ Ok = $false; Reason = "FULL backup is COPY_ONLY and cannot be a differential base." } }
        if ([string]$DiffHeader.FamilyGUID -ne $familyGuid) { return @{ Ok = $false; Reason = "DIFF FamilyGUID mismatch." } }
        if ([string]$DiffHeader.RecoveryForkID -ne $currentFork) { return @{ Ok = $false; Reason = "DIFF RecoveryForkID mismatch." } }
        if ([string]::IsNullOrWhiteSpace($DiffHeader.DifferentialBaseGUID)) { return @{ Ok = $false; Reason = "DIFF has NULL/empty DifferentialBaseGUID (unsupported multi-based diff)." } }
        if ([string]::IsNullOrWhiteSpace($DiffHeader.DifferentialBaseLSN) -or $DiffHeader.DifferentialBaseLSN -eq "0") { return @{ Ok = $false; Reason = "DIFF missing DifferentialBaseLSN." } }
        if ([string]$DiffHeader.DifferentialBaseGUID -ne [string]$FullHeader.BackupSetGUID) { return @{ Ok = $false; Reason = "DIFF DifferentialBaseGUID does not match FULL BackupSetGUID." } }
        if ([decimal]$DiffHeader.DifferentialBaseLSN -ne [decimal]$FullHeader.FirstLSN) { return @{ Ok = $false; Reason = "DIFF DifferentialBaseLSN does not match FULL FirstLSN." } }
        $targetLsn = [decimal]$DiffHeader.LastLSN
        $currentFork = [string]$DiffHeader.RecoveryForkID
    }

    $idx = 0
    foreach ($log in $LogHeaders) {
        $idx++
        $lChk = Test-SingleHeaderIntegrity -Header $log -ExpectedBackupType 2 -ExpectedSourceDb $ExpectedSourceDb -CertName $CertName -AllowUnchecksummed $AllowUnchecksummed -Label "LOG#$idx"
        if (-not $lChk.Ok) { return $lChk }
        if ($lChk.IsEncrypted) { $anyEnc = $true }
        if ([string]$log.FamilyGUID -ne $familyGuid) { return @{ Ok = $false; Reason = "LOG#$idx FamilyGUID mismatch." } }
        if ([string]$log.FirstRecoveryForkID -ne $currentFork) { return @{ Ok = $false; Reason = "LOG#$idx FirstRecoveryForkID mismatch." } }
        $first = [decimal]$log.FirstLSN; $last = [decimal]$log.LastLSN
        if ($first -gt $last) { return @{ Ok = $false; Reason = "LOG#$idx reversed LSN range." } }
        if (-not ($first -le $targetLsn -and $targetLsn -le $last)) { return @{ Ok = $false; Reason = "LOG#$idx range ($first..$last) does not cover required LSN ($targetLsn)." } }
        $targetLsn = $last
        $currentFork = [string]$log.RecoveryForkID
    }

    return @{ Ok = $true; RecoveredLastLSN = $targetLsn; FamilyGUID = $familyGuid; AnyEncrypted = $anyEnc }
}

function Test-DbccCheckDbOutput {
    param([AllowEmptyCollection()][string[]]$Messages = @(), [Parameter(Mandatory = $true)][string]$ExpectedDatabase)
    if ($null -eq $Messages -or $Messages.Count -eq 0) {
        return @{ Ok = $false; SummaryPresent = $false; SummaryParsed = $false; Reason = "DBCC CHECKDB produced no messages; zero-error integrity cannot be proven." }
    }
    $matchesCol = [regex]::Matches(($Messages -join "`n"), "CHECKDB found\s+(\d+)\s+allocation errors and\s+(\d+)\s+consistency errors in database '([^']+)'\.")
    if ($matchesCol.Count -eq 0) {
        return @{ Ok = $false; SummaryPresent = $false; SummaryParsed = $false; Reason = "Expected 1 DBCC summary line, found 0." }
    }
    if ($matchesCol.Count -ne 1) {
        return @{ Ok = $false; SummaryPresent = $true; SummaryParsed = $false; Reason = "Expected 1 DBCC summary line, found $($matchesCol.Count)." }
    }
    $alloc = [int]$matchesCol[0].Groups[1].Value
    $cons = [int]$matchesCol[0].Groups[2].Value
    $db = $matchesCol[0].Groups[3].Value
    if (-not [string]::Equals($db, $ExpectedDatabase, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; SummaryPresent = $true; SummaryParsed = $true; AllocationErrors = $alloc; ConsistencyErrors = $cons; CheckedDatabase = $db; Reason = "DBCC checked '$db', expected '$ExpectedDatabase'." }
    }
    if ($alloc -ne 0 -or $cons -ne 0) {
        return @{ Ok = $false; SummaryPresent = $true; SummaryParsed = $true; AllocationErrors = $alloc; ConsistencyErrors = $cons; CheckedDatabase = $db; Reason = "DBCC reported $alloc allocation and $cons consistency errors." }
    }
    return @{ Ok = $true; SummaryPresent = $true; SummaryParsed = $true; AllocationErrors = $alloc; ConsistencyErrors = $cons; CheckedDatabase = $db }
}

function Build-RestoreMovePlan {
    param([Parameter(Mandatory = $true)][array]$FileList, [Parameter(Mandatory = $true)][string]$DestinationDb, [Parameter(Mandatory = $true)][string]$DataDirectory, [Parameter(Mandatory = $true)][string]$LogDirectory, [double]$SafetyMargin = 1.15)
    if ($FileList.Count -lt 2) { return @{ Ok = $false; Reason = "RESTORE FILELISTONLY returned fewer than 2 logical files." } }
    if ($SafetyMargin -lt 1.0) { return @{ Ok = $false; Reason = "CapacitySafetyMargin must be >= 1.0." } }
    $moves = @()
    $seen = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
    $dataIdx = 0; $logIdx = 0
    foreach ($f in $FileList) {
        switch ($f.Type) {
            "D" { $dataIdx++; $ext = if ($dataIdx -eq 1) { ".mdf" } else { ".ndf" }; $sep = if ($DataDirectory.Contains("/")) { "/" } else { "\" }; $destDir = $DataDirectory.TrimEnd('\', '/'); $dest = $destDir + $sep + "${DestinationDb}_data_${dataIdx}${ext}" }
            "L" { $logIdx++; $sep = if ($LogDirectory.Contains("/")) { "/" } else { "\" }; $destDir = $LogDirectory.TrimEnd('\', '/'); $dest = $destDir + $sep + "${DestinationDb}_log_${logIdx}.ldf" }
            default { return @{ Ok = $false; Reason = "Unsupported logical file type '$($f.Type)' for '$($f.LogicalName)'." } }
        }
        if (-not $seen.Add($dest)) { return @{ Ok = $false; Reason = "Duplicate destination path: '$dest'." } }
        $sz = [long]$f.Size
        $reqBytes = [long][Math]::Ceiling($sz * $SafetyMargin)
        $moves += @{ LogicalName = $f.LogicalName; Type = $f.Type; Size = $sz; RequiredBytes = $reqBytes; PhysicalDest = $dest; DestinationDir = $destDir }
    }
    $uniqueDirs = @($moves | ForEach-Object { $_.DestinationDir } | Select-Object -Unique)
    return @{ Ok = $true; Moves = $moves; DestinationDirectories = $uniqueDirs }
}

function Test-MigrationHistorySet {
    param([AllowEmptyCollection()][string[]]$ExpectedIds = @(), [AllowEmptyCollection()][string[]]$ObservedIds = @())
    if ($ExpectedIds.Count -eq 0) { return @{ Ok = $false; Reason = "ExpectedMigrationIds must not be empty." } }
    $dupExp = @($ExpectedIds | Group-Object | Where-Object { $_.Count -gt 1 } | ForEach-Object { $_.Name })
    if ($dupExp.Count -gt 0) { return @{ Ok = $false; Reason = "Duplicate expected migration IDs." } }
    $dupObs = @($ObservedIds | Group-Object | Where-Object { $_.Count -gt 1 } | ForEach-Object { $_.Name })
    if ($dupObs.Count -gt 0) { return @{ Ok = $false; Reason = "Duplicate observed migration IDs." } }
    $missing = @($ExpectedIds | Where-Object { $ObservedIds -notcontains $_ })
    $unexpected = @($ObservedIds | Where-Object { $ExpectedIds -notcontains $_ })
    if ($missing.Count -gt 0 -or $unexpected.Count -gt 0) { return @{ Ok = $false; Missing = $missing; Unexpected = $unexpected; Reason = "Migration mismatch (missing=$($missing.Count), unexpected=$($unexpected.Count))." } }
    return @{ Ok = $true }
}

function Load-MicrosoftDataSqlClient {
    param([string]$ExplicitPath)
    if ([System.AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq "Microsoft.Data.SqlClient" }) { return $true }
    $candidates = @()
    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) { $candidates += $ExplicitPath }
    elseif ($env:USERPROFILE) {
        $nugetRoot = Join-Path $env:USERPROFILE ".nuget\packages\microsoft.data.sqlclient"
        if (Test-Path $nugetRoot) {
            $tfm = if ($PSVersionTable.PSEdition -eq "Core") { "net6.0" } else { "net462" }
            $candidates += Get-ChildItem -Path $nugetRoot -Recurse -Filter "Microsoft.Data.SqlClient.dll" -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -like "*\$tfm\*" } | Sort-Object FullName -Descending | Select-Object -ExpandProperty FullName
        }
    }
    foreach ($dll in $candidates) { if (Test-Path -LiteralPath $dll) { Add-Type -Path $dll; return $true } }
    return $false
}

function Invoke-SqlNonQuery {
    param($Connection, [string]$Sql, [hashtable]$Params = @{})
    $cmd = $Connection.CreateCommand(); $cmd.CommandTimeout = $CommandTimeoutSeconds; $cmd.CommandText = $Sql
    try { foreach ($k in $Params.Keys) { [void]$cmd.Parameters.AddWithValue($k, $Params[$k]) }; [void]$cmd.ExecuteNonQuery() } finally { $cmd.Dispose() }
}

function Invoke-SqlScalar {
    param($Connection, [string]$Sql, [hashtable]$Params = @{})
    $cmd = $Connection.CreateCommand(); $cmd.CommandTimeout = $CommandTimeoutSeconds; $cmd.CommandText = $Sql
    try { foreach ($k in $Params.Keys) { [void]$cmd.Parameters.AddWithValue($k, $Params[$k]) }; return $cmd.ExecuteScalar() } finally { $cmd.Dispose() }
}

function Read-AllBackupHeaders {
    param($Connection, [string]$BackupPath)
    $cmd = $Connection.CreateCommand(); $cmd.CommandTimeout = $CommandTimeoutSeconds
    $cmd.CommandText = "RESTORE HEADERONLY FROM DISK = N'$(Escape-SqlStringLiteral $BackupPath)';"
    $reader = $null; $rows = @()
    try {
        $reader = $cmd.ExecuteReader()
        $cols = @{}; for ($i = 0; $i -lt $reader.FieldCount; $i++) { $cols[$reader.GetName($i)] = $i }
        while ($reader.Read()) {
            $g = { param($n, $d) if ($cols.ContainsKey($n) -and -not $reader.IsDBNull($cols[$n])) { return $reader.GetValue($cols[$n]) }; return $d }
            $rows += @{
                DatabaseName = [string](& $g "DatabaseName" ""); BackupSetGUID = [string](& $g "BackupSetGUID" ""); FamilyGUID = [string](& $g "FamilyGUID" "")
                RecoveryForkID = [string](& $g "RecoveryForkID" ""); FirstRecoveryForkID = [string](& $g "FirstRecoveryForkID" ""); ForkPointLSN = [string](& $g "ForkPointLSN" "")
                FirstLSN = [string](& $g "FirstLSN" "0"); LastLSN = [string](& $g "LastLSN" "0"); CheckpointLSN = [string](& $g "CheckpointLSN" "0")
                DifferentialBaseLSN = [string](& $g "DifferentialBaseLSN" "0"); DifferentialBaseGUID = [string](& $g "DifferentialBaseGUID" "")
                DatabaseBackupLSN = [string](& $g "DatabaseBackupLSN" "0"); BackupType = [int](& $g "BackupType" 0)
                BackupFinishDate = [DateTimeOffset](& $g "BackupFinishDate" [DateTimeOffset]::MinValue); BackupSize = [long](& $g "BackupSize" 0)
                Position = [int](& $g "Position" 0); HasBackupChecksums = [bool](& $g "HasBackupChecksums" $false); IsDamaged = [bool](& $g "IsDamaged" $false)
                IsCopyOnly = [bool](& $g "IsCopyOnly" $false); HasIncompleteMetaData = [bool](& $g "HasIncompleteMetaData" $false)
                RecoveryModel = [string](& $g "RecoveryModel" ""); KeyAlgorithm = [string](& $g "KeyAlgorithm" "")
                EncryptorType = [string](& $g "EncryptorType" ""); EncryptorThumbprint = $(
                    if ($cols.ContainsKey("EncryptorThumbprint") -and -not $reader.IsDBNull($cols["EncryptorThumbprint"])) {
                        $rawTp = $reader.GetValue($cols["EncryptorThumbprint"])
                        if ($rawTp -is [byte[]]) {
                            $conv = Convert-ThumbprintBytesToHex -RawValue $rawTp
                            if ($conv.Ok) { $conv.Hex } else { "INVALID_BINARY_LENGTH_$($rawTp.Length)" }
                        } else { "INVALID_RUNTIME_TYPE" }
                    } else { "" }
                )
            }
        }
        return $rows
    } finally { if ($null -ne $reader) { $reader.Close(); $reader.Dispose() }; $cmd.Dispose() }
}

function Read-BackupFileList {
    param($Connection, [string]$BackupPath, [int]$Position)
    $cmd = $Connection.CreateCommand(); $cmd.CommandTimeout = $CommandTimeoutSeconds
    $cmd.CommandText = "RESTORE FILELISTONLY FROM DISK = N'$(Escape-SqlStringLiteral $BackupPath)' WITH FILE = $Position;"
    $reader = $null; $files = @()
    try { $reader = $cmd.ExecuteReader(); while ($reader.Read()) { $files += @{ LogicalName = [string]$reader["LogicalName"]; Type = [string]$reader["Type"]; Size = [long]$reader["Size"] } }; return $files }
    finally { if ($null -ne $reader) { $reader.Close(); $reader.Dispose() }; $cmd.Dispose() }
}

# --- Main Pipeline ---
try {
    if ($RestoreOnly -and $DbccOnly) { Exit-WithCode 10 "invalid_phase_mode" "Cannot specify both -RestoreOnly and -DbccOnly." }
    if ($DbccOnly -and [string]::IsNullOrWhiteSpace($ExpectedRegisteredIdentityJson) -and [string]::IsNullOrWhiteSpace($ExpectedRegisteredIdentityPath)) {
        Exit-WithCode 10 "registered_identity_missing" "-DbccOnly requires -ExpectedRegisteredIdentityPath or -ExpectedRegisteredIdentityJson."
    }
    if (-not (Test-NonProductionEnvironment $TargetEnvironment)) { Exit-WithCode 12 "target_env_rejected" "TargetEnvironment '$TargetEnvironment' rejected." }
    if (-not (Test-SafeSqlIdentifier $DestinationDatabase)) { Exit-WithCode 10 "invalid_destination_name" "Invalid DestinationDatabase identifier." }
    if (Test-ProtectedDatabaseName $DestinationDatabase) { Exit-WithCode 12 "protected_destination_rejected" "Protected DestinationDatabase name rejected." }

    # M0-R04: Independent trust anchor verification
    $anchor = Resolve-TrustedPolicyAnchorSha256 -AnchorEnvVar $TrustedPolicyAnchorEnvVar -AnchorFilePath $TrustedPolicyAnchorFile
    if (-not $anchor.Ok) { Exit-WithCode 12 "policy_trust_anchor_missing" $anchor.Reason }
    $polCheck = Read-AndVerifyTargetPolicy -PolicyPath $TargetPolicyPath -ExpectedSha256 $anchor.Sha256
    if (-not $polCheck.Ok) { Exit-WithCode 12 "target_policy_rejected" $polCheck.Reason }

    if ($OfflinePreflightOnly) {
        Exit-WithCode 0 "offline_preflight_passed" "Offline preflight passed (no SQL connection executed)." @{
            policyId = $polCheck.Policy.policyId; policySha256 = $polCheck.Sha256; anchorSource = $anchor.Source
        }
    }

    # M0-R06: Derive expected migrations directly from Git commit SHA
    $effectiveRepoRoot = if ($RepositoryRoot) { $RepositoryRoot } else { (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path }
    $gitMigs = Get-ExpectedMigrationsFromGitCommit -CommitSha $ExpectedBaselineSha -RepoRoot $effectiveRepoRoot
    if (-not $gitMigs.Ok) { Exit-WithCode 18 "migration_baseline_unavailable" $gitMigs.Reason }
    $expectedMigrationIds = $gitMigs.MigrationIds

    if (-not (Load-MicrosoftDataSqlClient -ExplicitPath $SqlClientAssemblyPath)) { Exit-WithCode 10 "sqlclient_missing" "Microsoft.Data.SqlClient not found." }
    $csCheck = Test-SqlConnectionPreflight -ConnectionString ([Environment]::GetEnvironmentVariable($ConnectionStringEnvVar)) -TargetEnv $TargetEnvironment -AllowLocalDevInsecure ([bool]$AllowLocalDevInsecureTls)
    if (-not $csCheck.Ok) { Exit-WithCode 11 "connection_policy_rejected" $csCheck.Reason }

    $masterConn = New-Object Microsoft.Data.SqlClient.SqlConnection($csCheck.Builder.ConnectionString)
    try {
        try { $masterConn.Open() } catch { Exit-WithCode 15 "sql_connect_failed" "Failed to open SQL Server connection (credentials redacted)." }
        $actualControlDb = [string](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT DB_NAME();")
        if ($actualControlDb.Trim().ToLowerInvariant() -ne "master") { Exit-WithCode 11 "control_db_mismatch" "Actual control DB_NAME() is '$actualControlDb', expected 'master'." }

        $obsServer = [string](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT CAST(ISNULL(SERVERPROPERTY('ServerName'), @@SERVERNAME) AS NVARCHAR(256));")
        $obsMachine = [string](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT CAST(SERVERPROPERTY('MachineName') AS NVARCHAR(256));")
        $obsInstance = [string](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT CAST(ISNULL(SERVERPROPERTY('InstanceName'), 'DEFAULT') AS NVARCHAR(256));")
        $idCheck = Test-ServerAgainstTrustedPolicy -Policy $polCheck.Policy -ObservedServerName $obsServer -ObservedMachineName $obsMachine -ObservedInstanceName $obsInstance -TargetEnv $TargetEnvironment -Purpose $RequestedPurpose -DestDb $DestinationDatabase
        if (-not $idCheck.Ok) { Exit-WithCode 12 "server_identity_rejected" $idCheck.Reason }

        # F-19: Support real DBCC-only phase (skips RESTORE; validates Registered identity handoff BEFORE DBCC!)
        $registeredInput = $null
        if ($DbccOnly) {
            $regRawJson = ""
            if (-not [string]::IsNullOrWhiteSpace($ExpectedRegisteredIdentityPath)) {
                if (-not (Test-Path -LiteralPath $ExpectedRegisteredIdentityPath -PathType Leaf)) {
                    Exit-WithCode 17 "registered_identity_missing" "ExpectedRegisteredIdentityPath '$ExpectedRegisteredIdentityPath' does not exist."
                }
                $regRawJson = Get-Content -LiteralPath $ExpectedRegisteredIdentityPath -Raw -Encoding UTF8
            } else {
                $regRawJson = $ExpectedRegisteredIdentityJson
            }
            try { $registeredInput = $regRawJson | ConvertFrom-Json }
            catch { Exit-WithCode 17 "registered_identity_invalid" "ExpectedRegisteredIdentity JSON is malformed." }
            $reqRunBind = -not [string]::IsNullOrWhiteSpace($RunId)
            $regChk = Test-DatabaseIdentityContract -Identity $registeredInput -ExpectedDatabaseName $DestinationDatabase -ExpectedTargetServerIdentity $obsServer -ExpectedRunId $RunId -RequireRunId:$reqRunBind -Label "ExpectedRegisteredIdentity"
            if (-not $regChk.Ok) {
                Exit-WithCode 17 "registered_identity_invalid" $regChk.Reason
            }
            $dbIdent = Escape-SqlIdentifier $DestinationDatabase
            $restoreStartUtc = $null
            $restoreEndUtc = $null
            $volReport = @{}
        } else {
        $existingDbId = Invoke-SqlScalar -Connection $masterConn -Sql "SELECT DB_ID(@dbName);" -Params @{ "@dbName" = $DestinationDatabase }
        if ($null -ne $existingDbId -and -not ($existingDbId -is [System.DBNull])) { Exit-WithCode 14 "destination_exists" "Destination DB already exists." }

        foreach ($bp in (@($FullBackupPath) + $(if ($DifferentialBackupPath) { @($DifferentialBackupPath) } else { @() }) + $LogBackupPaths)) {
            if ([int](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT file_exists FROM sys.dm_os_file_exists(@p);" -Params @{ "@p" = $bp }) -ne 1) {
                Exit-WithCode 13 "server_backup_inaccessible" "SQL Server cannot access '$bp'."
            }
        }

        $fullSel = Select-BackupHeaderSet -Headers (Read-AllBackupHeaders -Connection $masterConn -BackupPath $FullBackupPath) -RequestedPosition $FullBackupPosition
        if (-not $fullSel.Ok) { Exit-WithCode 13 "full_position_invalid" $fullSel.Reason }
        $fullHeader = $fullSel.Header
        $diffHeader = $null
        if ($DifferentialBackupPath) {
            $diffSel = Select-BackupHeaderSet -Headers (Read-AllBackupHeaders -Connection $masterConn -BackupPath $DifferentialBackupPath) -RequestedPosition $DifferentialBackupPosition
            if (-not $diffSel.Ok) { Exit-WithCode 13 "diff_position_invalid" $diffSel.Reason }
            $diffHeader = $diffSel.Header
        }
        $logHeaders = @()
        for ($i = 0; $i -lt $LogBackupPaths.Count; $i++) {
            $pos = if ($LogBackupPositions.Count -gt 0) { $LogBackupPositions[$i] } else { 0 }
            $lSel = Select-BackupHeaderSet -Headers (Read-AllBackupHeaders -Connection $masterConn -BackupPath $LogBackupPaths[$i]) -RequestedPosition $pos
            if (-not $lSel.Ok) { Exit-WithCode 13 "log_position_invalid" $lSel.Reason }
            $logHeaders += $lSel.Header
        }

        $chain = Test-BackupChainSemantics -FullHeader $fullHeader -DiffHeader $diffHeader -LogHeaders $logHeaders -ExpectedSourceDb $ExpectedSourceDatabase -CertName $ExpectedEncryptionCertName -AllowUnchecksummed ([bool]$AllowUnchecksummedBackup)
        if (-not $chain.Ok) { Exit-WithCode 13 "backup_chain_invalid" $chain.Reason }

        if ($chain.AnyEncrypted) {
            $certCmd = $masterConn.CreateCommand(); $certCmd.CommandTimeout = $CommandTimeoutSeconds
            $certCmd.CommandText = "SELECT pvt_key_encryption_type, pvt_key_encryption_type_desc, CONVERT(VARCHAR(40), thumbprint, 2) AS thumbprint_hex FROM master.sys.certificates WHERE name = @certName;"
            [void]$certCmd.Parameters.AddWithValue("@certName", $ExpectedEncryptionCertName)
            $cr = $certCmd.ExecuteReader()
            $pvtType = ""; $pvtDesc = ""; $installedThumb = ""
            $found = $false
            try { if ($cr.Read()) { $found = $true; $pvtType = [string]$cr["pvt_key_encryption_type"]; $pvtDesc = [string]$cr["pvt_key_encryption_type_desc"]; $installedThumb = [string]$cr["thumbprint_hex"] } }
            finally { $cr.Close(); $cr.Dispose(); $certCmd.Dispose() }
            if (-not $found) { Exit-WithCode 15 "encryption_cert_missing" "Required backup encryption certificate '$ExpectedEncryptionCertName' not found in master.sys.certificates." }
            $pkChk = Test-CertificatePrivateKeyState -PvtKeyEncryptionType $pvtType -PvtKeyEncryptionTypeDesc $pvtDesc
            if (-not $pkChk.Ok) { Exit-WithCode 15 "encryption_key_unavailable" $pkChk.Reason }
            $encHeaders = @($fullHeader) + $(if ($diffHeader) { @($diffHeader) } else { @() }) + $logHeaders
            foreach ($eh in $encHeaders) {
                if ((Get-BackupEncryptionState -Header $eh).State -eq "Encrypted") {
                    $tm = Test-CertificateThumbprintMatch -BackupHeaderThumbprint ([string]$eh.EncryptorThumbprint) -InstalledCertThumbprint $installedThumb
                    if (-not $tm.Ok) { Exit-WithCode 15 "encryption_thumbprint_mismatch" $tm.Reason }
                }
            }
        }

        Invoke-SqlNonQuery -Connection $masterConn -Sql "RESTORE VERIFYONLY FROM DISK = N'$(Escape-SqlStringLiteral $FullBackupPath)' WITH FILE = $($fullHeader.Position), CHECKSUM;"
        if ($diffHeader) { Invoke-SqlNonQuery -Connection $masterConn -Sql "RESTORE VERIFYONLY FROM DISK = N'$(Escape-SqlStringLiteral $DifferentialBackupPath)' WITH FILE = $($diffHeader.Position), CHECKSUM;" }
        for ($i = 0; $i -lt $LogBackupPaths.Count; $i++) { Invoke-SqlNonQuery -Connection $masterConn -Sql "RESTORE VERIFYONLY FROM DISK = N'$(Escape-SqlStringLiteral $LogBackupPaths[$i])' WITH FILE = $($logHeaders[$i].Position), CHECKSUM;" }

        $dataDir = if ($RestoreDataDirectory) { $RestoreDataDirectory } else { [string](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS NVARCHAR(4000));") }
        $logDir  = if ($RestoreLogDirectory)  { $RestoreLogDirectory }  else { [string](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS NVARCHAR(4000));") }
        $plan = Build-RestoreMovePlan -FileList (Read-BackupFileList -Connection $masterConn -BackupPath $FullBackupPath -Position $fullHeader.Position) -DestinationDb $DestinationDatabase -DataDirectory $dataDir -LogDirectory $logDir -SafetyMargin $CapacitySafetyMargin
        if (-not $plan.Ok) { Exit-WithCode 13 "move_plan_rejected" $plan.Reason }

        foreach ($m in $plan.Moves) {
            if ([int](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT file_exists FROM sys.dm_os_file_exists(@p);" -Params @{ "@p" = $m.PhysicalDest }) -eq 1) {
                Exit-WithCode 14 "destination_file_collision" "Target OS file '$($m.PhysicalDest)' already exists."
            }
        }

        # M0-R02 / F-14: Cross-platform physical volume identity resolution & aggregate capacity check
        $hostPlatform = [string](Invoke-SqlScalar -Connection $masterConn -Sql "SELECT CAST(host_platform AS NVARCHAR(32)) FROM sys.dm_os_host_info;")
        $resolvedByDir = @{}
        if ($hostPlatform -match 'Linux') {
            if ([string]::IsNullOrWhiteSpace($LinuxContainerName)) {
                Exit-WithCode 15 "linux_capacity_probe_missing" "SQL Server runs on Linux where dm_os_volume_stats.volume_mount_point is NULL; supply -LinuxContainerName for isolated container df probe."
            }
            if ($TargetEnvironment.Trim().Equals("DisposableIntegration", [System.StringComparison]::OrdinalIgnoreCase)) {
                $polStrict = Test-DisposableIntegrationPolicy -TargetEntry $idCheck.MatchedTarget
                if (-not $polStrict.Ok) { Exit-WithCode 15 "disposable_policy_incomplete" $polStrict.Reason }
            }
            $ctxName = (& docker context show 2>&1).Trim()
            if ($LASTEXITCODE -ne 0) { Exit-WithCode 15 "docker_context_failed" "Failed to query active Docker context." }
            $ctxEp = (& docker context inspect $ctxName --format '{{.Endpoints.docker.Host}}' 2>&1).Trim()
            if ($LASTEXITCODE -ne 0) { Exit-WithCode 15 "docker_context_inspect_failed" "Failed to inspect Docker context '$ctxName'." }
            $approvedCtx = if ($idCheck.MatchedTarget.PSObject.Properties.Name -contains "approvedDockerContext") { [string]$idCheck.MatchedTarget.approvedDockerContext } else { "" }
            $ctxChk = Test-DockerContextLocal -ContextName $ctxName -DockerEndpoint $ctxEp -ApprovedContextName $approvedCtx
            if (-not $ctxChk.Ok) { Exit-WithCode 15 "docker_context_rejected" $ctxChk.Reason }

            $inspectJson = (& docker inspect $LinuxContainerName 2>&1) -join "`n"
            if ($LASTEXITCODE -ne 0) { Exit-WithCode 15 "docker_inspect_failed" "Failed to inspect Linux container '$LinuxContainerName'." }
            $inspectObj = ($inspectJson | ConvertFrom-Json)[0]
            $imgInspectObj = $null
            if ($inspectObj.Image) {
                $imgJson = (& docker image inspect ([string]$inspectObj.Image) 2>&1) -join "`n"
                if ($LASTEXITCODE -eq 0) { $imgInspectObj = ($imgJson | ConvertFrom-Json)[0] }
            }
            $approvedDigests = @()
            if ($idCheck.MatchedTarget.PSObject.Properties.Name -contains "approvedImageDigests" -and $null -ne $idCheck.MatchedTarget.approvedImageDigests) {
                $approvedDigests = @($idCheck.MatchedTarget.approvedImageDigests)
            }
            $expectedArch = if ($idCheck.MatchedTarget.PSObject.Properties.Name -contains "expectedArchitecture") { [string]$idCheck.MatchedTarget.expectedArchitecture } else { "" }
            $expectedOs = if ($idCheck.MatchedTarget.PSObject.Properties.Name -contains "expectedOs") { [string]$idCheck.MatchedTarget.expectedOs } else { "linux" }
            $expectedPort = if ($idCheck.MatchedTarget.PSObject.Properties.Name -contains "expectedHostPort" -and $idCheck.MatchedTarget.expectedHostPort) { [int]$idCheck.MatchedTarget.expectedHostPort } else { 0 }
            $cidCheck = Test-DockerContainerIdentity -InspectObj $inspectObj -ExpectedSqlMachineName $obsMachine -ApprovedImageDigests $approvedDigests -ImageInspectObj $imgInspectObj -ExpectedHostPort $expectedPort -ExpectedArchitecture $expectedArch -ExpectedOs $expectedOs
            if (-not $cidCheck.Ok) { Exit-WithCode 15 "docker_identity_rejected" $cidCheck.Reason }
            $verifiedContainerId = $cidCheck.ContainerId
            foreach ($dir in $plan.DestinationDirectories) {
                $dfOut = @(& docker exec $verifiedContainerId df -PB1 -- $dir 2>&1)
                if ($LASTEXITCODE -ne 0) { Exit-WithCode 15 "linux_capacity_probe_failed" "Container df probe failed for '$dir'." }
                $parsed = Parse-LinuxDfAvailableBytes -DfLines $dfOut
                if (-not $parsed.Ok) { Exit-WithCode 15 "linux_capacity_parse_failed" $parsed.Reason }
                $resolvedByDir[$dir] = @{ VolumeId = $parsed.DeviceId; MountPoint = $parsed.MountPoint; AvailableBytes = [long]$parsed.AvailableBytes; Platform = "Linux" }
            }
        } else {
            $volCmd = $masterConn.CreateCommand(); $volCmd.CommandTimeout = $CommandTimeoutSeconds
            $volCmd.CommandText = "SELECT DISTINCT vs.volume_id, vs.volume_mount_point, vs.available_bytes FROM sys.master_files mf CROSS APPLY sys.dm_os_volume_stats(mf.database_id, mf.file_id) vs;"
            $volRows = @(); $vr = $volCmd.ExecuteReader()
            try { while ($vr.Read()) { if (-not $vr.IsDBNull(1)) { $volRows += @{ VolumeId = if (-not $vr.IsDBNull(0)) { [string]$vr["volume_id"] } else { "" }; MountPoint = [string]$vr["volume_mount_point"]; AvailableBytes = [long]$vr["available_bytes"] } } } } finally { $vr.Close(); $vr.Dispose(); $volCmd.Dispose() }
            foreach ($dir in $plan.DestinationDirectories) {
                $match = Resolve-MatchingVolumeEntry -DestinationDir $dir -VolumeStatsRows $volRows
                if (-not $match.Ok) { Exit-WithCode 15 "volume_resolution_failed" $match.Reason }
                $mp = [string]$match.Volume.MountPoint
                if ([string]::IsNullOrWhiteSpace([string]$match.Volume.VolumeId)) {
                    Exit-WithCode 15 "volume_identity_unknown" "Storage capacity identity (volume_id) is NULL/empty for mount '$mp'; refusing to fall back to mount-point string."
                }
                $vid = ([string]$match.Volume.VolumeId).Trim().ToUpperInvariant()
                $resolvedByDir[$dir] = @{ VolumeId = $vid; MountPoint = $mp; AvailableBytes = [long]$match.Volume.AvailableBytes; Platform = "Windows" }
            }
        }
        $capResult = Aggregate-CapacityByPhysicalVolume -FileMoves $plan.Moves -ResolvedVolumesByDir $resolvedByDir -SafetyMargin $CapacitySafetyMargin
        if (-not $capResult.Ok) { Exit-WithCode 15 "insufficient_capacity" $capResult.Reason }
        $volReport = $capResult.Volumes

        $moveSql = ($plan.Moves | ForEach-Object { "MOVE N'$(Escape-SqlStringLiteral $_.LogicalName)' TO N'$(Escape-SqlStringLiteral $_.PhysicalDest)'" }) -join ", "
        $dbIdent = Escape-SqlIdentifier $DestinationDatabase
        $restoreStartUtc = [DateTimeOffset]::UtcNow
        $fullRec = if ($diffHeader -or $logHeaders.Count -gt 0) { "NORECOVERY" } else { "RECOVERY" }
        Invoke-SqlNonQuery -Connection $masterConn -Sql "RESTORE DATABASE $dbIdent FROM DISK = N'$(Escape-SqlStringLiteral $FullBackupPath)' WITH FILE = $($fullHeader.Position), $moveSql, CHECKSUM, $fullRec;"
        if ($diffHeader) {
            $diffRec = if ($logHeaders.Count -gt 0) { "NORECOVERY" } else { "RECOVERY" }
            Invoke-SqlNonQuery -Connection $masterConn -Sql "RESTORE DATABASE $dbIdent FROM DISK = N'$(Escape-SqlStringLiteral $DifferentialBackupPath)' WITH FILE = $($diffHeader.Position), CHECKSUM, $diffRec;"
        }
        for ($i = 0; $i -lt $LogBackupPaths.Count; $i++) {
            $logRec = if ($i -eq ($LogBackupPaths.Count - 1)) { "RECOVERY" } else { "NORECOVERY" }
            Invoke-SqlNonQuery -Connection $masterConn -Sql "RESTORE LOG $dbIdent FROM DISK = N'$(Escape-SqlStringLiteral $LogBackupPaths[$i])' WITH FILE = $($logHeaders[$i].Position), CHECKSUM, $logRec;"
        }
        $restoreEndUtc = [DateTimeOffset]::UtcNow
        } # end if (-not $DbccOnly)

        # F-19: Support RestoreOnly (emits RESTORE_READY) so Parent registers identity BEFORE DBCC starts
        if ($RestoreOnly) {
            Exit-WithCode 0 "restore_ready" "RESTORE_READY: database restored; awaiting Parent ownership verification and identity registration before DBCC phase." @{
                runId = $RunId
                controlDatabase = $actualControlDb; observedServer = $obsServer; policyId = $polCheck.Policy.policyId
                policySha256 = $polCheck.Sha256; expectedBaselineSha = $gitMigs.CommitSha
                restoreStartUtc = $restoreStartUtc.ToString("o"); restoreCompleteUtc = $restoreEndUtc.ToString("o")
                volumeCapacity = $volReport
            }
        }

        # F-19: Capture Pre-DBCC database identity INSIDE this child process immediately before DBCC CHECKDB
        $preDbccCmd = $masterConn.CreateCommand(); $preDbccCmd.CommandTimeout = $CommandTimeoutSeconds
        $preDbccCmd.CommandText = "SELECT d.name AS DatabaseName, d.database_id AS DatabaseId, drs.database_guid AS DatabaseGuid, drs.family_guid AS FamilyGuid, drs.recovery_fork_guid AS RecoveryForkGuid, d.state_desc AS DatabaseState FROM sys.databases AS d INNER JOIN sys.database_recovery_status AS drs ON drs.database_id = d.database_id WHERE d.name = @db;"
        [void]$preDbccCmd.Parameters.Add("@db", [System.Data.SqlDbType]::NVarChar, 128)
        $preDbccCmd.Parameters["@db"].Value = $DestinationDatabase
        $preDbccIdentity = $null
        $pr = $preDbccCmd.ExecuteReader()
        try {
            if (-not $pr.Read()) { Exit-WithCode 17 "pre_dbcc_identity_missing" "Pre-DBCC database identity not found for '$DestinationDatabase'." }
            $preDbccIdentity = [ordered]@{
                RunId                = $RunId
                DatabaseName         = [string]$pr["DatabaseName"]
                DatabaseId           = [int]$pr["DatabaseId"]
                DatabaseGuid         = [string]$pr["DatabaseGuid"]
                FamilyGuid           = [string]$pr["FamilyGuid"]
                RecoveryForkGuid     = [string]$pr["RecoveryForkGuid"]
                DatabaseState        = [string]$pr["DatabaseState"]
                TargetServerIdentity = $obsServer
                CapturedUtc          = [DateTimeOffset]::UtcNow.ToString("o")
            }
        } finally { $pr.Close(); $pr.Dispose(); $preDbccCmd.Dispose() }
        $reqRunBindPre = -not [string]::IsNullOrWhiteSpace($RunId)
        $preChk = Test-DatabaseIdentityContract -Identity $preDbccIdentity -ExpectedDatabaseName $DestinationDatabase -ExpectedTargetServerIdentity $obsServer -ExpectedRunId $RunId -RequireRunId:$reqRunBindPre -Label "PreDbccIdentity"
        if (-not $preChk.Ok) {
            Exit-WithCode 17 "pre_dbcc_identity_invalid" $preChk.Reason
        }

        if ($null -ne $registeredInput) {
            $regPreChk = Test-DatabaseIdentityContract -Identity $registeredInput -CompareTo $preDbccIdentity -ExpectedDatabaseName $DestinationDatabase -ExpectedTargetServerIdentity $obsServer -ExpectedRunId $RunId -RequireRunId:$reqRunBindPre -Label "Registered" -CompareLabel "Pre"
            if (-not $regPreChk.Ok) {
                Exit-WithCode 17 "dbcc_pre_identity_mismatch" "Child Pre-DBCC identity does not match Parent-registered identity; aborting before DBCC: $($regPreChk.Reason)"
            }
        }

        $dbccMessages = New-Object System.Collections.Generic.List[object]
        $sqlExceptionOccurred = $false
        $sqlExceptionDetails = @()
        $sqlCommandAttempted = $false
        $sqlCommandCompleted = $false
        $infoHandler = [Microsoft.Data.SqlClient.SqlInfoMessageEventHandler]{
            param($s, $e)
            if ($e.Errors -and $e.Errors.Count -gt 0) {
                foreach ($err in $e.Errors) {
                    $dbccMessages.Add([ordered]@{ Sequence = ($dbccMessages.Count + 1); Number = [int]$err.Number; Class = [int]$err.Class; State = [int]$err.State; Procedure = [string]$err.Procedure; LineNumber = [int]$err.LineNumber; Message = [string]$err.Message }) | Out-Null
                }
            } elseif ($e.Message) {
                $dbccMessages.Add([ordered]@{ Sequence = ($dbccMessages.Count + 1); Number = 0; Class = 0; State = 0; Procedure = ""; LineNumber = 0; Message = [string]$e.Message }) | Out-Null
            }
        }
        $dbccStartUtc = [DateTimeOffset]::UtcNow
        $masterConn.add_InfoMessage($infoHandler)
        try {
            $sqlCommandAttempted = $true
            Invoke-SqlNonQuery -Connection $masterConn -Sql "SET LANGUAGE us_english; DBCC CHECKDB ($dbIdent) WITH ALL_ERRORMSGS;"
            $sqlCommandCompleted = $true
        }
        catch [Microsoft.Data.SqlClient.SqlException] {
            $sqlExceptionOccurred = $true
            $sqlExceptionDetails = @($_.Exception.Errors | ForEach-Object { [ordered]@{ Number = [int]$_.Number; Class = [int]$_.Class; State = [int]$_.State; Message = [string]$_.Message } })
            Exit-WithCode 17 "dbcc_sql_exception" "DBCC CHECKDB raised SqlException on '$DestinationDatabase'. Restored DB preserved." @{
                sqlCommandAttempted = $sqlCommandAttempted; sqlCommandCompleted = $false
                sqlExceptionOccurred = $true; sqlExceptionDetails = $sqlExceptionDetails
                sqlInfoMessages = @($dbccMessages); preDbccIdentity = $preDbccIdentity
            }
        }
        catch {
            Exit-WithCode 17 "dbcc_execution_failed" "DBCC CHECKDB threw an exception on '$DestinationDatabase'. Restored DB preserved." @{
                sqlCommandAttempted = $sqlCommandAttempted; sqlCommandCompleted = $false
                sqlExceptionOccurred = $false; preDbccIdentity = $preDbccIdentity
            }
        }
        finally { $masterConn.remove_InfoMessage($infoHandler) }
        $dbccEndUtc = [DateTimeOffset]::UtcNow

        # F-19: Capture Post-DBCC database identity on the SAME open connection (fail closed if lost)
        if ($masterConn.State -ne [System.Data.ConnectionState]::Open) {
            Exit-WithCode 17 "dbcc_connection_binding_lost" "SQL connection closed during DBCC CHECKDB; refusing to reconnect or claim continuous identity binding." @{
                sqlCommandAttempted = $sqlCommandAttempted; sqlCommandCompleted = $sqlCommandCompleted
                sqlExceptionOccurred = $sqlExceptionOccurred; preDbccIdentity = $preDbccIdentity
            }
        }
        $postDbccCmd = $masterConn.CreateCommand(); $postDbccCmd.CommandTimeout = $CommandTimeoutSeconds
        $postDbccCmd.CommandText = "SELECT d.name AS DatabaseName, d.database_id AS DatabaseId, drs.database_guid AS DatabaseGuid, drs.family_guid AS FamilyGuid, drs.recovery_fork_guid AS RecoveryForkGuid, d.state_desc AS DatabaseState FROM sys.databases AS d INNER JOIN sys.database_recovery_status AS drs ON drs.database_id = d.database_id WHERE d.name = @db;"
        [void]$postDbccCmd.Parameters.Add("@db", [System.Data.SqlDbType]::NVarChar, 128)
        $postDbccCmd.Parameters["@db"].Value = $DestinationDatabase
        $postDbccIdentity = $null
        $por = $postDbccCmd.ExecuteReader()
        try {
            if (-not $por.Read()) { Exit-WithCode 17 "post_dbcc_identity_missing" "Post-DBCC database identity not found for '$DestinationDatabase'." }
            $postDbccIdentity = [ordered]@{
                RunId                = $RunId
                DatabaseName         = [string]$por["DatabaseName"]
                DatabaseId           = [int]$por["DatabaseId"]
                DatabaseGuid         = [string]$por["DatabaseGuid"]
                FamilyGuid           = [string]$por["FamilyGuid"]
                RecoveryForkGuid     = [string]$por["RecoveryForkGuid"]
                DatabaseState        = [string]$por["DatabaseState"]
                TargetServerIdentity = $obsServer
                CapturedUtc          = [DateTimeOffset]::UtcNow.ToString("o")
            }
        } finally { $por.Close(); $por.Dispose(); $postDbccCmd.Dispose() }
        $prePostChk = Test-DatabaseIdentityContract -Identity $preDbccIdentity -CompareTo $postDbccIdentity -ExpectedDatabaseName $DestinationDatabase -ExpectedTargetServerIdentity $obsServer -ExpectedRunId $RunId -RequireRunId:$reqRunBindPre -Label "Pre" -CompareLabel "Post"
        if (-not $prePostChk.Ok) {
            Exit-WithCode 17 "dbcc_database_identity_changed" "Database identity changed across DBCC CHECKDB execution on '$DestinationDatabase': $($prePostChk.Reason)"
        }

        $dbccMsgStrings = @($dbccMessages | ForEach-Object { [string]$_.Message })
        $dbccRes = Test-DbccCheckDbOutput -Messages $dbccMsgStrings -ExpectedDatabase $DestinationDatabase
        if (-not $dbccRes.Ok) {
            Exit-WithCode 17 "dbcc_verification_failed" $dbccRes.Reason @{
                runId = $RunId; targetServerIdentity = $obsServer
                dbccMessages = @($dbccMessages); sqlInfoMessages = @($dbccMessages)
                sqlCommandAttempted = $sqlCommandAttempted; sqlCommandCompleted = $sqlCommandCompleted
                sqlExceptionOccurred = $sqlExceptionOccurred; sqlExceptionDetails = $sqlExceptionDetails
                dbccSummaryPresent = [bool]$dbccRes.SummaryPresent; dbccSummaryParsed = [bool]$dbccRes.SummaryParsed
                dbccDatabaseName = if ($dbccRes.ContainsKey("CheckedDatabase")) { [string]$dbccRes.CheckedDatabase } else { "" }
                dbccAllocationErrors = if ($dbccRes.ContainsKey("AllocationErrors")) { [int]$dbccRes.AllocationErrors } else { $null }
                dbccConsistencyErrors = if ($dbccRes.ContainsKey("ConsistencyErrors")) { [int]$dbccRes.ConsistencyErrors } else { $null }
                dbccSucceeded = $false
                preDbccIdentity = $preDbccIdentity; postDbccIdentity = $postDbccIdentity
                sessionLanguage = "us_english"
            }
        }

        $dstBuilder = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($csCheck.Builder.ConnectionString)
        $dstBuilder.InitialCatalog = $DestinationDatabase
        $dstConn = New-Object Microsoft.Data.SqlClient.SqlConnection($dstBuilder.ConnectionString)
        try {
            $dstConn.Open()
            $tableCount = [int](Invoke-SqlScalar -Connection $dstConn -Sql "SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped = 0;")
            if ($tableCount -lt $MinimumExpectedTables) { Exit-WithCode 18 "schema_table_count_low" "Expected >= $MinimumExpectedTables tables, found $tableCount." }
            $mc = $dstConn.CreateCommand(); $mc.CommandTimeout = $CommandTimeoutSeconds
            $mc.CommandText = "SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;"
            $mr = $mc.ExecuteReader(); $observedMigs = @()
            try { while ($mr.Read()) { $observedMigs += [string]$mr["MigrationId"] } } finally { $mr.Close(); $mr.Dispose(); $mc.Dispose() }
            $migCheck = Test-MigrationHistorySet -ExpectedIds $expectedMigrationIds -ObservedIds $observedMigs
            if (-not $migCheck.Ok) { Exit-WithCode 18 "migration_history_mismatch" $migCheck.Reason @{ missing = $migCheck.Missing; unexpected = $migCheck.Unexpected } }

            Exit-WithCode 0 "restore_drill_passed" "Isolated real-backup restore drill, DBCC CHECKDB zero-error verification, and Git-derived migration baseline match PASSED." @{
                runId = $RunId; targetServerIdentity = $obsServer
                controlDatabase = $actualControlDb; observedServer = $obsServer; policyId = $polCheck.Policy.policyId
                policySha256 = $polCheck.Sha256; anchorSource = $anchor.Source; expectedBaselineSha = $gitMigs.CommitSha
                fullBackupFinishUtc = if (-not $DbccOnly -and $null -ne $fullHeader) { $fullHeader.BackupFinishDate.ToString("o") } else { $null }
                differentialBackupFinishUtc = if (-not $DbccOnly -and $diffHeader) { $diffHeader.BackupFinishDate.ToString("o") } else { $null }
                lastAppliedLogFinishUtc = if (-not $DbccOnly -and $logHeaders.Count -gt 0) { $logHeaders[-1].BackupFinishDate.ToString("o") } else { $null }
                lastAppliedBackupLsn = if (-not $DbccOnly -and $null -ne $chain) { [string]$chain.RecoveredLastLSN } else { $null }
                restoreStartUtc = if ($null -ne $restoreStartUtc) { $restoreStartUtc.ToString("o") } else { $null }
                restoreCompleteUtc = if ($null -ne $restoreEndUtc) { $restoreEndUtc.ToString("o") } else { $null }
                dbccStartUtc = $dbccStartUtc.ToString("o"); dbccCompleteUtc = $dbccEndUtc.ToString("o")
                sqlCommandAttempted = $sqlCommandAttempted; sqlCommandCompleted = $sqlCommandCompleted
                sqlExceptionOccurred = $sqlExceptionOccurred; sqlExceptionDetails = $sqlExceptionDetails
                sqlInfoMessages = @($dbccMessages)
                dbccSummaryPresent = [bool]$dbccRes.SummaryPresent; dbccSummaryParsed = [bool]$dbccRes.SummaryParsed
                dbccDatabaseName = [string]$dbccRes.CheckedDatabase
                dbccAllocationErrors = [int]$dbccRes.AllocationErrors; dbccConsistencyErrors = [int]$dbccRes.ConsistencyErrors
                dbccSucceeded = $true
                preDbccIdentity = $preDbccIdentity; postDbccIdentity = $postDbccIdentity
                sessionLanguage = "us_english"
                volumeCapacity = $volReport
                tableCount = $tableCount; appliedMigrationCount = $observedMigs.Count
            }
        } finally { $dstConn.Dispose() }
    } finally { $masterConn.Dispose() }
}
catch {
    Exit-WithCode 99 "unhandled_exception" "Unexpected failure ($($_.Exception.GetType().Name)). Connection details redacted; any partial database preserved." @{
        exceptionType = $_.Exception.GetType().FullName
    }
}
