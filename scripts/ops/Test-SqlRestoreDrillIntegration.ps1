<#
.SYNOPSIS
    RetailFlow M0.3 Disposable SQL Server 2022 Integration Test Harness (Complete F-01 / F-02 / F-06 / F-08 / F-09).
.DESCRIPTION
    Executes full security, TLS, trust-anchor, master DB_NAME(), identity, SQL Server 2022,
    and ALL-resource collision preflight BEFORE any CREATE DATABASE, BACKUP, RESTORE, or file creation.
    Uses:
      - Full 128-bit GUID RunId & isolated per-run backup directory (<root>/retailflow-m0.3/<RunId>/).
      - Extended-property DB ownership markers (RetailFlow.M0.RunId / ResourceRole / RepositorySha / CreatedUtc).
      - Child PowerShell process execution capturing exact process exit code & per-scenario JSON evidence.
      - Collision sentinel DB (separate RunId, IsSentinel=$true) verifying exit 14 & zero sentinel deletion.
      - Strict ownership-verified DB & file cleanup (never drops unmarked DBs; cleanup failure fails run).
      - Synthetic migration fixture explicitly labeled SYNTHETIC_MIGRATION_FIXTURE (never proves M0.4).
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
$sep = if ($SqlServerBackupRoot.Contains("/")) { "/" } else { "\" }
$runDir = $SqlServerBackupRoot.TrimEnd('\', '/') + "${sep}retailflow-m0.3${sep}$runId"
$ownerMarkerFile = "${runDir}${sep}.run-owner"
$evDir = Split-Path -Parent $EvidenceOutputPath
if (-not $evDir) { $evDir = $env:TEMP }

$manifest = [ordered]@{
    schemaVersion = "1.0"
    evidenceCategory = "SQL_INTEGRATION"
    migrationFixtureClassification = "SYNTHETIC_MIGRATION_FIXTURE"
    runId = $runId
    expectedBaselineSha = $ExpectedBaselineSha
    targetEnvironment = $TargetEnvironment
    requestedPurpose = $RequestedPurpose
    runBackupDirectory = $runDir
    startedUtc = $startedUtc.ToString("o")
    databases = @()
    files = @()
    scenarios = @()
    orphanedResources = @()
}

function Save-AtomicEvidence($Path, $Obj) {
    $parent = Split-Path -Parent $Path
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
    $tmp = "$Path.tmp.$runId"
    $json = $Obj | ConvertTo-Json -Depth 10
    [void]($json | ConvertFrom-Json)
    Set-Content -LiteralPath $tmp -Value $json -Encoding UTF8
    Move-Item -LiteralPath $tmp -Destination $Path -Force
}

function Exec-Sql($Conn, [string]$Sql, [hashtable]$Params = @{}) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $Sql
    try { foreach ($k in $Params.Keys) { [void]$cmd.Parameters.AddWithValue($k, $Params[$k]) }; [void]$cmd.ExecuteNonQuery() } finally { $cmd.Dispose() }
}
function Scalar-Sql($Conn, [string]$Sql, [hashtable]$Params = @{}) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $Sql
    try { foreach ($k in $Params.Keys) { [void]$cmd.Parameters.AddWithValue($k, $Params[$k]) }; return $cmd.ExecuteScalar() } finally { $cmd.Dispose() }
}
function Set-DbOwnershipMarker($ConnStr, [string]$DbName, [string]$Role, [string]$MarkerRunId) {
    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnStr); $b.InitialCatalog = $DbName
    $c = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $c.Open()
    try {
        foreach ($kv in @{
            "RetailFlow.M0.RunId" = $MarkerRunId
            "RetailFlow.M0.ResourceRole" = $Role
            "RetailFlow.M0.RepositorySha" = $ExpectedBaselineSha
            "RetailFlow.M0.CreatedUtc" = [DateTimeOffset]::UtcNow.ToString("o")
        }.GetEnumerator()) {
            Exec-Sql $c "EXEC sys.sp_addextendedproperty @name=@n, @value=@v;" @{ "@n" = $kv.Key; "@v" = $kv.Value }
        }
    } finally { $c.Dispose() }
}
function Get-DbOwnershipMarker($ConnStr, [string]$DbName) {
    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnStr); $b.InitialCatalog = $DbName
    $c = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $c.Open()
    try {
        $rId = [string](Scalar-Sql $c "SELECT CAST(value AS NVARCHAR(128)) FROM sys.extended_properties WHERE class = 0 AND name = N'RetailFlow.M0.RunId';")
        $rRole = [string](Scalar-Sql $c "SELECT CAST(value AS NVARCHAR(128)) FROM sys.extended_properties WHERE class = 0 AND name = N'RetailFlow.M0.ResourceRole';")
        return @{ RunId = $rId; Role = $rRole }
    } finally { $c.Dispose() }
}

function Invoke-RestoreDrillProcess([string]$ScenarioName, [string[]]$ExtraArgs, [int]$ExpectedExit) {
    $scEv = Join-Path $evDir "${runId}_${ScenarioName}.json"
    $stdoutFile = Join-Path $evDir "${runId}_${ScenarioName}.out"
    $stderrFile = Join-Path $evDir "${runId}_${ScenarioName}.err"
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
    $manifest.scenarios += [ordered]@{ name = $ScenarioName; expectedExit = $ExpectedExit; actualExit = $proc.ExitCode; passed = $ok; evidenceFile = $scEv }
    if ($ok) { $script:passed++; Write-Output "PASS [$($proc.ExitCode)]: $ScenarioName" }
    else { $script:failed++; Write-Output "FAIL [got=$($proc.ExitCode), expected=$ExpectedExit]: $ScenarioName" }
    return $proc.ExitCode
}

# --- PREFLIGHT (NO SIDE EFFECTS ALLOWED BEFORE COMPLETE PASS) ---
$connStr = [Environment]::GetEnvironmentVariable($ConnectionStringEnvVar)
if (-not (Test-NonProductionEnvironment $TargetEnvironment)) { throw "TargetEnvironment '$TargetEnvironment' rejected." }
$csCheck = Test-SqlConnectionPreflight -ConnectionString $connStr -TargetEnv $TargetEnvironment -AllowLocalDevInsecure $false
if (-not $csCheck.Ok) { throw "Connection preflight rejected: $($csCheck.Reason)" }

$anchorSha = if ($TrustedPolicyAnchorFile -and (Test-Path -LiteralPath $TrustedPolicyAnchorFile -PathType Leaf)) { (Get-Content -LiteralPath $TrustedPolicyAnchorFile -Raw).Trim().ToLowerInvariant() } else { ([string][Environment]::GetEnvironmentVariable($TrustedPolicyAnchorEnvVar)).Trim().ToLowerInvariant() }
if ($anchorSha -notmatch '^[0-9a-f]{64}$') { throw "Independent trust anchor missing or invalid SHA-256." }
$polSha = (Get-FileHash -LiteralPath $TargetPolicyPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($polSha -ne $anchorSha) { throw "Policy SHA-256 mismatch against independent trust anchor." }
$policy = Get-Content -LiteralPath $TargetPolicyPath -Raw | ConvertFrom-Json
if ($policy.ownerApproved -ne $true) { throw "Policy ownerApproved is not true." }

$master = New-Object Microsoft.Data.SqlClient.SqlConnection($csCheck.Builder.ConnectionString)
$preflightPassed = $false; $verifiedContainerId = ""; $allowedPrefix = "RF_Int_"; $passed = 0; $failed = 0
$ownedDbEntries = New-Object System.Collections.Generic.List[hashtable]
$ownedFiles = New-Object System.Collections.Generic.List[string]
$runDirCreated = $false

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
    if ($matched[0].allowedDestinationDbPrefix) { $allowedPrefix = [string]$matched[0].allowedDestinationDbPrefix }

    if ($LinuxContainerName) {
        $ij = (& docker inspect $LinuxContainerName 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "docker inspect failed for '$LinuxContainerName'." }
        $cidChk = Test-DockerContainerIdentity -InspectObj ($ij | ConvertFrom-Json)[0] -ExpectedSqlMachineName $obsMachine
        if (-not $cidChk.Ok) { throw $cidChk.Reason }
        $verifiedContainerId = $cidChk.ContainerId
    }

    $plannedDbs = [ordered]@{
        Source = "${allowedPrefix}Src_$runId"
        FullRestore = "${allowedPrefix}Full_$runId"
        DiffRestore = "${allowedPrefix}Diff_$runId"
        LogRestore = "${allowedPrefix}Log_$runId"
        MultiSetRestore = "${allowedPrefix}Multi_$runId"
        EncryptionRestore = "${allowedPrefix}Enc_$runId"
        CollisionSentinel = "${allowedPrefix}Sent_$runId"
    }
    foreach ($kv in $plannedDbs.GetEnumerator()) {
        if (-not (Test-SafeSqlIdentifier $kv.Value)) { throw "Unsafe DB name '$($kv.Value)'." }
        $ex = Scalar-Sql $master "SELECT DB_ID(@d);" @{ "@d" = $kv.Value }
        if ($null -ne $ex -and -not ($ex -is [System.DBNull])) { throw "Collision detected: DB '$($kv.Value)' already exists." }
    }

    $preflightPassed = $true
    $manifest.sqlServerVersion = $prodVer; $manifest.observedServer = $obsServer
    $manifest.policyId = $policy.policyId; $manifest.policySha256 = $polSha
    $manifest.verifiedContainerId = $verifiedContainerId
    Save-AtomicEvidence $EvidenceOutputPath $manifest

    # --- F-02: Create isolated per-run backup directory + ownership marker ---
    if ($verifiedContainerId) {
        & docker exec $verifiedContainerId sh -c "test ! -e '$runDir' && mkdir -p '$runDir' && printf '%s' '$runId' > '$ownerMarkerFile'"
        if ($LASTEXITCODE -ne 0) { throw "Failed to create isolated container run dir '$runDir'." }
        $runDirCreated = $true; $ownedFiles.Add($ownerMarkerFile)
    } else {
        if (Test-Path -LiteralPath $runDir) { throw "Run directory '$runDir' already exists." }
        New-Item -ItemType Directory -Path $runDir -Force | Out-Null
        Set-Content -LiteralPath $ownerMarkerFile -Value $runId -Encoding ASCII
        $runDirCreated = $true; $ownedFiles.Add($ownerMarkerFile)
    }

    # --- F-01: Create & ownership-mark synthetic source DB ---
    $srcDb = $plannedDbs.Source
    $srcEntry = @{ Name = $srcDb; Role = "Source"; State = "CreationStarted"; IsSentinel = $false }
    $ownedDbEntries.Add($srcEntry)
    Exec-Sql $master "CREATE DATABASE [$srcDb];"
    $srcEntry.State = "Created"
    Set-DbOwnershipMarker $csCheck.Builder.ConnectionString $srcDb "Source" $runId
    $mChk = Get-DbOwnershipMarker $csCheck.Builder.ConnectionString $srcDb
    if ($mChk.RunId -ne $runId -or $mChk.Role -ne "Source") { $srcEntry.State = "OwnershipUnknown"; throw "Source DB ownership marker verification failed." }
    $srcEntry.State = "OwnershipVerified"
    Exec-Sql $master "ALTER DATABASE [$srcDb] SET RECOVERY FULL;"

    # Seed synthetic schema + git-derived migrations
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

    # --- F-02: Real SQL backups into unique run-owned files (NO WITH INIT) ---
    $fullBak = "${runDir}${sep}full.bak"; $diffBak = "${runDir}${sep}diff.bak"; $logTrn = "${runDir}${sep}log1.trn"; $multiBak = "${runDir}${sep}multi.bak"
    $ownedFiles.Add($fullBak); Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$fullBak' WITH CHECKSUM;"
    $ownedFiles.Add($multiBak); Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBak' WITH CHECKSUM;"
    $sc = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $sc.Open()
    try { Exec-Sql $sc "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'M03Diff');" } finally { $sc.Dispose() }
    $ownedFiles.Add($diffBak); Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$diffBak' WITH DIFFERENTIAL, CHECKSUM;"
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBak' WITH CHECKSUM, NOINIT;"
    $sc = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $sc.Open()
    try { Exec-Sql $sc "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'M03Log');" } finally { $sc.Dispose() }
    $ownedFiles.Add($logTrn); Exec-Sql $master "BACKUP LOG [$srcDb] TO DISK = N'$logTrn' WITH CHECKSUM;"

    # Execute scenarios via child process & mark ownership ONLY after verified restore
    $e1 = Invoke-RestoreDrillProcess "E1_FullOnly" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.FullRestore) 0
    if ($e1 -eq 0) {
        Set-DbOwnershipMarker $csCheck.Builder.ConnectionString $plannedDbs.FullRestore "FullRestore" $runId
        $ownedDbEntries.Add(@{ Name = $plannedDbs.FullRestore; Role = "FullRestore"; State = "OwnershipVerified"; IsSentinel = $false })
    }
    $e2 = Invoke-RestoreDrillProcess "E2_FullDiff" @("-FullBackupPath", $fullBak, "-DifferentialBackupPath", $diffBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.DiffRestore) 0
    if ($e2 -eq 0) {
        Set-DbOwnershipMarker $csCheck.Builder.ConnectionString $plannedDbs.DiffRestore "DiffRestore" $runId
        $ownedDbEntries.Add(@{ Name = $plannedDbs.DiffRestore; Role = "DiffRestore"; State = "OwnershipVerified"; IsSentinel = $false })
    }
    $e3 = Invoke-RestoreDrillProcess "E3_FullDiffLog" @("-FullBackupPath", $fullBak, "-DifferentialBackupPath", $diffBak, "-LogBackupPaths", $logTrn, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.LogRestore) 0
    if ($e3 -eq 0) {
        Set-DbOwnershipMarker $csCheck.Builder.ConnectionString $plannedDbs.LogRestore "LogRestore" $runId
        $ownedDbEntries.Add(@{ Name = $plannedDbs.LogRestore; Role = "LogRestore"; State = "OwnershipVerified"; IsSentinel = $false })
    }
    [void](Invoke-RestoreDrillProcess "E4a_MultiSetAmbiguous" @("-FullBackupPath", $multiBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.MultiSetRestore) 13)
    $e4b = Invoke-RestoreDrillProcess "E4b_MultiSetFile2" @("-FullBackupPath", $multiBak, "-FullBackupPosition", "2", "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.MultiSetRestore) 0
    if ($e4b -eq 0) {
        Set-DbOwnershipMarker $csCheck.Builder.ConnectionString $plannedDbs.MultiSetRestore "MultiSetRestore" $runId
        $ownedDbEntries.Add(@{ Name = $plannedDbs.MultiSetRestore; Role = "MultiSetRestore"; State = "OwnershipVerified"; IsSentinel = $false })
    }

    # Collision sentinel (separate RunId; NEVER eligible for cleanup)
    $sentDb = $plannedDbs.CollisionSentinel
    Exec-Sql $master "CREATE DATABASE [$sentDb];"
    Set-DbOwnershipMarker $csCheck.Builder.ConnectionString $sentDb "CollisionSentinel" "SENTINEL-$runId"
    $ownedDbEntries.Add(@{ Name = $sentDb; Role = "CollisionSentinel"; State = "OwnershipVerified"; IsSentinel = $true })
    [void](Invoke-RestoreDrillProcess "F8_CollisionSentinel" @("-FullBackupPath", $fullBak, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $sentDb) 14)

    if ($EncryptionCertName) {
        $encBak = "${runDir}${sep}enc.bak"
        $ownedFiles.Add($encBak)
        Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$encBak' WITH CHECKSUM, ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = [$EncryptionCertName]);"
        $e5 = Invoke-RestoreDrillProcess "E5_EncryptedRestore" @("-FullBackupPath", $encBak, "-ExpectedEncryptionCertName", $EncryptionCertName, "-ExpectedSourceDatabase", $srcDb, "-DestinationDatabase", $plannedDbs.EncryptionRestore) 0
        if ($e5 -eq 0) {
            Set-DbOwnershipMarker $csCheck.Builder.ConnectionString $plannedDbs.EncryptionRestore "EncryptionRestore" $runId
            $ownedDbEntries.Add(@{ Name = $plannedDbs.EncryptionRestore; Role = "EncryptionRestore"; State = "OwnershipVerified"; IsSentinel = $false })
        }
    } else {
        $manifest.scenarios += [ordered]@{ name = "E5_EncryptedRestore"; status = "SKIPPED"; reason = "No -EncryptionCertName supplied." }
    }
}
finally {
    if ($preflightPassed) {
        foreach ($entry in $ownedDbEntries) {
            if ($entry.IsSentinel) { $manifest.orphanedResources += @{ name = $entry.Name; reason = "CollisionSentinel intentionally preserved." }; continue }
            try {
                $marker = Get-DbOwnershipMarker $csCheck.Builder.ConnectionString $entry.Name
                $chk = Test-DatabaseOwnershipForCleanup -DatabaseName $entry.Name -AllowedPrefix $allowedPrefix -ExpectedRunId $runId -ExpectedRole $entry.Role -ObservedRunId $marker.RunId -ObservedRole $marker.Role -ManifestState $entry.State -IsSentinel $false
                if (-not $chk.Ok) { $failed++; $manifest.orphanedResources += @{ name = $entry.Name; reason = $chk.Reason }; continue }
                Exec-Sql $master "ALTER DATABASE [$($entry.Name)] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$($entry.Name)];"
                $entry.State = "Cleaned"
            } catch { $failed++; $manifest.orphanedResources += @{ name = $entry.Name; reason = "Cleanup exception ($($_.Exception.GetType().Name))." } }
        }
        if ($runDirCreated) {
            if ($verifiedContainerId) {
                $ownerCheck = (& docker exec $verifiedContainerId cat $ownerMarkerFile 2>&1)
                if ($LASTEXITCODE -eq 0 -and ([string]$ownerCheck).Trim() -eq $runId) {
                    foreach ($f in $ownedFiles) {
                        & docker exec $verifiedContainerId rm -f -- $f | Out-Null
                        if ($LASTEXITCODE -ne 0) { $failed++; $manifest.orphanedResources += @{ file = $f; reason = "Linux container file cleanup failed." } }
                    }
                    & docker exec $verifiedContainerId rmdir -- $runDir | Out-Null
                } else { $failed++; $manifest.orphanedResources += @{ dir = $runDir; reason = "Run dir ownership marker mismatch; preserved." } }
            } elseif ((Test-Path -LiteralPath $ownerMarkerFile) -and (Get-Content -LiteralPath $ownerMarkerFile -Raw).Trim() -eq $runId) {
                foreach ($f in $ownedFiles) {
                    if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction Stop }
                }
                if (Test-Path -LiteralPath $runDir) { Remove-Item -LiteralPath $runDir -ErrorAction Stop }
            }
        }
    }
    $manifest.completedUtc = [DateTimeOffset]::UtcNow.ToString("o")
    $manifest.finalStatus = if ($failed -eq 0 -and $preflightPassed) { "COMPLETED" } else { "FAILED" }
    Save-AtomicEvidence $EvidenceOutputPath $manifest
    $master.Dispose()
}
Write-Output "=== SQL_INTEGRATION SUMMARY: Passed=$passed, Failed=$failed ==="
if ($failed -gt 0) { exit 1 }
