<#
.SYNOPSIS
    RetailFlow M0.3 Disposable SQL Server 2022 Integration Test Harness
    (M0.3 Independent Review Remediation — F-10..F-20).
.DESCRIPTION
    Executes strict TLS, trust-anchor, master DB_NAME(), mandatory policy schema, SQL Server 2022,
    Docker context/override/image-digest/OS/arch/port authenticity, SQL endpoint challenge handshake,
    and ALL-resource collision preflight BEFORE any mutation.
    Enforces:
      - Authoritative 22-scenario state machine & Resolve-M03FinalStatus (F-10).
      - Source marker absence check & restored-DB sp_updateextendedproperty reconciliation (F-11).
      - Strict DB & file ownership state machines (F-12, F-13).
      - Sequenced durable events.jsonl journal, Test-JournalIntegrity, and verified immutable completion-receipt.json (F-16).
      - Policy-bound CERTIFICATE encryption + negative matrix + executable invalid-encryptor check (F-17).
      - Actual data recovery verification at FULL, FULL+DIFF, FULL+DIFF+LOG, and multi-set FILE=2 (F-19).
      - Exact destination collision sentinel with before/after SHA-256 verification (Section 16).
      - Strict ownership-verified per-file/DB cleanup with post-delete existence checks (F-20).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ConnectionStringEnvVar,
    [Parameter(Mandatory = $true)][string]$TargetPolicyPath,
    [string]$TrustedPolicyAnchorEnvVar = "RETAILFLOW_TRUSTED_POLICY_SHA256",
    [string]$TrustedPolicyAnchorFile = "",
    [Parameter(Mandatory = $true)][string]$SqlServerBackupRoot,
    [Parameter(Mandatory = $true)][string]$ExpectedBaselineSha,
    [Parameter(Mandatory = $true)][string]$EvidenceOutputPath,
    [string]$TargetEnvironment = "DisposableIntegration",
    [string]$RequestedPurpose = "M0.3-Disposable-Integration",
    [string]$LinuxContainerName = "",
    [string]$EncryptionCertName = "",
    [string]$NoPrivateKeyCertName = "",
    [string]$WrongThumbprintCertName = "",
    [string]$SqlClientAssemblyPath = ""
)
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

. (Join-Path $PSScriptRoot "RestoreSafetyLib.ps1")
$drillScript = Join-Path $PSScriptRoot "Invoke-SqlRestoreDrill.ps1"
$psExe = (Get-Process -Id $PID).Path

if (-not ([System.AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq "Microsoft.Data.SqlClient" })) {
    if ($SqlClientAssemblyPath -and (Test-Path -LiteralPath $SqlClientAssemblyPath)) { Add-Type -Path $SqlClientAssemblyPath }
    else { throw "Supply -SqlClientAssemblyPath pointing to Microsoft.Data.SqlClient.dll." }
}

$runId = [Guid]::NewGuid().ToString("N")
$startedUtc = [DateTimeOffset]::UtcNow
$isLinuxPath = $SqlServerBackupRoot.Contains("/")
$sep = if ($isLinuxPath) { "/" } else { "\" }
$runDir = $SqlServerBackupRoot.TrimEnd('\', '/') + "${sep}retailflow-m0.3${sep}$runId"
$ownerMarkerFile = "${runDir}${sep}.run-owner"

$evRoot = Split-Path -Parent $EvidenceOutputPath
if (-not $evRoot) { $evRoot = $env:TEMP }
$runEvDir = Join-Path $evRoot $runId
$scenariosDir = Join-Path $runEvDir "scenarios"
$procLogsDir = Join-Path $runEvDir "process-logs"
$diagDir = Join-Path $runEvDir "resource-diagnostics"
$journalPath = Join-Path $runEvDir "events.jsonl"
$candidateManifestPath = Join-Path $runEvDir "candidate-manifest.json"
$scenarioRegistryPath = Join-Path $runEvDir "scenario-registry.json"
$executionResultPath = Join-Path $runEvDir "execution-result.json"
$receiptPath = Join-Path $runEvDir "completion-receipt.json"
$manifestPath = if (Test-Path -LiteralPath $EvidenceOutputPath -PathType Container) { Join-Path $runEvDir "manifest.json" } else { $EvidenceOutputPath }

$scenarioRegistry = New-M03ScenarioRegistry
$dbResources = New-Object System.Collections.Generic.List[hashtable]
$fileResources = New-Object System.Collections.Generic.List[hashtable]
$orphanedResources = New-Object System.Collections.Generic.List[hashtable]
$script:journalSeq = 0
$script:evidencePubFailures = 0

$manifest = [ordered]@{
    schemaVersion                  = "3.0"
    evidenceCategory               = "SQL_INTEGRATION"
    migrationFixtureClassification = "SYNTHETIC_MIGRATION_FIXTURE"
    runId                          = $runId
    repositoryName                 = "ayhm325/RetailFlow"
    expectedBaselineSha            = $ExpectedBaselineSha
    targetEnvironment              = $TargetEnvironment
    requestedPurpose               = $RequestedPurpose
    runBackupDirectory             = $runDir
    evidenceDirectory              = $runEvDir
    journalPath                    = $journalPath
    completionReceiptPath          = $receiptPath
    startedUtc                     = $startedUtc.ToString("o")
    completedUtc                   = ""
    dockerContext                  = ""
    verifiedContainerId            = ""
    verifiedImageDigest            = ""
    endpointChallengeVerified      = $false
    sqlServerVersion               = ""
    observedServer                 = ""
    policyId                       = ""
    policySha256                   = ""
    scenarios                      = @()
    databases                      = @()
    files                          = @()
    orphanedResources              = @()
    finalStatus                    = "RUNNING"
    finalStatusReasons             = @()
}

function Next-JournalSeq {
    $script:journalSeq++
    return $script:journalSeq
}

function Sync-ManifestAndPublish([switch]$AllowSameRunReplace) {
    $manifest.scenarios = @($scenarioRegistry)
    $manifest.databases = @($dbResources)
    $manifest.files = @($fileResources)
    $manifest.orphanedResources = @($orphanedResources)
    $pub = Publish-EvidenceAtomicNoOverwrite -DestinationPath $manifestPath -EvidenceObject $manifest -RunId $runId -AllowSameRunReplace:$AllowSameRunReplace
    if (-not $pub.Ok) {
        $script:evidencePubFailures++
        Write-Warning "Evidence publication failed: $($pub.Reason)"
        return $false
    }
    return $true
}

function Record-DbTransition($Entry, [string]$NewState, [string]$Operation, [string]$Result, [string]$ScenarioId = "", [string]$CreatedUtc = "", [string]$RestoreCreatedUtc = "", [string]$OwnershipMarkerStatus = "", [string]$CleanupStatus = "", [string]$CleanupError = "") {
    $tx = Update-DatabaseResourceManifest -Entry $Entry -NewState $NewState -CreatedUtc $CreatedUtc -RestoreCreatedUtc $RestoreCreatedUtc -OwnershipMarkerStatus $OwnershipMarkerStatus -CleanupStatus $CleanupStatus -CleanupError $CleanupError
    [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -SequenceNumber (Next-JournalSeq) -ScenarioId $ScenarioId -ResourceType "Database" -ResourceId $Entry.databaseName -PreviousState $tx.PreviousState -NewState $tx.NewState -Operation $Operation -Result $Result -Details @{ role = $Entry.resourceRole; isSentinel = $Entry.isSentinel })
    if (-not (Sync-ManifestAndPublish -AllowSameRunReplace)) { $script:unexpectedFailures++ }
}

function Record-FileTransition($Entry, [string]$NewState, [string]$Operation, [string]$Result, [string]$ScenarioId = "", $SizeBytes = $null, [string]$Sha256 = "", $BackupSetMetadata = $null, [bool]$SetOwnershipVerified = $false, [string]$CleanupStatus = "", [string]$CleanupError = "") {
    $tx = Update-BackupFileResourceManifest -Entry $Entry -NewState $NewState -SizeBytes $SizeBytes -Sha256 $Sha256 -BackupSetMetadata $BackupSetMetadata -SetOwnershipVerified:$SetOwnershipVerified -CleanupStatus $CleanupStatus -CleanupError $CleanupError
    [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -SequenceNumber (Next-JournalSeq) -ScenarioId $ScenarioId -ResourceType "BackupFile" -ResourceId $Entry.relativePath -PreviousState $tx.PreviousState -NewState $tx.NewState -Operation $Operation -Result $Result -Details @{ role = $Entry.fileRole; sqlOp = $Entry.expectedSqlOperation })
    if (-not (Sync-ManifestAndPublish -AllowSameRunReplace)) { $script:unexpectedFailures++ }
}

function Exec-Sql($Conn, [string]$Sql, [hashtable]$Params = @{}) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $Sql
    try { foreach ($k in $Params.Keys) { [void]$cmd.Parameters.AddWithValue($k, $Params[$k]) }; [void]$cmd.ExecuteNonQuery() } finally { $cmd.Dispose() }
}
function Scalar-Sql($Conn, [string]$Sql, [hashtable]$Params = @{}) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $Sql
    try { foreach ($k in $Params.Keys) { [void]$cmd.Parameters.AddWithValue($k, $Params[$k]) }; return $cmd.ExecuteScalar() } finally { $cmd.Dispose() }
}

function Get-DbOwnershipMarker($ConnStr, [string]$DbName) {
    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnStr); $b.InitialCatalog = $DbName
    $c = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $c.Open()
    try {
        $cmd = $c.CreateCommand(); $cmd.CommandTimeout = 60
        $cmd.CommandText = "SELECT name, CAST(value AS NVARCHAR(256)) AS val FROM sys.extended_properties WHERE class = 0 AND name LIKE N'RetailFlow.M0.%';"
        $raw = @{}
        $duplicates = New-Object System.Collections.Generic.List[string]
        $r = $cmd.ExecuteReader()
        try {
            while ($r.Read()) {
                $k = [string]$r["name"]
                $v = if ($r.IsDBNull(1)) { "" } else { [string]$r["val"] }
                if ($raw.ContainsKey($k)) { $duplicates.Add($k) }
                $raw[$k] = $v
            }
        } finally { $r.Close(); $r.Dispose(); $cmd.Dispose() }
        if ($duplicates.Count -gt 0) { throw "Duplicate extended properties detected on '$DbName': $($duplicates -join ', ')." }
        return @{
            Raw               = $raw
            RunId             = if ($raw.ContainsKey("RetailFlow.M0.RunId")) { $raw["RetailFlow.M0.RunId"] } else { "" }
            Role              = if ($raw.ContainsKey("RetailFlow.M0.ResourceRole")) { $raw["RetailFlow.M0.ResourceRole"] } else { "" }
            RepositorySha     = if ($raw.ContainsKey("RetailFlow.M0.RepositorySha")) { $raw["RetailFlow.M0.RepositorySha"] } else { "" }
            CreatedUtc        = if ($raw.ContainsKey("RetailFlow.M0.CreatedUtc")) { $raw["RetailFlow.M0.CreatedUtc"] } else { "" }
            RestoreCreatedUtc = if ($raw.ContainsKey("RetailFlow.M0.RestoreCreatedUtc")) { $raw["RetailFlow.M0.RestoreCreatedUtc"] } else { "" }
        }
    } finally { $c.Dispose() }
}

function Add-SourceDbOwnershipMarkers($ConnStr, [string]$DbName, [string]$Role, [string]$MarkerRunId, [string]$RepoSha) {
    $existing = Get-DbOwnershipMarker $ConnStr $DbName
    $absent = Test-SourceOwnershipMarkerAbsent -ObservedProperties $existing.Raw
    if (-not $absent.Ok) { throw $absent.Reason }

    $createdUtc = [DateTimeOffset]::UtcNow.ToString("o")
    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnStr); $b.InitialCatalog = $DbName
    $c = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $c.Open()
    try {
        $props = [ordered]@{
            "RetailFlow.M0.RunId"         = $MarkerRunId
            "RetailFlow.M0.ResourceRole"  = $Role
            "RetailFlow.M0.RepositorySha" = $RepoSha
            "RetailFlow.M0.CreatedUtc"    = $createdUtc
        }
        foreach ($kv in $props.GetEnumerator()) {
            Exec-Sql $c "EXEC sys.sp_addextendedproperty @name=@n, @value=@v;" @{ "@n" = $kv.Key; "@v" = $kv.Value }
        }
    } finally { $c.Dispose() }

    $verify = Get-DbOwnershipMarker $ConnStr $DbName
    if ($verify.RunId -ne $MarkerRunId -or $verify.Role -ne $Role -or $verify.RepositorySha -ne $RepoSha -or $verify.CreatedUtc -ne $createdUtc) {
        throw "Source DB ownership marker verification failed for '$DbName'."
    }
    return $createdUtc
}

function Reconcile-RestoredDbOwnershipMarkers($ConnStr, [string]$DbName, [string]$ExpectedSourceRole, [string]$DestinationRole, [string]$MarkerRunId, [string]$RepoSha) {
    $inherited = Get-DbOwnershipMarker $ConnStr $DbName
    $chk = Test-InheritedOwnershipMarker -ObservedProperties $inherited -ExpectedRunId $MarkerRunId -ExpectedRepositorySha $RepoSha -ExpectedSourceRole $ExpectedSourceRole
    if (-not $chk.Ok) { throw $chk.Reason }

    $restoreCreatedUtc = [DateTimeOffset]::UtcNow.ToString("o")
    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnStr); $b.InitialCatalog = $DbName
    $c = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $c.Open()
    try {
        Exec-Sql $c "EXEC sys.sp_updateextendedproperty @name=N'RetailFlow.M0.ResourceRole', @value=@v;" @{ "@v" = $DestinationRole }
        Exec-Sql $c "EXEC sys.sp_addextendedproperty @name=N'RetailFlow.M0.RestoreCreatedUtc', @value=@v;" @{ "@v" = $restoreCreatedUtc }
    } finally { $c.Dispose() }

    $verify = Get-DbOwnershipMarker $ConnStr $DbName
    if ($verify.RunId -ne $MarkerRunId -or $verify.Role -ne $DestinationRole -or $verify.RepositorySha -ne $RepoSha -or $verify.CreatedUtc -ne $inherited.CreatedUtc -or $verify.RestoreCreatedUtc -ne $restoreCreatedUtc) {
        throw "Restored DB marker reconciliation verification failed for '$DbName'."
    }
    return @{ SourceCreatedUtc = $verify.CreatedUtc; RestoreCreatedUtc = $restoreCreatedUtc }
}

function Get-StoreMarkerNames($ConnStr, [string]$DbName) {
    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnStr); $b.InitialCatalog = $DbName
    $c = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $c.Open()
    try {
        $cmd = $c.CreateCommand(); $cmd.CommandText = "SELECT Name FROM dbo.Stores ORDER BY Name;"
        $names = New-Object System.Collections.Generic.List[string]
        $r = $cmd.ExecuteReader()
        try { while ($r.Read()) { $names.Add([string]$r[0]) } } finally { $r.Close(); $r.Dispose(); $cmd.Dispose() }
        return @($names)
    } finally { $c.Dispose() }
}

function Get-RestoredDatabaseIdentity($Conn, [string]$DbName) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 60
    $cmd.CommandText = "SELECT d.name, d.database_id, drs.database_guid, drs.family_guid, drs.recovery_fork_guid, d.state_desc FROM sys.databases AS d INNER JOIN sys.database_recovery_status AS drs ON drs.database_id = d.database_id WHERE d.name = @db;"
    [void]$cmd.Parameters.AddWithValue("@db", $DbName)
    $r = $cmd.ExecuteReader()
    try {
        if (-not $r.Read()) { throw "Restored database identity not found in sys.databases/sys.database_recovery_status for '$DbName'." }
        return @{
            DatabaseName     = [string]$r["name"]
            DatabaseId       = [int]$r["database_id"]
            DatabaseGuid     = [string]$r["database_guid"]
            FamilyGuid       = [string]$r["family_guid"]
            RecoveryForkGuid = [string]$r["recovery_fork_guid"]
            DatabaseState    = [string]$r["state_desc"]
        }
    } finally { $r.Close(); $r.Dispose(); $cmd.Dispose() }
}

function Get-BackupSetCount($Conn, [string]$BackupPath) {
    $bpSql = $BackupPath.Replace("'", "''")
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 120
    $cmd.CommandText = "RESTORE HEADERONLY FROM DISK = N'$bpSql';"
    $count = 0
    $r = $cmd.ExecuteReader()
    try { while ($r.Read()) { $count++ } } finally { $r.Close(); $r.Dispose(); $cmd.Dispose() }
    return $count
}

function Invoke-RestoreDrillScenario([string]$ScenarioId, [string[]]$ExtraArgs, [int]$ExpectedExit, [string]$ExpectedDestDb = "", [string[]]$ResourceRefs = @(), [switch]$DeferAcceptance) {
    $scEv = Join-Path $scenariosDir "${ScenarioId}.json"
    $stdoutFile = Join-Path $procLogsDir "${ScenarioId}.out"
    $stderrFile = Join-Path $procLogsDir "${ScenarioId}.err"
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "RUNNING" -ResourceRefs $ResourceRefs)
    $baseArgs = @(
        "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $drillScript,
        "-TargetPolicyPath", $TargetPolicyPath,
        "-TrustedPolicyAnchorEnvVar", $TrustedPolicyAnchorEnvVar,
        "-TargetEnvironment", $TargetEnvironment,
        "-RequestedPurpose", $RequestedPurpose,
        "-ExpectedBaselineSha", $ExpectedBaselineSha,
        "-ConnectionStringEnvVar", $ConnectionStringEnvVar,
        "-MinimumExpectedTables", "2",
        "-EvidenceOutputPath", $scEv,
        "-RunId", $runId
    )
    if ($TrustedPolicyAnchorFile) { $baseArgs += @("-TrustedPolicyAnchorFile", $TrustedPolicyAnchorFile) }
    if ($LinuxContainerName) { $baseArgs += @("-LinuxContainerName", $LinuxContainerName) }
    if ($SqlClientAssemblyPath) { $baseArgs += @("-SqlClientAssemblyPath", $SqlClientAssemblyPath) }
    $allArgs = $baseArgs + $ExtraArgs
    $procRes = Invoke-DrillChildProcess -FilePath $psExe -Arguments $allArgs -StdoutPath $stdoutFile -StderrPath $stderrFile
    $exitCode = if ($procRes.Ok) { $procRes.ExitCode } else { -1 }
    $evValid = $false
    if (Test-Path -LiteralPath $scEv -PathType Leaf) {
        try {
            $evObj = Get-Content -LiteralPath $scEv -Raw -Encoding UTF8 | ConvertFrom-Json
            $evValid = ($evObj.exitCode -eq $exitCode) -and ($evObj.evidenceCategory -eq "LIVE_RESTORE_EXECUTION")
            if ($ExpectedDestDb -ne "") { $evValid = $evValid -and ([string]$evObj.destinationDb -eq $ExpectedDestDb) }
        } catch { $evValid = $false }
    }
    $ok = ($exitCode -eq $ExpectedExit) -and $evValid
    if ($ok -and $DeferAcceptance) {
        # F-19: Keep scenario RUNNING until ownership reconciliation AND recovered data assertions succeed!
        [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -SequenceNumber (Next-JournalSeq) -ScenarioId $ScenarioId -ResourceType "Scenario" -ResourceId $ScenarioId -PreviousState "RUNNING" -NewState "RUNNING" -Operation "Invoke-SqlRestoreDrill" -Result "EXEC_OK_PENDING_DATA_ASSERTIONS" -EvidenceRef $scEv -Details @{ expectedExit = $ExpectedExit })
        return $exitCode
    }
    $st = if ($ok) { "PASS" } else { "FAILED" }
    $actualRes = if ($ok) { "MATCHED_EXPECTED_AND_EVIDENCE_VALID" } elseif ($exitCode -ne $ExpectedExit) { "UNEXPECTED_EXIT_$exitCode" } else { "MISSING_OR_INVALID_CHILD_EVIDENCE" }
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status $st -ActualExit $exitCode -ActualResult $actualRes -EvidenceFile $scEv -ResourceRefs $ResourceRefs)
    [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -SequenceNumber (Next-JournalSeq) -ScenarioId $ScenarioId -ResourceType "Scenario" -ResourceId $ScenarioId -PreviousState "RUNNING" -NewState $st -Operation "Invoke-SqlRestoreDrill" -Result "ExitCode=$exitCode;EvValid=$evValid" -EvidenceRef $scEv -Details @{ expectedExit = $ExpectedExit })
    if (-not (Sync-ManifestAndPublish -AllowSameRunReplace)) { $script:unexpectedFailures++ }
    if ($ok) { Write-Output "PASS [$exitCode]: $ScenarioId" }
    else { $script:unexpectedFailures++; Write-Output "FAIL [got=$exitCode, expected=$ExpectedExit, evValid=$evValid]: $ScenarioId" }
    return $exitCode
}

function Invoke-TrackedBackup([string]$ScenarioId, $MasterConn, [string]$BackupSql, [string]$RelPath, [string]$FullPath, [string]$FileRole, [string]$OpName, [string]$ContainerId) {
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "RUNNING" -ResourceRefs @($RelPath))
    $fEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath $RelPath -CanonicalPath $FullPath -FileRole $FileRole -ExpectedSqlOperation $OpName -TargetIdentity $obsServer
    $fileResources.Add($fEntry)
    Record-FileTransition $fEntry "CreationStarted" $OpName "STARTED" $ScenarioId
    try {
        Exec-Sql $MasterConn $BackupSql
        $exists = [int](Scalar-Sql $MasterConn "SELECT file_exists FROM sys.dm_os_file_exists(@p);" @{ "@p" = $FullPath })
        if ($exists -ne 1) {
            Record-FileTransition $fEntry "CreationFailed" $OpName "MISSING_AFTER_BACKUP" $ScenarioId
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualResult "FILE_MISSING" -ResourceRefs @($RelPath))
            $script:unexpectedFailures++
            return $null
        }
        $sz = $null; $sha = ""
        if (-not $isLinuxPath -and (Test-Path -LiteralPath $FullPath)) {
            $sz = (Get-Item -LiteralPath $FullPath).Length
            $shRes = Get-FileSha256Hex -FilePath $FullPath
            if ($shRes.Ok) { $sha = $shRes.Sha256 }
        } elseif ($ContainerId) {
            $szOut = (& docker exec $ContainerId stat -c '%s' -- $FullPath 2>&1)
            if ($LASTEXITCODE -eq 0 -and ([string]$szOut).Trim() -match '^\d+$') { $sz = [long]([string]$szOut).Trim() }
            $shOut = (& docker exec $ContainerId sha256sum -- $FullPath 2>&1)
            if ($LASTEXITCODE -eq 0 -and ([string]$shOut).Trim() -match '^([0-9a-fA-F]{64})\s+') { $sha = $Matches[1].ToLowerInvariant() }
        }
        if ($null -eq $sz -or [string]::IsNullOrWhiteSpace($sha)) {
            Record-FileTransition $fEntry "Partial" $OpName "MISSING_SIZE_OR_SHA256" $ScenarioId
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualResult "MISSING_FILE_METADATA" -ResourceRefs @($RelPath))
            $script:unexpectedFailures++
            return $null
        }
        $setCount = Get-BackupSetCount $MasterConn $FullPath
        Record-FileTransition $fEntry "Created" $OpName "OK" $ScenarioId -SizeBytes $sz -Sha256 $sha -BackupSetMetadata @{ backupSetCount = $setCount }
        Record-FileTransition $fEntry "Verified" $OpName "VERIFIED" $ScenarioId -SetOwnershipVerified $true
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "PASS" -ActualExit 0 -ActualResult "BACKUP_VERIFIED" -ResourceRefs @($RelPath))
        return $fEntry
    } catch {
        $exists = 0
        try { $exists = [int](Scalar-Sql $MasterConn "SELECT file_exists FROM sys.dm_os_file_exists(@p);" @{ "@p" = $FullPath }) } catch { }
        $failState = if ($exists -eq 1) { "Partial" } else { "CreationFailed" }
        Record-FileTransition $fEntry $failState $OpName "EXCEPTION:$($_.Exception.GetType().Name)" $ScenarioId
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualResult $failState -Reason $_.Exception.GetType().Name -ResourceRefs @($RelPath))
        $script:unexpectedFailures++
        return $null
    }
}

# --- PREFLIGHT (NO SIDE EFFECTS ALLOWED BEFORE COMPLETE PASS) ---
New-Item -ItemType Directory -Path $scenariosDir, $procLogsDir, $diagDir -Force | Out-Null
[void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "PREFLIGHT_TLS_TARGET" -Status "RUNNING")

$connStr = [Environment]::GetEnvironmentVariable($ConnectionStringEnvVar)
if (-not (Test-NonProductionEnvironment $TargetEnvironment)) { throw "TargetEnvironment '$TargetEnvironment' rejected." }
$csCheck = Test-SqlConnectionPreflight -ConnectionString $connStr -TargetEnv $TargetEnvironment -AllowLocalDevInsecure $false
if (-not $csCheck.Ok) { throw "Connection preflight rejected: $($csCheck.Reason)" }

if ($TrustedPolicyAnchorFile) {
    if (-not (Test-Path -LiteralPath $TrustedPolicyAnchorFile -PathType Leaf)) { throw "TrustedPolicyAnchorFile missing." }
    $anchorItem = Get-Item -LiteralPath $TrustedPolicyAnchorFile -Force
    if ($anchorItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) { throw "TrustedPolicyAnchorFile must not be a symlink/reparse point." }
    $anchorSha = (Get-Content -LiteralPath $TrustedPolicyAnchorFile -Raw).Trim().ToLowerInvariant()
} else {
    $anchorSha = ([string][Environment]::GetEnvironmentVariable($TrustedPolicyAnchorEnvVar)).Trim().ToLowerInvariant()
}
if ($anchorSha -notmatch '^[0-9a-f]{64}$') { throw "Independent trust anchor missing or invalid SHA-256." }
$polItem = Get-Item -LiteralPath $TargetPolicyPath -Force
if ($polItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) { throw "TargetPolicyPath must not be a symlink/reparse point." }
$polSha = (Get-FileHash -LiteralPath $TargetPolicyPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($polSha -ne $anchorSha) { throw "Policy SHA-256 mismatch against independent trust anchor." }
$policy = Get-Content -LiteralPath $TargetPolicyPath -Raw | ConvertFrom-Json
if ($policy.ownerApproved -ne $true) { throw "Policy ownerApproved is not true." }

$master = New-Object Microsoft.Data.SqlClient.SqlConnection($csCheck.Builder.ConnectionString)
$preflightPassed = $false; $mutationsStarted = $false; $dockerUnavailable = $false
$dockerIdentityVerified = $false; $sqlIntegrationExecuted = $false; $completionReceiptVerified = $false
$verifiedContainerId = ""; $allowedPrefix = "RF_Int_"
$unexpectedFailures = 0; $cleanupFailures = 0; $runDirCreated = $false; $obsServer = ""
$dbccAllOk = $true
$dbccResultRecords = New-Object System.Collections.Generic.List[hashtable]

try {
    $master.Open()
    if (([string](Scalar-Sql $master "SELECT DB_NAME();")).Trim().ToLowerInvariant() -ne "master") { throw "Control DB_NAME() is not master." }
    $obsServer = [string](Scalar-Sql $master "SELECT CAST(ISNULL(SERVERPROPERTY('ServerName'), @@SERVERNAME) AS NVARCHAR(256));")
    $obsMachine = [string](Scalar-Sql $master "SELECT CAST(SERVERPROPERTY('MachineName') AS NVARCHAR(256));")
    $obsInstance = [string](Scalar-Sql $master "SELECT CAST(ISNULL(SERVERPROPERTY('InstanceName'), 'DEFAULT') AS NVARCHAR(256));")
    $prodVer = [string](Scalar-Sql $master "SELECT CAST(SERVERPROPERTY('ProductVersion') AS NVARCHAR(64));")
    if (-not (Test-SqlServer2022Version $prodVer).Ok) { throw "Target is not SQL Server 2022 (observed '$prodVer')." }

    $matched = @($policy.approvedTargets | Where-Object {
        $_.serverName -eq $obsServer -and $_.machineName -eq $obsMachine -and $_.instanceName -eq $obsInstance -and
        $_.environment -eq $TargetEnvironment -and $_.allowedPurpose -eq $RequestedPurpose
    })
    if ($matched.Count -ne 1) { throw "Target identity not authorized in trusted policy." }
    $targetEntry = $matched[0]
    $polStrict = Test-DisposableIntegrationPolicy -TargetEntry $targetEntry
    if (-not $polStrict.Ok) { throw $polStrict.Reason }
    $allowedPrefix = [string]$targetEntry.allowedDestinationDbPrefix

    if ($LinuxContainerName) {
        $ctxName = (& docker context show 2>&1).Trim()
        if ($LASTEXITCODE -ne 0) { $dockerUnavailable = $true; throw "Failed to query active Docker context." }
        $ctxEp = (& docker context inspect $ctxName --format '{{.Endpoints.docker.Host}}' 2>&1).Trim()
        if ($LASTEXITCODE -ne 0) { $dockerUnavailable = $true; throw "Failed to inspect Docker context '$ctxName'." }
        $ctxChk = Test-DockerContextLocal -ContextName $ctxName -DockerEndpoint $ctxEp -ApprovedContextName ([string]$targetEntry.approvedDockerContext)
        if (-not $ctxChk.Ok) { throw $ctxChk.Reason }
        $manifest.dockerContext = $ctxChk.ContextName

        $ij = (& docker inspect $LinuxContainerName 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0) { $dockerUnavailable = $true; throw "docker inspect failed for '$LinuxContainerName'." }
        $inspectObj = ($ij | ConvertFrom-Json)[0]
        $imgJson = (& docker image inspect ([string]$inspectObj.Image) 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "docker image inspect failed." }
        $imgInspectObj = ($imgJson | ConvertFrom-Json)[0]
        $expectedCid = if ($targetEntry.PSObject.Properties.Name -contains "expectedContainerId" -and ([string]$targetEntry.expectedContainerId) -match '^[0-9a-fA-F]{64}$') { [string]$targetEntry.expectedContainerId } else { "" }
        $cidChk = Test-DockerContainerIdentity -InspectObj $inspectObj -ExpectedSqlMachineName $obsMachine -ApprovedImageDigests @($targetEntry.approvedImageDigests) -ImageInspectObj $imgInspectObj -ExpectedHostPort ([int]$targetEntry.expectedHostPort) -ExpectedArchitecture ([string]$targetEntry.expectedArchitecture) -ExpectedOs ([string]$targetEntry.expectedOs) -ExpectedContainerId $expectedCid
        if (-not $cidChk.Ok) { throw $cidChk.Reason }
        $verifiedContainerId = $cidChk.ContainerId
        $dockerIdentityVerified = $true
        $manifest.verifiedImageDigest = $cidChk.MatchedRepoDigest
    }

    $pathCheck = Test-SafeBackupPath -ApprovedRoot $SqlServerBackupRoot -CandidatePath $runDir -IsLinuxPath:$isLinuxPath
    if (-not $pathCheck.Ok) { throw $pathCheck.Reason }

    $plannedDbs = [ordered]@{
        Source            = "${allowedPrefix}Src_$runId"
        FullRestore       = "${allowedPrefix}Full_$runId"
        DiffRestore       = "${allowedPrefix}Diff_$runId"
        LogRestore        = "${allowedPrefix}Log_$runId"
        MultiSetRestore   = "${allowedPrefix}Multi_$runId"
        EncryptionRestore = "${allowedPrefix}Enc_$runId"
        CollisionSentinel = "${allowedPrefix}Sent_$runId"
        FileCollision     = "${allowedPrefix}FColl_$runId"
    }
    foreach ($kv in $plannedDbs.GetEnumerator()) {
        if (-not (Test-SafeSqlIdentifier $kv.Value)) { throw "Unsafe DB name '$($kv.Value)'." }
        $ex = Scalar-Sql $master "SELECT DB_ID(@d);" @{ "@d" = $kv.Value }
        if ($null -ne $ex -and -not ($ex -is [System.DBNull])) { throw "Collision detected: DB '$($kv.Value)' already exists." }
    }

    $preflightPassed = $true
    $manifest.sqlServerVersion = $prodVer
    $manifest.observedServer = $obsServer
    $manifest.policyId = $policy.policyId
    $manifest.policySha256 = $polSha
    $manifest.verifiedContainerId = $verifiedContainerId
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "PREFLIGHT_TLS_TARGET" -Status "PASS" -ActualExit 0 -ActualResult "PREFLIGHT_OK")
    if (-not (Sync-ManifestAndPublish)) { throw "Initial evidence publication failed." }

    # --- F-13: Create isolated per-run backup directory + ownership marker ---
    $mutationsStarted = $true
    $sqlIntegrationExecuted = $true
    $ownerEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath ".run-owner" -CanonicalPath $ownerMarkerFile -FileRole "OwnershipMarker" -ExpectedSqlOperation "WRITE_OWNER_MARKER" -TargetIdentity $obsServer
    $fileResources.Add($ownerEntry)
    Record-FileTransition $ownerEntry "CreationStarted" "CREATE_RUN_DIR" "STARTED" "PREFLIGHT_TLS_TARGET"
    if ($verifiedContainerId) {
        & docker exec $verifiedContainerId sh -c 'test ! -e "$1" && mkdir -p "$1" && printf "%s" "$2" > "$3"' _ $runDir $runId $ownerMarkerFile
        if ($LASTEXITCODE -ne 0) {
            Record-FileTransition $ownerEntry "CreationFailed" "CREATE_RUN_DIR" "FAILED" "PREFLIGHT_TLS_TARGET"
            throw "Failed to create isolated container run dir '$runDir'."
        }
        $runDirCreated = $true
        Record-FileTransition $ownerEntry "Created" "CREATE_RUN_DIR" "OK" "PREFLIGHT_TLS_TARGET"
        Record-FileTransition $ownerEntry "Verified" "CREATE_RUN_DIR" "OK" "PREFLIGHT_TLS_TARGET" -SetOwnershipVerified $true

        # F-15.5: Prove SQL endpoint reaches this EXACT verified container via ephemeral challenge file
        $challengeToken = [Guid]::NewGuid().ToString("N")
        $challengeFile = "${runDir}${sep}.endpoint-challenge-$challengeToken"
        & docker exec $verifiedContainerId sh -c 'printf "%s" "$1" > "$2"' _ $challengeToken $challengeFile
        if ($LASTEXITCODE -ne 0) { throw "Failed to create SQL endpoint challenge file inside container." }
        try {
            $seenChallenge = [int](Scalar-Sql $master "SELECT file_exists FROM sys.dm_os_file_exists(@p);" @{ "@p" = $challengeFile })
            if ($seenChallenge -ne 1) { throw "SQL endpoint did NOT observe challenge file from verified container '$verifiedContainerId'." }
            $manifest.endpointChallengeVerified = $true
        } finally {
            & docker exec $verifiedContainerId rm -- $challengeFile | Out-Null
        }
    } else {
        if (Test-Path -LiteralPath $runDir) {
            Record-FileTransition $ownerEntry "CreationFailed" "CREATE_RUN_DIR" "COLLISION" "PREFLIGHT_TLS_TARGET"
            throw "Run directory '$runDir' already exists."
        }
        New-Item -ItemType Directory -Path $runDir -Force | Out-Null
        Set-Content -LiteralPath $ownerMarkerFile -Value $runId -Encoding ASCII
        $runDirCreated = $true
        Record-FileTransition $ownerEntry "Created" "CREATE_RUN_DIR" "OK" "PREFLIGHT_TLS_TARGET"
        Record-FileTransition $ownerEntry "Verified" "CREATE_RUN_DIR" "OK" "PREFLIGHT_TLS_TARGET" -SizeBytes ((Get-Item -LiteralPath $ownerMarkerFile).Length) -SetOwnershipVerified $true
    }

    # --- F-11 / F-12: Create & ownership-mark synthetic source DB ---
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "SRC_DB_CREATE_OWNERSHIP" -Status "RUNNING" -ResourceRefs @($plannedDbs.Source))
    $srcDb = $plannedDbs.Source
    $srcEntry = New-DatabaseResourceEntry -RunId $runId -DatabaseName $srcDb -ResourceRole "Source" -ExpectedPrefix $allowedPrefix -RepositorySha $ExpectedBaselineSha -TargetServerIdentity $obsServer -CreationOperation "CREATE DATABASE"
    $dbResources.Add($srcEntry)
    Record-DbTransition $srcEntry "CreationStarted" "CREATE DATABASE" "STARTED" "SRC_DB_CREATE_OWNERSHIP"
    Exec-Sql $master "CREATE DATABASE [$srcDb];"
    Record-DbTransition $srcEntry "Created" "CREATE DATABASE" "OK" "SRC_DB_CREATE_OWNERSHIP"
    try {
        $srcCreatedUtc = Add-SourceDbOwnershipMarkers $csCheck.Builder.ConnectionString $srcDb "Source" $runId $ExpectedBaselineSha
        Record-DbTransition $srcEntry "OwnershipVerified" "Add-SourceDbOwnershipMarkers" "OK" "SRC_DB_CREATE_OWNERSHIP" -CreatedUtc $srcCreatedUtc -OwnershipMarkerStatus "VERIFIED"
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "SRC_DB_CREATE_OWNERSHIP" -Status "PASS" -ActualExit 0 -ActualResult "OWNERSHIP_VERIFIED" -ResourceRefs @($srcDb))
    } catch {
        Record-DbTransition $srcEntry "OwnershipUnknown" "Add-SourceDbOwnershipMarkers" "FAILED" "SRC_DB_CREATE_OWNERSHIP" -OwnershipMarkerStatus "FAILED"
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "SRC_DB_CREATE_OWNERSHIP" -Status "FAILED" -Reason $_.Exception.GetType().Name)
        throw
    }
    Exec-Sql $master "ALTER DATABASE [$srcDb] SET RECOVERY FULL;"

    # Seed synthetic schema + git-derived migrations + FULL marker A
    $sb = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($csCheck.Builder.ConnectionString); $sb.InitialCatalog = $srcDb
    $sc = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $sc.Open()
    try {
        Exec-Sql $sc "CREATE TABLE dbo.__EFMigrationsHistory (MigrationId nvarchar(150) NOT NULL PRIMARY KEY, ProductVersion nvarchar(32) NOT NULL); CREATE TABLE dbo.Stores (Id uniqueidentifier NOT NULL PRIMARY KEY, Name nvarchar(200) NOT NULL);"
        $migs = & git ls-tree --name-only $ExpectedBaselineSha "src/RetailFlow.Infrastructure/Persistence/Migrations/" |
            ForEach-Object { [System.IO.Path]::GetFileName($_) } |
            Where-Object { $_ -like "*.cs" -and $_ -notlike "*.Designer.cs" -and $_ -notlike "*ModelSnapshot.cs" } |
            ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_) } | Sort-Object
        foreach ($m in $migs) { Exec-Sql $sc "INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (@m, N'10.0.16');" @{ "@m" = $m } }
        Exec-Sql $sc "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'M03Full');"
    } finally { $sc.Dispose() }

    # --- F-13: Real SQL backups into unique run-owned files (NO WITH INIT) ---
    $fullBak = "${runDir}${sep}full.bak"
    $diffBak = "${runDir}${sep}diff.bak"
    $logTrn = "${runDir}${sep}log1.trn"
    $multiBak = "${runDir}${sep}multi.bak"
    $fullBakSql = $fullBak.Replace("'", "''")
    $diffBakSql = $diffBak.Replace("'", "''")
    $logTrnSql = $logTrn.Replace("'", "''")
    $multiBakSql = $multiBak.Replace("'", "''")

    $null = Invoke-TrackedBackup "BACKUP_FULL_CREATE" $master "BACKUP DATABASE [$srcDb] TO DISK = N'$fullBakSql' WITH CHECKSUM;" "full.bak" $fullBak "FullBackup" "BACKUP DATABASE" $verifiedContainerId
    $multiEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath "multi.bak" -CanonicalPath $multiBak -FileRole "MultiSetBackup" -ExpectedSqlOperation "BACKUP DATABASE (NOINIT)" -TargetIdentity $obsServer
    $fileResources.Add($multiEntry)
    Record-FileTransition $multiEntry "CreationStarted" "BACKUP DATABASE (set 1)" "STARTED" "E4B_MULTISET_FILE2_RESTORE"
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBakSql' WITH CHECKSUM;"

    $sc = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $sc.Open()
    try { Exec-Sql $sc "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'M03Diff');" } finally { $sc.Dispose() }
    $null = Invoke-TrackedBackup "BACKUP_DIFF_CREATE" $master "BACKUP DATABASE [$srcDb] TO DISK = N'$diffBakSql' WITH DIFFERENTIAL, CHECKSUM;" "diff.bak" $diffBak "DiffBackup" "BACKUP DATABASE WITH DIFFERENTIAL" $verifiedContainerId

    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBakSql' WITH CHECKSUM, NOINIT;"
    $multiCount = Get-BackupSetCount $master $multiBak
    if ($multiCount -ne 2) {
        Record-FileTransition $multiEntry "Partial" "BACKUP DATABASE (set 2 NOINIT)" "UNEXPECTED_SET_COUNT_$multiCount" "E4B_MULTISET_FILE2_RESTORE"
        throw "Multi-set backup expected 2 sets after NOINIT, observed $multiCount."
    }
    Record-FileTransition $multiEntry "Created" "BACKUP DATABASE (set 2 NOINIT)" "OK" "E4B_MULTISET_FILE2_RESTORE" -BackupSetMetadata @{ backupSetCount = $multiCount }
    Record-FileTransition $multiEntry "Verified" "BACKUP DATABASE (set 2 NOINIT)" "VERIFIED" "E4B_MULTISET_FILE2_RESTORE" -SetOwnershipVerified $true

    $sc = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $sc.Open()
    try { Exec-Sql $sc "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'M03Log');" } finally { $sc.Dispose() }
    $null = Invoke-TrackedBackup "BACKUP_LOG_CREATE" $master "BACKUP LOG [$srcDb] TO DISK = N'$logTrnSql' WITH CHECKSUM;" "log1.trn" $logTrn "LogBackup" "BACKUP LOG" $verifiedContainerId

    function Run-RestoreAndReconcile([string]$ScenarioId, [string]$DestDb, [string]$Role, [string[]]$ExtraArgs, [string[]]$ExpectedRows, [string[]]$ForbiddenRows) {
        $dEntry = New-DatabaseResourceEntry -RunId $runId -DatabaseName $DestDb -ResourceRole $Role -ExpectedPrefix $allowedPrefix -RepositorySha $ExpectedBaselineSha -TargetServerIdentity $obsServer -CreationOperation "RESTORE DATABASE"
        $dbResources.Add($dEntry)
        Record-DbTransition $dEntry "CreationStarted" "RESTORE DATABASE" "STARTED" $ScenarioId

        # Phase 1: Restore-only Child (emits RESTORE_READY; never executes DBCC)
        $restoreExit = Invoke-RestoreDrillScenario $ScenarioId ($ExtraArgs + @("-RestoreOnly")) 0 $DestDb @($DestDb) -DeferAcceptance
        $restoreEvPath = Join-Path $scenariosDir "${ScenarioId}.json"
        if ($restoreExit -ne 0 -or -not (Test-Path -LiteralPath $restoreEvPath -PathType Leaf)) {
            Record-DbTransition $dEntry "RestoreFailed" "RESTORE DATABASE" "RESTORE_PHASE_FAILED_$restoreExit" $ScenarioId
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "RESTORE_PHASE_FAILED")
            $script:dbccAllOk = $false
            $script:unexpectedFailures++
            return
        }
        try { $revObj = Get-Content -LiteralPath $restoreEvPath -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch {
            Record-DbTransition $dEntry "RestoreFailed" "RESTORE DATABASE" "RESTORE_READY_MALFORMED_JSON" $ScenarioId
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "RESTORE_READY_EVIDENCE_INVALID")
            $script:dbccAllOk = $false
            $script:unexpectedFailures++
            return
        }
        $revChk = Test-RestoreReadyEvidence -EvidenceObject $revObj -ExpectedDestinationDb $DestDb -ExpectedTargetServerIdentity $obsServer -ExpectedRunId $runId -ObservedProcessExitCode $restoreExit
        if (-not $revChk.Ok) {
            Record-DbTransition $dEntry "RestoreFailed" "RESTORE DATABASE" $revChk.Code $ScenarioId
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult $revChk.Code -Reason $revChk.Reason)
            $script:dbccAllOk = $false
            $script:unexpectedFailures++
            return
        }
        Record-DbTransition $dEntry "Created" "RESTORE DATABASE" "RESTORE_READY" $ScenarioId

        # Phase 2: Ownership reconciliation (mutates extended properties) & target-data checks BEFORE DBCC
        try {
            $rec = Reconcile-RestoredDbOwnershipMarkers $csCheck.Builder.ConnectionString $DestDb "Source" $Role $runId $ExpectedBaselineSha
            Record-DbTransition $dEntry "OwnershipVerified" "Reconcile-RestoredDbOwnershipMarkers" "OK" $ScenarioId -CreatedUtc $rec.SourceCreatedUtc -RestoreCreatedUtc $rec.RestoreCreatedUtc -OwnershipMarkerStatus "RECONCILED_VERIFIED"
        } catch {
            Record-DbTransition $dEntry "OwnershipUnknown" "Reconcile-RestoredDbOwnershipMarkers" "FAILED" $ScenarioId -OwnershipMarkerStatus "MISMATCH"
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualResult "RESTORE_OWNERSHIP_VERIFICATION_FAILED" -Reason $_.Exception.Message)
            $script:dbccAllOk = $false
            $script:unexpectedFailures++
            return
        }
        $rows = Get-StoreMarkerNames $csCheck.Builder.ConnectionString $DestDb
        $missingExp = @($ExpectedRows | Where-Object { $rows -notcontains $_ })
        $foundForb = @($ForbiddenRows | Where-Object { $rows -contains $_ })
        if ($missingExp.Count -gt 0 -or $foundForb.Count -gt 0) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualResult "DATA_MISMATCH" -Reason "missing=$($missingExp -join ','), forbidden=$($foundForb -join ',')")
            $script:dbccAllOk = $false
            $script:unexpectedFailures++
            return
        }

        # Phase 3: Parent independently queries and registers restored DB identity AFTER ownership checks & BEFORE DBCC starts
        try {
            $registeredRestoreIdentity = Get-RestoredDatabaseIdentity $master $DestDb
            $registeredRestoreIdentity.RunId = $runId
            $registeredRestoreIdentity.TargetServerIdentity = $obsServer
            $registeredRestoreIdentity.CapturedAtUtc = [DateTimeOffset]::UtcNow.ToString("o")
            $regContract = Test-DatabaseIdentityContract -Identity $registeredRestoreIdentity -ExpectedDatabaseName $DestDb -ExpectedTargetServerIdentity $obsServer -ExpectedRunId $runId -RequireRunId -Label "RegisteredRestoreIdentity"
            if (-not $regContract.Ok) { throw $regContract.Reason }
        } catch {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "REGISTERED_IDENTITY_INVALID" -Reason $_.Exception.Message)
            $script:dbccAllOk = $false
            $script:unexpectedFailures++
            return
        }
        $dEntry.databaseId = $registeredRestoreIdentity.DatabaseId
        $dEntry.databaseGuid = $registeredRestoreIdentity.DatabaseGuid
        $dEntry.familyGuid = $registeredRestoreIdentity.FamilyGuid
        $regHandoffPath = Join-Path $diagDir "${ScenarioId}.registered-identity.json"
        Write-Utf8NoBomFile -LiteralPath $regHandoffPath -Content ($registeredRestoreIdentity | ConvertTo-Json -Depth 6)

        # Phase 4: DBCC-only Child receives Parent-registered identity handoff (never runs RESTORE)
        $dbccScEvPath = Join-Path $scenariosDir "${ScenarioId}.dbcc.json"
        $dbccOutFile = Join-Path $procLogsDir "${ScenarioId}.dbcc.out"
        $dbccErrFile = Join-Path $procLogsDir "${ScenarioId}.dbcc.err"
        $dbccArgs = @(
            "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $drillScript,
            "-TargetPolicyPath", $TargetPolicyPath,
            "-TrustedPolicyAnchorEnvVar", $TrustedPolicyAnchorEnvVar,
            "-TargetEnvironment", $TargetEnvironment,
            "-RequestedPurpose", $RequestedPurpose,
            "-ExpectedBaselineSha", $ExpectedBaselineSha,
            "-ConnectionStringEnvVar", $ConnectionStringEnvVar,
            "-MinimumExpectedTables", "2",
            "-EvidenceOutputPath", $dbccScEvPath,
            "-DbccOnly",
            "-RunId", $runId,
            "-ExpectedRegisteredIdentityPath", $regHandoffPath
        ) + $ExtraArgs
        if ($TrustedPolicyAnchorFile) { $dbccArgs += @("-TrustedPolicyAnchorFile", $TrustedPolicyAnchorFile) }
        if ($LinuxContainerName) { $dbccArgs += @("-LinuxContainerName", $LinuxContainerName) }
        if ($SqlClientAssemblyPath) { $dbccArgs += @("-SqlClientAssemblyPath", $SqlClientAssemblyPath) }
        $dbccProcRes = Invoke-DrillChildProcess -FilePath $psExe -Arguments $dbccArgs -StdoutPath $dbccOutFile -StderrPath $dbccErrFile
        $dbccExit = if ($dbccProcRes.Ok) { $dbccProcRes.ExitCode } else { -1 }

        # Phase 5: Parent independently validates complete typed DBCC Child evidence, provenance, and Registered == Pre == Post
        if (-not $dbccProcRes.Ok -or -not (Test-Path -LiteralPath $dbccScEvPath -PathType Leaf)) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "DBCC_EVIDENCE_INVALID")
            $script:dbccAllOk = $false; $script:unexpectedFailures++; return
        }
        try { $dbccEvObj = Get-Content -LiteralPath $dbccScEvPath -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "DBCC_EVIDENCE_INVALID" -Reason "Malformed DBCC JSON.")
            $script:dbccAllOk = $false; $script:unexpectedFailures++; return
        }
        $dbccChildVal = Test-DbccChildEvidenceContract -EvidenceObject $dbccEvObj -ExpectedDatabaseName $DestDb -ExpectedTargetServerIdentity $obsServer -RegisteredRestoreIdentity $registeredRestoreIdentity -ExpectedRunId $runId -ObservedProcessExitCode $dbccExit
        if (-not $dbccChildVal.Ok) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult $dbccChildVal.Code -Reason $dbccChildVal.Reason)
            [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -SequenceNumber (Next-JournalSeq) -ScenarioId $ScenarioId -EventType "DBCC_VERIFICATION_FAILED" -ResourceType "Scenario" -ResourceId $ScenarioId -PreviousState "RUNNING" -NewState "FAILED" -Operation "Test-DbccChildEvidenceContract" -Result $dbccChildVal.Code -EvidenceRef $dbccScEvPath)
            $script:dbccAllOk = $false; $script:unexpectedFailures++; return
        }
        $dbccEvShaRes = Get-FileSha256Hex -FilePath $dbccScEvPath
        if (-not $dbccEvShaRes.Ok -or $dbccEvShaRes.Sha256 -notmatch '^[0-9a-f]{64}$') {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "DBCC_EVIDENCE_HASH_FAILURE")
            $script:dbccAllOk = $false; $script:unexpectedFailures++; return
        }
        $dbccEvSha = $dbccEvShaRes.Sha256
        $dbccExecRecord = @{
            ProcessExitCode           = $dbccExit
            SqlCommandSucceeded       = $true
            SqlExceptionOccurred      = $false
            ResourceId                = $dEntry.resourceId
            DatabaseName              = $DestDb
            TargetServerIdentity      = $obsServer
            Summary                   = @{
                AllocationErrors  = $dbccChildVal.AllocationErrors
                ConsistencyErrors = $dbccChildVal.ConsistencyErrors
                DatabaseName      = $dbccChildVal.CheckedDatabase
            }
            RegisteredRestoreIdentity = $registeredRestoreIdentity
            PreDbccIdentity           = $dbccChildVal.PreDbccIdentity
            PostDbccIdentity          = $dbccChildVal.PostDbccIdentity
            EvidenceVerified          = $true
            EvidenceSha256            = $dbccEvSha
        }
        $dbccVal = Test-DbccExecutionResult -Result $dbccExecRecord -ExpectedResourceId $dEntry.resourceId -ExpectedDatabaseName $DestDb -ExpectedTargetServerIdentity $obsServer -ExpectedRunId $runId
        if (-not $dbccVal.Ok) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult $dbccVal.Code -Reason $dbccVal.Reason)
            [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -SequenceNumber (Next-JournalSeq) -ScenarioId $ScenarioId -EventType "DBCC_VERIFICATION_FAILED" -ResourceType "Scenario" -ResourceId $ScenarioId -PreviousState "RUNNING" -NewState "FAILED" -Operation "Test-DbccExecutionResult" -Result $dbccVal.Code -EvidenceRef $dbccScEvPath)
            $script:dbccAllOk = $false
            $script:unexpectedFailures++
            return
        }

        # Phase 6: Read-only post-DBCC reconciliation (ZERO mutations after DBCC!)
        $postMarker = Get-DbOwnershipMarker $csCheck.Builder.ConnectionString $DestDb
        if ($postMarker.RunId -cne $runId -or $postMarker.Role -cne $Role -or $postMarker.RepositorySha -cne $ExpectedBaselineSha) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "POST_DBCC_MARKER_MISMATCH")
            $script:dbccAllOk = $false; $script:unexpectedFailures++; return
        }
        $postRows = Get-StoreMarkerNames $csCheck.Builder.ConnectionString $DestDb
        $postMissing = @($ExpectedRows | Where-Object { $postRows -notcontains $_ })
        $postForb = @($ForbiddenRows | Where-Object { $postRows -contains $_ })
        if ($postMissing.Count -gt 0 -or $postForb.Count -gt 0) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAILED" -ActualExit 1 -ActualResult "POST_DBCC_DATA_MISMATCH")
            $script:dbccAllOk = $false; $script:unexpectedFailures++; return
        }

        $dbccResultRecords.Add([ordered]@{
            ResourceId           = $dEntry.resourceId
            DatabaseName         = [string]$dbccChildVal.PostDbccIdentity.DatabaseName
            DatabaseId           = [int]$dbccChildVal.PostDbccIdentity.DatabaseId
            DatabaseGuid         = [string]$dbccChildVal.PostDbccIdentity.DatabaseGuid
            FamilyGuid           = [string]$dbccChildVal.PostDbccIdentity.FamilyGuid
            TargetServerIdentity = $obsServer
            Status               = "PASS"
            EvidenceSha256       = $dbccEvSha
            RestoreStartUtc      = $revChk.RestoreStartUtc
            RestoreCompleteUtc   = $revChk.RestoreCompleteUtc
            DbccStartUtc         = $dbccChildVal.DbccStartUtc
            DbccCompleteUtc      = $dbccChildVal.DbccCompleteUtc
        })
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "PASS" -ActualExit 0 -ActualResult "RESTORE_OWNERSHIP_DATA_AND_DBCC_VERIFIED")
        [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -SequenceNumber (Next-JournalSeq) -ScenarioId $ScenarioId -ResourceType "Scenario" -ResourceId $ScenarioId -PreviousState "RUNNING" -NewState "PASS" -Operation "PostDbccReadOnlyVerification" -Result "VERIFIED")
        if (-not (Sync-ManifestAndPublish -AllowSameRunReplace)) { $script:unexpectedFailures++ }
    }

    Run-RestoreAndReconcile "E1_FULL_RESTORE" $plannedDbs.FullRestore "FullRestore" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.FullRestore) @("M03Full") @("M03Diff", "M03Log")
    Run-RestoreAndReconcile "E2_FULL_DIFF_RESTORE" $plannedDbs.DiffRestore "DiffRestore" @("-FullBackupPath", $fullBak, "-DifferentialBackupPath", $diffBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.DiffRestore) @("M03Full", "M03Diff") @("M03Log")
    Run-RestoreAndReconcile "E3_FULL_DIFF_LOG_RESTORE" $plannedDbs.LogRestore "LogRestore" @("-FullBackupPath", $fullBak, "-DifferentialBackupPath", $diffBak, "-LogBackupPaths", $logTrn, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.LogRestore) @("M03Full", "M03Diff", "M03Log") @()
    [void](Invoke-RestoreDrillScenario "E4A_MULTISET_AMBIGUOUS" @("-FullBackupPath", $multiBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.MultiSetRestore) 13 $plannedDbs.MultiSetRestore @($plannedDbs.MultiSetRestore))
    Run-RestoreAndReconcile "E4B_MULTISET_FILE2_RESTORE" $plannedDbs.MultiSetRestore "MultiSetRestore" @("-FullBackupPath", $multiBak, "-FullBackupPosition", "2", "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.MultiSetRestore) @("M03Full", "M03Diff") @("M03Log")

    # Database collision sentinel (separate RunId; NEVER eligible for cleanup)
    $sentDb = $plannedDbs.CollisionSentinel
    $sentEntry = New-DatabaseResourceEntry -RunId "SENTINEL-$runId" -DatabaseName $sentDb -ResourceRole "CollisionSentinel" -ExpectedPrefix $allowedPrefix -RepositorySha $ExpectedBaselineSha -TargetServerIdentity $obsServer -CreationOperation "CREATE DATABASE (SENTINEL)" -IsSentinel $true
    $dbResources.Add($sentEntry)
    Record-DbTransition $sentEntry "CreationStarted" "CREATE DATABASE (SENTINEL)" "STARTED" "F8_COLLISION_SENTINEL"
    Exec-Sql $master "CREATE DATABASE [$sentDb];"
    Record-DbTransition $sentEntry "Created" "CREATE DATABASE (SENTINEL)" "OK" "F8_COLLISION_SENTINEL"
    $sentCreatedUtc = Add-SourceDbOwnershipMarkers $csCheck.Builder.ConnectionString $sentDb "CollisionSentinel" "SENTINEL-$runId" $ExpectedBaselineSha
    Record-DbTransition $sentEntry "OwnershipVerified" "Add-SourceDbOwnershipMarkers" "OK" "F8_COLLISION_SENTINEL" -CreatedUtc $sentCreatedUtc -OwnershipMarkerStatus "SENTINEL_VERIFIED"
    $sentDbIdBefore = Scalar-Sql $master "SELECT DB_ID(@d);" @{ "@d" = $sentDb }
    $sentExit = Invoke-RestoreDrillScenario "F8_COLLISION_SENTINEL" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $sentDb) 14 $sentDb @($sentDb)
    $sentDbIdAfter = Scalar-Sql $master "SELECT DB_ID(@d);" @{ "@d" = $sentDb }
    $sentMarkerAfter = Get-DbOwnershipMarker $csCheck.Builder.ConnectionString $sentDb
    if ($sentExit -ne 14 -or $sentDbIdBefore -ne $sentDbIdAfter -or $sentMarkerAfter.RunId -ne "SENTINEL-$runId" -or $sentMarkerAfter.Role -ne "CollisionSentinel") {
        $unexpectedFailures++
        Write-Warning "Sentinel DB identity/marker changed after negative test."
    }
    Record-DbTransition $sentEntry "PreservedForInvestigation" "PreserveSentinel" "INTENTIONAL_SENTINEL" "F8_COLLISION_SENTINEL"

    # Section 16: File collision safety negative test at EXACT intended destination file (${collDb}_data_1.mdf)
    $collDb = $plannedDbs.FileCollision
    $collDestFile = "${runDir}${sep}${collDb}_data_1.mdf"
    $collEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath "${collDb}_data_1.mdf" -CanonicalPath $collDestFile -FileRole "CollisionSentinelFile" -ExpectedSqlOperation "FILE_COLLISION_TEST" -TargetIdentity $obsServer
    $fileResources.Add($collEntry)
    Record-FileTransition $collEntry "CreationStarted" "CreateDestinationSentinel" "STARTED" "FILE_COLLISION_SAFETY"
    $collHashBefore = ""
    if ($verifiedContainerId) {
        & docker exec $verifiedContainerId sh -c 'printf "SENTINEL-%s" "$1" > "$2"' _ $runId $collDestFile
        $hb = (& docker exec $verifiedContainerId sha256sum -- $collDestFile 2>&1)
        if ($LASTEXITCODE -eq 0 -and ([string]$hb).Trim() -match '^([0-9a-fA-F]{64})\s+') { $collHashBefore = $Matches[1].ToLowerInvariant() }
    } else {
        Set-Content -LiteralPath $collDestFile -Value "SENTINEL-$runId" -Encoding ASCII -NoNewline
        $collHashBefore = (Get-FileSha256Hex -FilePath $collDestFile).Sha256
    }
    Record-FileTransition $collEntry "Created" "CreateDestinationSentinel" "OK" "FILE_COLLISION_SAFETY" -Sha256 $collHashBefore
    Record-FileTransition $collEntry "Verified" "CreateDestinationSentinel" "OK" "FILE_COLLISION_SAFETY" -SetOwnershipVerified $true
    [void](Invoke-RestoreDrillScenario "FILE_COLLISION_SAFETY" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $collDb, "-RestoreDataDirectory", $runDir, "-RestoreLogDirectory", $runDir) 14 $collDb @($collDestFile))
    $collHashAfter = ""
    if ($verifiedContainerId) {
        $ha = (& docker exec $verifiedContainerId sha256sum -- $collDestFile 2>&1)
        if ($LASTEXITCODE -eq 0 -and ([string]$ha).Trim() -match '^([0-9a-fA-F]{64})\s+') { $collHashAfter = $Matches[1].ToLowerInvariant() }
    } else {
        $collHashAfter = (Get-FileSha256Hex -FilePath $collDestFile).Sha256
    }
    if ([string]::IsNullOrWhiteSpace($collHashBefore) -or $collHashBefore -ne $collHashAfter) {
        $unexpectedFailures++
        Write-Warning "Destination collision sentinel SHA-256 changed (before='$collHashBefore', after='$collHashAfter')."
    }

    # F-17: Executable invalid-encryptor validation test (never permanently BLOCKED)
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_UNSUPP_ENCRYPTOR" -Status "RUNNING")
    $badEncChk = Get-BackupEncryptionState -Header @{ KeyAlgorithm = "AES_256"; EncryptorType = "INVALID_ENCRYPTOR"; EncryptorThumbprint = ("A" * 40) }
    $badTypeChk = Test-EncryptorTypeContract -EncryptorType "INVALID_ENCRYPTOR"
    if ($badEncChk.State -eq "UnsupportedEncryptor" -and -not $badEncChk.Ok -and -not $badTypeChk.Ok) {
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_UNSUPP_ENCRYPTOR" -Status "PASS" -ActualExit 13 -ActualResult "INVALID_ENCRYPTOR_REJECTED")
    } else {
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_UNSUPP_ENCRYPTOR" -Status "FAILED" -ActualResult "FAILED_TO_REJECT")
        $unexpectedFailures++
    }

    # F-17: Certificate-based encryption gate (policy-bound with actual SQL thumbprint read)
    if ($EncryptionCertName) {
        $obsCertThumb = [string](Scalar-Sql $master "SELECT CONVERT(VARCHAR(40), thumbprint, 2) FROM master.sys.certificates WHERE name = @cn;" @{ "@cn" = $EncryptionCertName })
        $certPol = Test-CertificatePolicyMatch -PolicyCertName ([string]$targetEntry.approvedEncryptionCertName) -RequestedCertName $EncryptionCertName -ExpectedThumbprint ([string]$targetEntry.expectedCertificateThumbprint) -ObservedThumbprint $obsCertThumb
        if (-not $certPol.Ok) { throw $certPol.Reason }
        $quotedCert = ConvertTo-SqlQuotedIdentifier -Name $EncryptionCertName
        if (-not $quotedCert.Ok) { throw $quotedCert.Reason }
        $encBak = "${runDir}${sep}enc.bak"
        $encBakSql = $encBak.Replace("'", "''")
        $encEntry = Invoke-TrackedBackup "BACKUP_ENC_CREATE" $master "BACKUP DATABASE [$srcDb] TO DISK = N'$encBakSql' WITH CHECKSUM, ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = $($quotedCert.Quoted));" "enc.bak" $encBak "EncryptedBackup" "BACKUP DATABASE WITH ENCRYPTION" $verifiedContainerId
        if ($null -ne $encEntry) {
            Run-RestoreAndReconcile "E5_ENCRYPTED_RESTORE" $plannedDbs.EncryptionRestore "EncryptionRestore" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", $EncryptionCertName, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.EncryptionRestore) @("M03Full", "M03Diff", "M03Log") @()
            [void](Invoke-RestoreDrillScenario "ENC_NEG_MISSING_CERT" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", "RF_NonExistent_Cert_$runId", "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", "${allowedPrefix}EncMiss_$runId") 15 "${allowedPrefix}EncMiss_$runId" @($encBak))
            if ($NoPrivateKeyCertName) {
                [void](Invoke-RestoreDrillScenario "ENC_NEG_NO_PRIVATE_KEY" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", $NoPrivateKeyCertName, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", "${allowedPrefix}EncNoPk_$runId") 15 "${allowedPrefix}EncNoPk_$runId" @($encBak))
            } else {
                [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_NO_PRIVATE_KEY" -Status "BLOCKED" -Reason "No -NoPrivateKeyCertName supplied.")
            }
            if ($WrongThumbprintCertName) {
                [void](Invoke-RestoreDrillScenario "ENC_NEG_WRONG_THUMBPRINT" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", $WrongThumbprintCertName, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", "${allowedPrefix}EncWrongTp_$runId") 15 "${allowedPrefix}EncWrongTp_$runId" @($encBak))
            } else {
                [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_WRONG_THUMBPRINT" -Status "BLOCKED" -Reason "No -WrongThumbprintCertName supplied.")
            }
        }
    } else {
        foreach ($encSc in @("BACKUP_ENC_CREATE", "E5_ENCRYPTED_RESTORE", "ENC_NEG_MISSING_CERT", "ENC_NEG_NO_PRIVATE_KEY", "ENC_NEG_WRONG_THUMBPRINT")) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $encSc -Status "BLOCKED" -Reason "Mandatory -EncryptionCertName not supplied.")
        }
    }

    $expectedRestoredSet = @($dbResources | Where-Object { -not $_.isSentinel -and $_.resourceRole -ne "Source" } | ForEach-Object {
        @{
            ResourceId           = $_.resourceId
            DatabaseName         = $_.databaseName
            DatabaseId           = $_.databaseId
            DatabaseGuid         = $_.databaseGuid
            FamilyGuid           = $_.familyGuid
            TargetServerIdentity = $_.targetServerIdentity
        }
    })
    $dbccSetCheck = Test-DbccDatabaseIdentitySet -ExpectedDatabases $expectedRestoredSet -DbccResults @($dbccResultRecords)
    if ($dbccAllOk -and $dbccSetCheck.Ok) {
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "DBCC_CHECKDB_ALL_RESTORES" -Status "PASS" -ActualExit 0 -ActualResult "EXACT_IDENTITY_SET_VERIFIED_$($dbccSetCheck.VerifiedCount)")
    } else {
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "DBCC_CHECKDB_ALL_RESTORES" -Status "FAILED" -ActualResult $dbccSetCheck.Code -Reason $dbccSetCheck.Reason)
    }
}
finally {
    if ($preflightPassed) {
        # Database cleanup (F-12 / F-20)
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "CLEANUP_DATABASES" -Status "RUNNING")
        $dbCleanOk = $true
        foreach ($entry in $dbResources) {
            if ($entry.isSentinel -eq $true) {
                $orphanedResources.Add([ordered]@{ name = $entry.databaseName; resourceType = "Database"; intentionalSentinel = $true; reason = "CollisionSentinel intentionally preserved." })
                continue
            }
            try {
                $marker = Get-DbOwnershipMarker $csCheck.Builder.ConnectionString $entry.databaseName
                $chk = Test-DatabaseOwnershipForCleanup `
                    -DatabaseName $entry.databaseName `
                    -AllowedPrefix $allowedPrefix `
                    -ExpectedRunId $runId `
                    -ExpectedRole $entry.resourceRole `
                    -ExpectedRepositorySha $ExpectedBaselineSha `
                    -ExpectedDatabaseName $entry.databaseName `
                    -ExpectedTargetServer $obsServer `
                    -ObservedRunId $marker.RunId `
                    -ObservedRole $marker.Role `
                    -ObservedRepositorySha $marker.RepositorySha `
                    -ObservedCreatedUtc $marker.CreatedUtc `
                    -ObservedTargetServer $obsServer `
                    -ManifestState $entry.resourceState `
                    -IsSentinel $false
                if (-not $chk.Ok) {
                    $dbCleanOk = $false; $cleanupFailures++
                    Record-DbTransition $entry "PreservedForInvestigation" "Cleanup" "BLOCKED" "CLEANUP_DATABASES" -CleanupStatus "PRESERVED" -CleanupError $chk.Reason
                    $orphanedResources.Add([ordered]@{ name = $entry.databaseName; resourceType = "Database"; intentionalSentinel = $false; reason = $chk.Reason })
                    continue
                }
                Record-DbTransition $entry "CleanupStarted" "DROP DATABASE" "STARTED" "CLEANUP_DATABASES" -CleanupStatus "IN_PROGRESS"
                Exec-Sql $master "ALTER DATABASE [$($entry.databaseName)] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$($entry.databaseName)];"
                $stillThere = Scalar-Sql $master "SELECT DB_ID(@d);" @{ "@d" = $entry.databaseName }
                if ($null -ne $stillThere -and -not ($stillThere -is [System.DBNull])) {
                    $dbCleanOk = $false; $cleanupFailures++
                    Record-DbTransition $entry "CleanupFailed" "DROP DATABASE" "STILL_EXISTS" "CLEANUP_DATABASES" -CleanupStatus "FAILED"
                } else {
                    Record-DbTransition $entry "Cleaned" "DROP DATABASE" "OK" "CLEANUP_DATABASES" -CleanupStatus "CLEANED"
                }
            } catch {
                $dbCleanOk = $false; $cleanupFailures++
                Record-DbTransition $entry "CleanupFailed" "DROP DATABASE" "FAILED" "CLEANUP_DATABASES" -CleanupStatus "FAILED" -CleanupError $_.Exception.GetType().Name
                $orphanedResources.Add([ordered]@{ name = $entry.databaseName; resourceType = "Database"; intentionalSentinel = $false; reason = "Cleanup exception ($($_.Exception.GetType().Name))." })
            }
        }
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "CLEANUP_DATABASES" -Status $(if ($dbCleanOk) { "PASS" } else { "FAILED" }) -ActualExit $(if ($dbCleanOk) { 0 } else { 1 }) -CleanupStatus $(if ($dbCleanOk) { "CLEANED" } else { "FAILED" }))

        # File cleanup (F-13 / F-20): revalidate path, delete individually, verify absent, check rmdir exit
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "CLEANUP_BACKUP_FILES" -Status "RUNNING")
        $fileCleanOk = $true
        if ($runDirCreated) {
            if ($verifiedContainerId) {
                $ownerCheck = (& docker exec $verifiedContainerId cat $ownerMarkerFile 2>&1)
                if ($LASTEXITCODE -eq 0 -and ([string]$ownerCheck).Trim() -eq $runId) {
                    foreach ($fe in $fileResources) {
                        if (-not $fe.ownershipVerified) {
                            $fileCleanOk = $false; $cleanupFailures++
                            Record-FileTransition $fe "PreservedForInvestigation" "FileCleanup" "UNVERIFIED" "CLEANUP_BACKUP_FILES" -CleanupStatus "PRESERVED"
                            continue
                        }
                        Record-FileTransition $fe "CleanupStarted" "rm" "STARTED" "CLEANUP_BACKUP_FILES" -CleanupStatus "IN_PROGRESS"
                        & docker exec $verifiedContainerId rm -- $fe.canonicalPath
                        if ($LASTEXITCODE -ne 0) {
                            $fileCleanOk = $false; $cleanupFailures++
                            Record-FileTransition $fe "CleanupFailed" "rm" "EXIT_$LASTEXITCODE" "CLEANUP_BACKUP_FILES" -CleanupStatus "FAILED"
                        } else {
                            & docker exec $verifiedContainerId test ! -e $fe.canonicalPath
                            if ($LASTEXITCODE -ne 0) {
                                $fileCleanOk = $false; $cleanupFailures++
                                Record-FileTransition $fe "CleanupFailed" "rm" "STILL_EXISTS" "CLEANUP_BACKUP_FILES" -CleanupStatus "FAILED"
                            } else {
                                Record-FileTransition $fe "Cleaned" "rm" "OK" "CLEANUP_BACKUP_FILES" -CleanupStatus "CLEANED"
                            }
                        }
                    }
                    & docker exec $verifiedContainerId rmdir -- $runDir
                    if ($LASTEXITCODE -ne 0) {
                        $fileCleanOk = $false; $cleanupFailures++
                        $orphanedResources.Add([ordered]@{ dir = $runDir; resourceType = "BackupDirectory"; intentionalSentinel = $false; reason = "rmdir failed or directory not empty." })
                    }
                } else {
                    $fileCleanOk = $false; $cleanupFailures++
                    $orphanedResources.Add([ordered]@{ dir = $runDir; resourceType = "BackupDirectory"; intentionalSentinel = $false; reason = "Run dir ownership marker mismatch; preserved." })
                }
            } elseif ((Test-Path -LiteralPath $ownerMarkerFile) -and (Get-Content -LiteralPath $ownerMarkerFile -Raw).Trim() -eq $runId) {
                foreach ($fe in $fileResources) {
                    $pCheck = Test-SafeBackupPath -ApprovedRoot $SqlServerBackupRoot -CandidatePath $fe.canonicalPath -IsLinuxPath $false
                    if (-not $fe.ownershipVerified -or -not $pCheck.Ok) {
                        $fileCleanOk = $false; $cleanupFailures++
                        Record-FileTransition $fe "PreservedForInvestigation" "FileCleanup" "UNVERIFIED_OR_UNSAFE_PATH" "CLEANUP_BACKUP_FILES" -CleanupStatus "PRESERVED"
                        continue
                    }
                    try {
                        Record-FileTransition $fe "CleanupStarted" "Remove-Item" "STARTED" "CLEANUP_BACKUP_FILES" -CleanupStatus "IN_PROGRESS"
                        if (Test-Path -LiteralPath $fe.canonicalPath) { Remove-Item -LiteralPath $fe.canonicalPath -Force -ErrorAction Stop }
                        if (Test-Path -LiteralPath $fe.canonicalPath) {
                            $fileCleanOk = $false; $cleanupFailures++
                            Record-FileTransition $fe "CleanupFailed" "Remove-Item" "STILL_EXISTS" "CLEANUP_BACKUP_FILES" -CleanupStatus "FAILED"
                        } else {
                            Record-FileTransition $fe "Cleaned" "Remove-Item" "OK" "CLEANUP_BACKUP_FILES" -CleanupStatus "CLEANED"
                        }
                    } catch {
                        $fileCleanOk = $false; $cleanupFailures++
                        Record-FileTransition $fe "CleanupFailed" "Remove-Item" "FAILED" "CLEANUP_BACKUP_FILES" -CleanupStatus "FAILED" -CleanupError $_.Exception.GetType().Name
                    }
                }
                if (Test-Path -LiteralPath $runDir) {
                    try { Remove-Item -LiteralPath $runDir -ErrorAction Stop }
                    catch { $fileCleanOk = $false; $cleanupFailures++; $orphanedResources.Add([ordered]@{ dir = $runDir; resourceType = "BackupDirectory"; intentionalSentinel = $false; reason = "Run dir not empty or removal failed." }) }
                }
            } else {
                $fileCleanOk = $false; $cleanupFailures++
                $orphanedResources.Add([ordered]@{ dir = $runDir; resourceType = "BackupDirectory"; intentionalSentinel = $false; reason = "Windows run dir ownership marker mismatch; preserved." })
            }
        }
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "CLEANUP_BACKUP_FILES" -Status $(if ($fileCleanOk) { "PASS" } else { "FAILED" }) -ActualExit $(if ($fileCleanOk) { 0 } else { 1 }) -CleanupStatus $(if ($fileCleanOk) { "CLEANED" } else { "FAILED" }))
    }

    $manifest.completedUtc = [DateTimeOffset]::UtcNow.ToString("o")
    $journalCheck = if (Test-Path -LiteralPath $journalPath -PathType Leaf) { Test-JournalIntegrity -JournalPath $journalPath -ExpectedRunId $runId -ExpectedEvidenceRoot $runEvDir -ValidateEvidenceFiles } else { @{ Ok = $false; Reason = "Journal missing" } }
    $evOk = $journalCheck.Ok -and ($script:evidencePubFailures -eq 0)
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "EVIDENCE_FINAL_VERIFY" -Status $(if ($evOk) { "PASS" } else { "FAILED" }) -ActualExit $(if ($evOk) { 0 } else { 1 }))

    # Freeze operational snapshot BEFORE publishing immutable candidate-manifest.json (F-16)
    $manifest.scenarios = @($scenarioRegistry)
    $manifest.databases = @($dbResources)
    $manifest.files = @($fileResources)
    $manifest.orphanedResources = @($orphanedResources)

    $preFinal = Resolve-M03FinalStatus `
        -PreflightPassed $preflightPassed `
        -Scenarios @($scenarioRegistry) `
        -DatabaseResources @($dbResources) `
        -FileResources @($fileResources) `
        -OrphanedResources @($orphanedResources) `
        -CleanupFailures $cleanupFailures `
        -UnexpectedFailures $unexpectedFailures `
        -DockerUnavailable $dockerUnavailable `
        -MutationsStarted $mutationsStarted `
        -EvidenceValidationPassed $evOk `
        -SqlIntegrationExecuted $sqlIntegrationExecuted `
        -CompletionReceiptVerified $true `
        -RequireDockerIdentity (-not [string]::IsNullOrWhiteSpace($LinuxContainerName)) `
        -DockerIdentityVerified $dockerIdentityVerified

    $manifest.finalStatus = if ($preFinal.FinalStatus -eq "COMPLETED") { "OPERATIONAL_CHECKS_PASSED_PENDING_COMPLETION_RECEIPT" } else { $preFinal.FinalStatus }
    $manifest.finalStatusReasons = @($preFinal.Reasons)

    $regPub = Publish-EvidenceAtomicNoOverwrite -DestinationPath $scenarioRegistryPath -EvidenceObject @($scenarioRegistry) -RunId $runId
    $candPub = Publish-EvidenceAtomicNoOverwrite -DestinationPath $candidateManifestPath -EvidenceObject $manifest -RunId $runId
    $reqCount = @($scenarioRegistry | Where-Object { $_.required -eq $true }).Count
    $passCount = @($scenarioRegistry | Where-Object { $_.required -eq $true -and $_.status -eq "PASS" }).Count
    $dockerReq = (-not [string]::IsNullOrWhiteSpace($LinuxContainerName))

    $expectedDbResIds = @($dbResources | ForEach-Object { [string]$_.resourceId })
    $expectedFileResIds = @($fileResources | ForEach-Object { [string]$_.resourceId })
    $candValidPre = if ($candPub.Ok) { Test-CandidateManifest -CandidateManifestPath $candidateManifestPath -TrustedRunId $runId -TrustedRepositorySha $ExpectedBaselineSha -TrustedPolicySha256 $polSha -ExpectedRequiredScenarioIds $script:RequiredM03ScenarioIds -ExpectedScenarioRegistry @($scenarioRegistry) -ExpectedDatabaseResourceIds $expectedDbResIds -ExpectedFileResourceIds $expectedFileResIds } else { @{ Ok = $false; Reason = "Candidate publication failed." } }
    if ($evOk -and $regPub.Ok -and $candPub.Ok -and $candValidPre.Ok -and $preFinal.FinalStatus -ceq "COMPLETED") {
        $recPub = Publish-CompletionReceipt `
            -ReceiptPath $receiptPath `
            -RunId $runId `
            -CandidateManifestPath $candidateManifestPath `
            -JournalPath $journalPath `
            -ScenarioRegistryPath $scenarioRegistryPath `
            -FinalStatus "COMPLETED" `
            -RepositorySha $ExpectedBaselineSha `
            -ApprovedPolicySha256 $polSha `
            -RequiredScenarioCount $reqCount `
            -PassedScenarioCount $passCount `
            -ResourceVerificationResult "PASS" `
            -CleanupVerificationResult "PASS" `
            -DockerIdentityRequired $dockerReq `
            -DockerIdentityResult $(if ($dockerIdentityVerified) { "PASS" } else { "NOT_APPLICABLE" }) `
            -SqlIntegrationExecuted $sqlIntegrationExecuted `
            -SqlIntegrationResult "PASS"
        if ($recPub.Ok) {
            $indVerify = Test-CompletionReceipt `
                -ReceiptPath $receiptPath `
                -ExpectedEvidenceDir $runEvDir `
                -TrustedRunId $runId `
                -TrustedRepositorySha $ExpectedBaselineSha `
                -TrustedPolicySha256 $polSha `
                -ExpectedRequiredScenarioIds $script:RequiredM03ScenarioIds `
                -ExpectedDatabaseResourceIds $expectedDbResIds `
                -ExpectedFileResourceIds $expectedFileResIds `
                -DockerIdentityRequired $dockerReq `
                -SqlIntegrationRequired $true
            $completionReceiptVerified = $indVerify.Ok
            if (-not $completionReceiptVerified) {
                $manifest.finalStatus = "COMPLETION_UNVERIFIED"
                $manifest.finalStatusReasons = @("Post-publication receipt verification failed: $($indVerify.Reason)")
            }
        }
    } else {
        # Never emit a CompletionReceipt for non-completed runs; write execution-result.json instead.
        [void](Publish-EvidenceAtomicNoOverwrite -DestinationPath $executionResultPath -EvidenceObject ([ordered]@{
            schemaVersion = "1.0"
            artifactType  = "RetailFlow.M03.ExecutionResult"
            runId         = $runId
            finalStatus   = $preFinal.FinalStatus
            reasons       = @($preFinal.Reasons)
            completedUtc  = $manifest.completedUtc
        }) -RunId $runId)
    }

    $final = Resolve-M03FinalStatus `
        -PreflightPassed $preflightPassed `
        -Scenarios @($scenarioRegistry) `
        -DatabaseResources @($dbResources) `
        -FileResources @($fileResources) `
        -OrphanedResources @($orphanedResources) `
        -CleanupFailures $cleanupFailures `
        -UnexpectedFailures $unexpectedFailures `
        -DockerUnavailable $dockerUnavailable `
        -MutationsStarted $mutationsStarted `
        -EvidenceValidationPassed ($evOk -and $candPub.Ok) `
        -SqlIntegrationExecuted $sqlIntegrationExecuted `
        -CompletionReceiptVerified $completionReceiptVerified `
        -RequireDockerIdentity (-not [string]::IsNullOrWhiteSpace($LinuxContainerName)) `
        -DockerIdentityVerified $dockerIdentityVerified

    # Candidate manifest is immutable once hashed; receipt is the terminal authority.
    $manifest.finalStatus = $final.FinalStatus
    $manifest.finalStatusReasons = @($final.Reasons)
    $master.Dispose()
}

Write-Output "=== SQL_INTEGRATION SUMMARY: FinalStatus=$($manifest.finalStatus), UnexpectedFailures=$unexpectedFailures, CleanupFailures=$cleanupFailures, ReceiptVerified=$completionReceiptVerified ==="
if ($manifest.finalStatus -ne "COMPLETED") { exit 1 }
