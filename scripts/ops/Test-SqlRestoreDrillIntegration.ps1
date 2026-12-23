<#
.SYNOPSIS
    RetailFlow M0.3 Disposable SQL Server 2022 Integration Test Harness (F-10..F-20 Remediated).
.DESCRIPTION
    Executes full TLS, trust-anchor, master DB_NAME(), identity, SQL Server 2022, Docker
    context/image-digest authenticity, and ALL-resource collision preflight BEFORE any mutation.
    Uses:
      - Authoritative 22-scenario registry & Resolve-M03FinalStatus predicate (F-10).
      - Separate source extended-property creation & restored-DB reconciliation with sp_updateextendedproperty (F-11).
      - Complete persisted database resource manifest (F-12) and backup file lifecycle manifest (F-13).
      - Append-only JSONL journal (events.jsonl) & atomic non-overwriting evidence publication (F-16).
      - Mandatory encryption gate (positive + negative scenarios; missing cert -> BLOCKED, never COMPLETED) (F-17).
      - Genuine data recovery point verification for FULL, FULL+DIFF, FULL+DIFF+LOG, and multi-set FILE=2 (F-19).
      - Strict ownership-verified cleanup for DBs & files (never drops unmarked DBs or sentinels; no rm -rf) (F-20).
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

# F-16: Per-run evidence structure outside the repository
$evRoot = Split-Path -Parent $EvidenceOutputPath
if (-not $evRoot) { $evRoot = $env:TEMP }
$runEvDir = Join-Path $evRoot $runId
$scenariosDir = Join-Path $runEvDir "scenarios"
$procLogsDir = Join-Path $runEvDir "process-logs"
$diagDir = Join-Path $runEvDir "resource-diagnostics"
$journalPath = Join-Path $runEvDir "events.jsonl"
$manifestPath = if (Test-Path -LiteralPath $EvidenceOutputPath -PathType Container) { Join-Path $runEvDir "manifest.json" } else { $EvidenceOutputPath }

$scenarioRegistry = New-M03ScenarioRegistry
$dbResources = New-Object System.Collections.Generic.List[hashtable]
$fileResources = New-Object System.Collections.Generic.List[hashtable]
$orphanedResources = New-Object System.Collections.Generic.List[hashtable]

$manifest = [ordered]@{
    schemaVersion                  = "2.0"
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
    startedUtc                     = $startedUtc.ToString("o")
    completedUtc                   = ""
    dockerContext                  = ""
    verifiedContainerId            = ""
    verifiedImageDigest            = ""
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

function Sync-ManifestAndPublish([switch]$AllowSameRunReplace) {
    $manifest.scenarios = @($scenarioRegistry)
    $manifest.databases = @($dbResources)
    $manifest.files = @($fileResources)
    $manifest.orphanedResources = @($orphanedResources)
    $pub = Publish-EvidenceAtomicNoOverwrite -DestinationPath $manifestPath -EvidenceObject $manifest -RunId $runId -AllowSameRunReplace:$AllowSameRunReplace
    if (-not $pub.Ok) {
        Write-Warning "Evidence publication warning: $($pub.Reason)"
        return $false
    }
    return $true
}

function Record-DbTransition($Entry, [string]$NewState, [string]$Operation, [string]$Result, [string]$CreatedUtc = "", [string]$RestoreCreatedUtc = "", [string]$OwnershipMarkerStatus = "", [string]$CleanupStatus = "", [string]$CleanupError = "") {
    $tx = Update-DatabaseResourceManifest -Entry $Entry -NewState $NewState -CreatedUtc $CreatedUtc -RestoreCreatedUtc $RestoreCreatedUtc -OwnershipMarkerStatus $OwnershipMarkerStatus -CleanupStatus $CleanupStatus -CleanupError $CleanupError
    [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -ResourceType "Database" -ResourceId $Entry.databaseName -PreviousState $tx.PreviousState -NewState $tx.NewState -Operation $Operation -Result $Result -Details @{ role = $Entry.resourceRole; isSentinel = $Entry.isSentinel })
    [void](Sync-ManifestAndPublish -AllowSameRunReplace)
}

function Record-FileTransition($Entry, [string]$NewState, [string]$Operation, [string]$Result, $SizeBytes = $null, [string]$Sha256 = "", $BackupSetMetadata = $null, [bool]$SetOwnershipVerified = $false, [string]$CleanupStatus = "", [string]$CleanupError = "") {
    $tx = Update-BackupFileResourceManifest -Entry $Entry -NewState $NewState -SizeBytes $SizeBytes -Sha256 $Sha256 -BackupSetMetadata $BackupSetMetadata -SetOwnershipVerified:$SetOwnershipVerified -CleanupStatus $CleanupStatus -CleanupError $CleanupError
    [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -ResourceType "BackupFile" -ResourceId $Entry.relativePath -PreviousState $tx.PreviousState -NewState $tx.NewState -Operation $Operation -Result $Result -Details @{ role = $Entry.fileRole; sqlOp = $Entry.expectedSqlOperation })
    [void](Sync-ManifestAndPublish -AllowSameRunReplace)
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
        $r = $cmd.ExecuteReader()
        try {
            while ($r.Read()) {
                $k = [string]$r["name"]
                $v = if ($r.IsDBNull(1)) { "" } else { [string]$r["val"] }
                $raw[$k] = $v
            }
        } finally { $r.Close(); $r.Dispose(); $cmd.Dispose() }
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
        # Update existing ResourceRole property (do NOT blindly re-add source properties or overwrite CreatedUtc)
        Exec-Sql $c "EXEC sys.sp_updateextendedproperty @name=N'RetailFlow.M0.ResourceRole', @value=@v;" @{ "@v" = $DestinationRole }
        # Add separate RestoreCreatedUtc provenance property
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

function Invoke-RestoreDrillScenario([string]$ScenarioId, [string[]]$ExtraArgs, [int]$ExpectedExit, [string[]]$ResourceRefs = @()) {
    $scEv = Join-Path $scenariosDir "${ScenarioId}.json"
    $stdoutFile = Join-Path $procLogsDir "${ScenarioId}.out"
    $stderrFile = Join-Path $procLogsDir "${ScenarioId}.err"
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "RUNNING" -ResourceRefs $ResourceRefs)
    $baseArgs = @(
        "-NoProfile", "-File", $drillScript,
        "-TargetPolicyPath", $TargetPolicyPath,
        "-TrustedPolicyAnchorEnvVar", $TrustedPolicyAnchorEnvVar,
        "-TargetEnvironment", $TargetEnvironment,
        "-RequestedPurpose", $RequestedPurpose,
        "-ExpectedBaselineSha", $ExpectedBaselineSha,
        "-ConnectionStringEnvVar", $ConnectionStringEnvVar,
        "-MinimumExpectedTables", "2",
        "-EvidenceOutputPath", $scEv
    )
    if ($TrustedPolicyAnchorFile) { $baseArgs += @("-TrustedPolicyAnchorFile", $TrustedPolicyAnchorFile) }
    if ($LinuxContainerName) { $baseArgs += @("-LinuxContainerName", $LinuxContainerName) }
    if ($SqlClientAssemblyPath) { $baseArgs += @("-SqlClientAssemblyPath", $SqlClientAssemblyPath) }
    $allArgs = $baseArgs + $ExtraArgs
    $proc = Start-Process -FilePath $psExe -ArgumentList $allArgs -NoNewWindow -Wait -PassThru -RedirectStandardOutput $stdoutFile -RedirectStandardError $stderrFile
    $ok = ($proc.ExitCode -eq $ExpectedExit)
    $st = if ($ok) { "PASS" } else { "FAIL" }
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status $st -ActualExit $proc.ExitCode -ActualResult $(if ($ok) { "MATCHED_EXPECTED" } else { "UNEXPECTED_EXIT" }) -EvidenceFile $scEv -ResourceRefs $ResourceRefs)
    [void](Write-JournalEvent -JournalPath $journalPath -RunId $runId -ResourceType "Scenario" -ResourceId $ScenarioId -PreviousState "RUNNING" -NewState $st -Operation "Invoke-SqlRestoreDrill" -Result "ExitCode=$($proc.ExitCode)" -Details @{ expectedExit = $ExpectedExit })
    [void](Sync-ManifestAndPublish -AllowSameRunReplace)
    if ($ok) { Write-Output "PASS [$($proc.ExitCode)]: $ScenarioId" }
    else { $script:unexpectedFailures++; Write-Output "FAIL [got=$($proc.ExitCode), expected=$ExpectedExit]: $ScenarioId" }
    return $proc.ExitCode
}

function Invoke-TrackedBackup([string]$ScenarioId, $MasterConn, [string]$BackupSql, [string]$RelPath, [string]$FullPath, [string]$FileRole, [string]$OpName, [string]$ContainerId) {
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "RUNNING" -ResourceRefs @($RelPath))
    $fEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath $RelPath -CanonicalPath $FullPath -FileRole $FileRole -ExpectedSqlOperation $OpName
    $fileResources.Add($fEntry)
    Record-FileTransition $fEntry "CreationStarted" $OpName "STARTED"
    try {
        Exec-Sql $MasterConn $BackupSql
        $exists = [int](Scalar-Sql $MasterConn "SELECT file_exists FROM sys.dm_os_file_exists(@p);" @{ "@p" = $FullPath })
        if ($exists -ne 1) {
            Record-FileTransition $fEntry "CreationFailed" $OpName "MISSING_AFTER_BACKUP"
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAIL" -ActualResult "FILE_MISSING" -ResourceRefs @($RelPath))
            $script:unexpectedFailures++
            return $null
        }
        $sz = $null
        if (-not $isLinuxPath -and (Test-Path -LiteralPath $FullPath)) {
            $sz = (Get-Item -LiteralPath $FullPath).Length
        } elseif ($ContainerId) {
            $szOut = (& docker exec $ContainerId stat -c '%s' -- $FullPath 2>&1)
            if ($LASTEXITCODE -eq 0 -and ([string]$szOut).Trim() -match '^\d+$') { $sz = [long]([string]$szOut).Trim() }
        }
        Record-FileTransition $fEntry "Verified" $OpName "OK" -SizeBytes $sz -SetOwnershipVerified $true
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "PASS" -ActualExit 0 -ActualResult "BACKUP_VERIFIED" -ResourceRefs @($RelPath))
        return $fEntry
    } catch {
        $exists = 0
        try { $exists = [int](Scalar-Sql $MasterConn "SELECT file_exists FROM sys.dm_os_file_exists(@p);" @{ "@p" = $FullPath }) } catch { }
        $failState = if ($exists -eq 1) { "Partial" } else { "CreationFailed" }
        Record-FileTransition $fEntry $failState $OpName "EXCEPTION:$($_.Exception.GetType().Name)"
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAIL" -ActualResult $failState -Reason $_.Exception.GetType().Name -ResourceRefs @($RelPath))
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
$preflightPassed = $false; $verifiedContainerId = ""; $allowedPrefix = "RF_Int_"
$unexpectedFailures = 0; $cleanupFailures = 0; $runDirCreated = $false; $obsServer = ""
$dbccAllOk = $true; $dbccCheckedCount = 0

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
    if ($targetEntry.allowedDestinationDbPrefix) { $allowedPrefix = [string]$targetEntry.allowedDestinationDbPrefix }

    if ($LinuxContainerName) {
        $ctxName = (& docker context show 2>&1).Trim()
        if ($LASTEXITCODE -ne 0) { throw "Failed to query active Docker context." }
        $ctxEp = (& docker context inspect $ctxName --format '{{.Endpoints.docker.Host}}' 2>&1).Trim()
        if ($LASTEXITCODE -ne 0) { throw "Failed to inspect Docker context '$ctxName'." }
        $approvedCtx = if ($targetEntry.PSObject.Properties.Name -contains "approvedDockerContext") { [string]$targetEntry.approvedDockerContext } else { "" }
        $ctxChk = Test-DockerContextLocal -ContextName $ctxName -DockerEndpoint $ctxEp -ApprovedContextName $approvedCtx
        if (-not $ctxChk.Ok) { throw $ctxChk.Reason }
        $manifest.dockerContext = $ctxChk.ContextName

        $ij = (& docker inspect $LinuxContainerName 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "docker inspect failed for '$LinuxContainerName'." }
        $inspectObj = ($ij | ConvertFrom-Json)[0]
        $imgInspectObj = $null
        if ($inspectObj.Image) {
            $imgJson = (& docker image inspect ([string]$inspectObj.Image) 2>&1) -join "`n"
            if ($LASTEXITCODE -eq 0) { $imgInspectObj = ($imgJson | ConvertFrom-Json)[0] }
        }
        $approvedDigests = if ($targetEntry.PSObject.Properties.Name -contains "approvedImageDigests" -and $null -ne $targetEntry.approvedImageDigests) { @($targetEntry.approvedImageDigests) } else { @() }
        $expectedArch = if ($targetEntry.PSObject.Properties.Name -contains "expectedArchitecture") { [string]$targetEntry.expectedArchitecture } else { "" }
        $expectedPort = if ($targetEntry.PSObject.Properties.Name -contains "expectedHostPort" -and $targetEntry.expectedHostPort) { [int]$targetEntry.expectedHostPort } else { 0 }
        $cidChk = Test-DockerContainerIdentity -InspectObj $inspectObj -ExpectedSqlMachineName $obsMachine -ApprovedImageDigests $approvedDigests -ImageInspectObj $imgInspectObj -ExpectedHostPort $expectedPort -ExpectedArchitecture $expectedArch
        if (-not $cidChk.Ok) { throw $cidChk.Reason }
        $verifiedContainerId = $cidChk.ContainerId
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
    [void](Sync-ManifestAndPublish)

    # --- F-13: Create isolated per-run backup directory + ownership marker ---
    $ownerEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath ".run-owner" -CanonicalPath $ownerMarkerFile -FileRole "OwnershipMarker" -ExpectedSqlOperation "WRITE_OWNER_MARKER"
    $fileResources.Add($ownerEntry)
    Record-FileTransition $ownerEntry "CreationStarted" "CREATE_RUN_DIR" "STARTED"
    if ($verifiedContainerId) {
        & docker exec $verifiedContainerId sh -c 'test ! -e "$1" && mkdir -p "$1" && printf "%s" "$2" > "$3"' _ $runDir $runId $ownerMarkerFile
        if ($LASTEXITCODE -ne 0) {
            Record-FileTransition $ownerEntry "CreationFailed" "CREATE_RUN_DIR" "FAILED"
            throw "Failed to create isolated container run dir '$runDir'."
        }
        $runDirCreated = $true
        Record-FileTransition $ownerEntry "Verified" "CREATE_RUN_DIR" "OK" -SetOwnershipVerified $true
    } else {
        if (Test-Path -LiteralPath $runDir) {
            Record-FileTransition $ownerEntry "CreationFailed" "CREATE_RUN_DIR" "COLLISION"
            throw "Run directory '$runDir' already exists."
        }
        New-Item -ItemType Directory -Path $runDir -Force | Out-Null
        Set-Content -LiteralPath $ownerMarkerFile -Value $runId -Encoding ASCII
        $runDirCreated = $true
        Record-FileTransition $ownerEntry "Verified" "CREATE_RUN_DIR" "OK" -SizeBytes ((Get-Item -LiteralPath $ownerMarkerFile).Length) -SetOwnershipVerified $true
    }

    # --- F-11 / F-12: Create & ownership-mark synthetic source DB ---
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "SRC_DB_CREATE_OWNERSHIP" -Status "RUNNING" -ResourceRefs @($plannedDbs.Source))
    $srcDb = $plannedDbs.Source
    $srcEntry = New-DatabaseResourceEntry -RunId $runId -DatabaseName $srcDb -ResourceRole "Source" -ExpectedPrefix $allowedPrefix -RepositorySha $ExpectedBaselineSha -TargetServerIdentity $obsServer -CreationOperation "CREATE DATABASE"
    $dbResources.Add($srcEntry)
    Record-DbTransition $srcEntry "CreationStarted" "CREATE DATABASE" "STARTED"
    Exec-Sql $master "CREATE DATABASE [$srcDb];"
    Record-DbTransition $srcEntry "Created" "CREATE DATABASE" "OK"
    try {
        $srcCreatedUtc = Add-SourceDbOwnershipMarkers $csCheck.Builder.ConnectionString $srcDb "Source" $runId $ExpectedBaselineSha
        Record-DbTransition $srcEntry "OwnershipVerified" "Add-SourceDbOwnershipMarkers" "OK" -CreatedUtc $srcCreatedUtc -OwnershipMarkerStatus "VERIFIED"
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "SRC_DB_CREATE_OWNERSHIP" -Status "PASS" -ActualExit 0 -ActualResult "OWNERSHIP_VERIFIED" -ResourceRefs @($srcDb))
    } catch {
        Record-DbTransition $srcEntry "OwnershipUnknown" "Add-SourceDbOwnershipMarkers" "FAILED" -OwnershipMarkerStatus "FAILED"
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "SRC_DB_CREATE_OWNERSHIP" -Status "FAIL" -Reason $_.Exception.GetType().Name)
        throw
    }
    Exec-Sql $master "ALTER DATABASE [$srcDb] SET RECOVERY FULL;"

    # Seed synthetic schema + git-derived migrations + FULL point marker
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
    $multiEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath "multi.bak" -CanonicalPath $multiBak -FileRole "MultiSetBackup" -ExpectedSqlOperation "BACKUP DATABASE (NOINIT)"
    $fileResources.Add($multiEntry)
    Record-FileTransition $multiEntry "CreationStarted" "BACKUP DATABASE (set 1)" "STARTED"
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBakSql' WITH CHECKSUM;"

    $sc = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $sc.Open()
    try { Exec-Sql $sc "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'M03Diff');" } finally { $sc.Dispose() }
    $null = Invoke-TrackedBackup "BACKUP_DIFF_CREATE" $master "BACKUP DATABASE [$srcDb] TO DISK = N'$diffBakSql' WITH DIFFERENTIAL, CHECKSUM;" "diff.bak" $diffBak "DiffBackup" "BACKUP DATABASE WITH DIFFERENTIAL" $verifiedContainerId
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBakSql' WITH CHECKSUM, NOINIT;"
    if ([int](Scalar-Sql $master "SELECT file_exists FROM sys.dm_os_file_exists(@p);" @{ "@p" = $multiBak }) -ne 1) {
        Record-FileTransition $multiEntry "CreationFailed" "BACKUP DATABASE (set 2 NOINIT)" "MISSING"
        throw "Multi-set backup file missing after NOINIT append."
    }
    Record-FileTransition $multiEntry "Verified" "BACKUP DATABASE (set 2 NOINIT)" "OK" -SetOwnershipVerified $true

    $sc = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $sc.Open()
    try { Exec-Sql $sc "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'M03Log');" } finally { $sc.Dispose() }
    $null = Invoke-TrackedBackup "BACKUP_LOG_CREATE" $master "BACKUP LOG [$srcDb] TO DISK = N'$logTrnSql' WITH CHECKSUM;" "log1.trn" $logTrn "LogBackup" "BACKUP LOG" $verifiedContainerId

    # Helper to restore, reconcile inherited ownership markers (F-11), and verify recovered rows (F-19)
    function Run-RestoreAndReconcile([string]$ScenarioId, [string]$DestDb, [string]$Role, [string[]]$ExtraArgs, [string[]]$ExpectedRows, [string[]]$ForbiddenRows) {
        $dEntry = New-DatabaseResourceEntry -RunId $runId -DatabaseName $DestDb -ResourceRole $Role -ExpectedPrefix $allowedPrefix -RepositorySha $ExpectedBaselineSha -TargetServerIdentity $obsServer -CreationOperation "RESTORE DATABASE"
        $dbResources.Add($dEntry)
        Record-DbTransition $dEntry "CreationStarted" "RESTORE DATABASE" "STARTED"
        $exit = Invoke-RestoreDrillScenario $ScenarioId $ExtraArgs 0 @($DestDb)
        if ($exit -ne 0) {
            Record-DbTransition $dEntry "RestoreFailed" "RESTORE DATABASE" "EXIT_$exit"
            $script:dbccAllOk = $false
            return
        }
        $script:dbccCheckedCount++
        Record-DbTransition $dEntry "Created" "RESTORE DATABASE" "OK"
        try {
            $rec = Reconcile-RestoredDbOwnershipMarkers $csCheck.Builder.ConnectionString $DestDb "Source" $Role $runId $ExpectedBaselineSha
            Record-DbTransition $dEntry "OwnershipVerified" "Reconcile-RestoredDbOwnershipMarkers" "OK" -CreatedUtc $rec.SourceCreatedUtc -RestoreCreatedUtc $rec.RestoreCreatedUtc -OwnershipMarkerStatus "RECONCILED_VERIFIED"
        } catch {
            Record-DbTransition $dEntry "OwnershipUnknown" "Reconcile-RestoredDbOwnershipMarkers" "FAILED" -OwnershipMarkerStatus "MISMATCH"
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAIL" -Reason "Ownership reconciliation failed")
            $script:unexpectedFailures++
            return
        }
        $rows = Get-StoreMarkerNames $csCheck.Builder.ConnectionString $DestDb
        $missingExp = @($ExpectedRows | Where-Object { $rows -notcontains $_ })
        $foundForb = @($ForbiddenRows | Where-Object { $rows -contains $_ })
        if ($missingExp.Count -gt 0 -or $foundForb.Count -gt 0) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $ScenarioId -Status "FAIL" -Reason "Recovered data mismatch (missing=$($missingExp -join ','), forbidden=$($foundForb -join ',')).")
            $script:unexpectedFailures++
        }
    }

    Run-RestoreAndReconcile "E1_FULL_RESTORE" $plannedDbs.FullRestore "FullRestore" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.FullRestore) @("M03Full") @("M03Diff", "M03Log")
    Run-RestoreAndReconcile "E2_FULL_DIFF_RESTORE" $plannedDbs.DiffRestore "DiffRestore" @("-FullBackupPath", $fullBak, "-DifferentialBackupPath", $diffBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.DiffRestore) @("M03Full", "M03Diff") @("M03Log")
    Run-RestoreAndReconcile "E3_FULL_DIFF_LOG_RESTORE" $plannedDbs.LogRestore "LogRestore" @("-FullBackupPath", $fullBak, "-DifferentialBackupPath", $diffBak, "-LogBackupPaths", $logTrn, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.LogRestore) @("M03Full", "M03Diff", "M03Log") @()
    [void](Invoke-RestoreDrillScenario "E4A_MULTISET_AMBIGUOUS" @("-FullBackupPath", $multiBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.MultiSetRestore) 13 @($plannedDbs.MultiSetRestore))
    Run-RestoreAndReconcile "E4B_MULTISET_FILE2_RESTORE" $plannedDbs.MultiSetRestore "MultiSetRestore" @("-FullBackupPath", $multiBak, "-FullBackupPosition", "2", "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.MultiSetRestore) @("M03Full", "M03Diff") @("M03Log")

    # Collision sentinel (separate RunId; NEVER eligible for cleanup)
    $sentDb = $plannedDbs.CollisionSentinel
    $sentEntry = New-DatabaseResourceEntry -RunId "SENTINEL-$runId" -DatabaseName $sentDb -ResourceRole "CollisionSentinel" -ExpectedPrefix $allowedPrefix -RepositorySha $ExpectedBaselineSha -TargetServerIdentity $obsServer -CreationOperation "CREATE DATABASE (SENTINEL)" -IsSentinel $true
    $dbResources.Add($sentEntry)
    Exec-Sql $master "CREATE DATABASE [$sentDb];"
    $sentCreatedUtc = Add-SourceDbOwnershipMarkers $csCheck.Builder.ConnectionString $sentDb "CollisionSentinel" "SENTINEL-$runId" $ExpectedBaselineSha
    Record-DbTransition $sentEntry "OwnershipVerified" "Add-SourceDbOwnershipMarkers" "OK" -CreatedUtc $sentCreatedUtc -OwnershipMarkerStatus "SENTINEL_VERIFIED"
    $sentDbIdBefore = Scalar-Sql $master "SELECT DB_ID(@d);" @{ "@d" = $sentDb }
    $sentExit = Invoke-RestoreDrillScenario "F8_COLLISION_SENTINEL" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $sentDb) 14 @($sentDb)
    $sentDbIdAfter = Scalar-Sql $master "SELECT DB_ID(@d);" @{ "@d" = $sentDb }
    $sentMarkerAfter = Get-DbOwnershipMarker $csCheck.Builder.ConnectionString $sentDb
    if ($sentExit -ne 14 -or $sentDbIdBefore -ne $sentDbIdAfter -or $sentMarkerAfter.RunId -ne "SENTINEL-$runId" -or $sentMarkerAfter.Role -ne "CollisionSentinel") {
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "F8_COLLISION_SENTINEL" -Status "FAIL" -Reason "Sentinel DB identity/marker changed after negative test.")
        $unexpectedFailures++
    }
    Record-DbTransition $sentEntry "PreservedForInvestigation" "PreserveSentinel" "INTENTIONAL_SENTINEL"

    # File collision safety negative test (verify existing file preserved)
    $collFile = "${runDir}${sep}collision_test.bak"
    $collEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath "collision_test.bak" -CanonicalPath $collFile -FileRole "CollisionSentinelFile" -ExpectedSqlOperation "FILE_COLLISION_TEST"
    $fileResources.Add($collEntry)
    if ($verifiedContainerId) {
        & docker exec $verifiedContainerId sh -c 'printf "SENTINEL" > "$1"' _ $collFile
    } else {
        Set-Content -LiteralPath $collFile -Value "SENTINEL" -Encoding ASCII -NoNewline
    }
    Record-FileTransition $collEntry "Verified" "CreateCollisionFile" "OK" -SetOwnershipVerified $true
    [void](Invoke-RestoreDrillScenario "FILE_COLLISION_SAFETY" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", "${allowedPrefix}FileColl_$runId", "-RestoreDataDirectory", $runDir, "-RestoreLogDirectory", $runDir) 14 @($collFile))

    # F-17: Mandatory Encryption Gate
    if ($EncryptionCertName) {
        $encBak = "${runDir}${sep}enc.bak"
        $encBakSql = $encBak.Replace("'", "''")
        $encEntry = Invoke-TrackedBackup "BACKUP_ENC_CREATE" $master "BACKUP DATABASE [$srcDb] TO DISK = N'$encBakSql' WITH CHECKSUM, ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = [$EncryptionCertName]);" "enc.bak" $encBak "EncryptedBackup" "BACKUP DATABASE WITH ENCRYPTION" $verifiedContainerId
        if ($null -ne $encEntry) {
            Run-RestoreAndReconcile "E5_ENCRYPTED_RESTORE" $plannedDbs.EncryptionRestore "EncryptionRestore" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", $EncryptionCertName, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.EncryptionRestore) @("M03Full", "M03Diff", "M03Log") @()
            [void](Invoke-RestoreDrillScenario "ENC_NEG_MISSING_CERT" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", "RF_NonExistent_Cert_$runId", "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", "${allowedPrefix}EncMiss_$runId") 15 @($encBak))
            if ($NoPrivateKeyCertName) {
                [void](Invoke-RestoreDrillScenario "ENC_NEG_NO_PRIVATE_KEY" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", $NoPrivateKeyCertName, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", "${allowedPrefix}EncNoPk_$runId") 15 @($encBak))
            } else {
                [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_NO_PRIVATE_KEY" -Status "BLOCKED" -Reason "No -NoPrivateKeyCertName supplied.")
            }
            if ($WrongThumbprintCertName) {
                [void](Invoke-RestoreDrillScenario "ENC_NEG_WRONG_THUMBPRINT" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", $WrongThumbprintCertName, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", "${allowedPrefix}EncWrongTp_$runId") 15 @($encBak))
            } else {
                [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_WRONG_THUMBPRINT" -Status "BLOCKED" -Reason "No -WrongThumbprintCertName supplied.")
            }
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "ENC_NEG_UNSUPP_ENCRYPTOR" -Status "BLOCKED" -Reason "Requires isolated asymmetric-key encrypted backup fixture on disposable SQL 2022 instance.")
        }
    } else {
        foreach ($encSc in @("BACKUP_ENC_CREATE", "E5_ENCRYPTED_RESTORE", "ENC_NEG_MISSING_CERT", "ENC_NEG_NO_PRIVATE_KEY", "ENC_NEG_WRONG_THUMBPRINT", "ENC_NEG_UNSUPP_ENCRYPTOR")) {
            [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId $encSc -Status "BLOCKED" -Reason "Mandatory -EncryptionCertName not supplied.")
        }
    }

    if ($dbccAllOk -and $dbccCheckedCount -ge 4) {
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "DBCC_CHECKDB_ALL_RESTORES" -Status "PASS" -ActualExit 0 -ActualResult "CHECKED_$dbccCheckedCount")
    } else {
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "DBCC_CHECKDB_ALL_RESTORES" -Status "FAIL" -ActualResult "CHECKED_$dbccCheckedCount")
    }
}
finally {
    if ($preflightPassed) {
        # Database cleanup (F-11 / F-12 / F-20)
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
                    Record-DbTransition $entry "PreservedForInvestigation" "Cleanup" "BLOCKED" -CleanupStatus "PRESERVED" -CleanupError $chk.Reason
                    $orphanedResources.Add([ordered]@{ name = $entry.databaseName; resourceType = "Database"; intentionalSentinel = $false; reason = $chk.Reason })
                    continue
                }
                Record-DbTransition $entry "CleanupStarted" "DROP DATABASE" "STARTED" -CleanupStatus "IN_PROGRESS"
                Exec-Sql $master "ALTER DATABASE [$($entry.databaseName)] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$($entry.databaseName)];"
                Record-DbTransition $entry "Cleaned" "DROP DATABASE" "OK" -CleanupStatus "CLEANED"
            } catch {
                $dbCleanOk = $false; $cleanupFailures++
                Record-DbTransition $entry "CleanupFailed" "DROP DATABASE" "FAILED" -CleanupStatus "FAILED" -CleanupError $_.Exception.GetType().Name
                $orphanedResources.Add([ordered]@{ name = $entry.databaseName; resourceType = "Database"; intentionalSentinel = $false; reason = "Cleanup exception ($($_.Exception.GetType().Name))." })
            }
        }
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "CLEANUP_DATABASES" -Status $(if ($dbCleanOk) { "PASS" } else { "FAIL" }) -ActualExit $(if ($dbCleanOk) { 0 } else { 1 }) -CleanupStatus $(if ($dbCleanOk) { "CLEANED" } else { "FAILED" }))

        # File cleanup (F-13 / F-20): no rm -rf, delete only manifest-owned files, verify empty rmdir
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "CLEANUP_BACKUP_FILES" -Status "RUNNING")
        $fileCleanOk = $true
        if ($runDirCreated) {
            if ($verifiedContainerId) {
                $ownerCheck = (& docker exec $verifiedContainerId cat $ownerMarkerFile 2>&1)
                if ($LASTEXITCODE -eq 0 -and ([string]$ownerCheck).Trim() -eq $runId) {
                    foreach ($fe in $fileResources) {
                        if (-not $fe.ownershipVerified) {
                            $fileCleanOk = $false; $cleanupFailures++
                            Record-FileTransition $fe "PreservedForInvestigation" "FileCleanup" "UNVERIFIED" -CleanupStatus "PRESERVED"
                            $orphanedResources.Add([ordered]@{ file = $fe.canonicalPath; resourceType = "BackupFile"; intentionalSentinel = $false; reason = "File ownership not verified." })
                            continue
                        }
                        Record-FileTransition $fe "CleanupStarted" "rm" "STARTED" -CleanupStatus "IN_PROGRESS"
                        & docker exec $verifiedContainerId rm -- $fe.canonicalPath
                        if ($LASTEXITCODE -ne 0) {
                            $fileCleanOk = $false; $cleanupFailures++
                            Record-FileTransition $fe "CleanupFailed" "rm" "EXIT_$LASTEXITCODE" -CleanupStatus "FAILED"
                            $orphanedResources.Add([ordered]@{ file = $fe.canonicalPath; resourceType = "BackupFile"; intentionalSentinel = $false; reason = "Linux container file cleanup failed (exit $LASTEXITCODE)." })
                        } else {
                            Record-FileTransition $fe "Cleaned" "rm" "OK" -CleanupStatus "CLEANED"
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
                    if (-not $fe.ownershipVerified) {
                        $fileCleanOk = $false; $cleanupFailures++
                        Record-FileTransition $fe "PreservedForInvestigation" "FileCleanup" "UNVERIFIED" -CleanupStatus "PRESERVED"
                        continue
                    }
                    try {
                        Record-FileTransition $fe "CleanupStarted" "Remove-Item" "STARTED" -CleanupStatus "IN_PROGRESS"
                        if (Test-Path -LiteralPath $fe.canonicalPath) { Remove-Item -LiteralPath $fe.canonicalPath -Force -ErrorAction Stop }
                        Record-FileTransition $fe "Cleaned" "Remove-Item" "OK" -CleanupStatus "CLEANED"
                    } catch {
                        $fileCleanOk = $false; $cleanupFailures++
                        Record-FileTransition $fe "CleanupFailed" "Remove-Item" "FAILED" -CleanupStatus "FAILED" -CleanupError $_.Exception.GetType().Name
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
        [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "CLEANUP_BACKUP_FILES" -Status $(if ($fileCleanOk) { "PASS" } else { "FAIL" }) -ActualExit $(if ($fileCleanOk) { 0 } else { 1 }) -CleanupStatus $(if ($fileCleanOk) { "CLEANED" } else { "FAILED" }))
    }

    $manifest.completedUtc = [DateTimeOffset]::UtcNow.ToString("o")
    $evOk = (Test-Path -LiteralPath $journalPath -PathType Leaf) -and (Sync-ManifestAndPublish -AllowSameRunReplace)
    [void](Update-M03ScenarioState -Registry $scenarioRegistry -ScenarioId "EVIDENCE_FINAL_VERIFY" -Status $(if ($evOk) { "PASS" } else { "FAIL" }) -ActualExit $(if ($evOk) { 0 } else { 1 }))

    $final = Resolve-M03FinalStatus `
        -PreflightPassed $preflightPassed `
        -Scenarios @($scenarioRegistry) `
        -DatabaseResources @($dbResources) `
        -FileResources @($fileResources) `
        -OrphanedResources @($orphanedResources) `
        -CleanupFailures $cleanupFailures `
        -UnexpectedFailures $unexpectedFailures `
        -EvidenceValidationPassed $evOk

    $manifest.finalStatus = $final.FinalStatus
    $manifest.finalStatusReasons = @($final.Reasons)
    [void](Sync-ManifestAndPublish -AllowSameRunReplace)
    $master.Dispose()
}

Write-Output "=== SQL_INTEGRATION SUMMARY: FinalStatus=$($manifest.finalStatus), UnexpectedFailures=$unexpectedFailures, CleanupFailures=$cleanupFailures ==="
if ($manifest.finalStatus -ne "COMPLETED") { exit 1 }
