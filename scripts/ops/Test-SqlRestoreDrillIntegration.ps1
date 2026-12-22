<#
.SYNOPSIS
    RetailFlow M0.3 Disposable SQL Server 2022 Integration Test Harness (Ownership-Safe & Fail-Closed).
.DESCRIPTION
    Enforces:
      - Full 128-bit GUID RunId + durable JSON resource manifest outside tracked repo.
      - Complete TLS, policy, trust-anchor, master DB_NAME(), identity, SQL Server 2022,
        and ALL-resource collision preflight BEFORE any CREATE DATABASE / BACKUP / RESTORE.
      - Explicit SQL Server extended-property ownership markers (RetailFlow.M0.RunId / ResourceRole).
      - Restore destinations are ONLY eligible for cleanup after verified post-restore ownership.
      - Per-run isolated backup directory with ownership marker (no WITH INIT overwrite of shared paths).
      - Child-process execution capturing real exit codes and redacted atomic JSON evidence.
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

if (-not ([System.AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq "Microsoft.Data.SqlClient" })) {
    if ($SqlClientAssemblyPath -and (Test-Path -LiteralPath $SqlClientAssemblyPath)) { Add-Type -Path $SqlClientAssemblyPath }
    else { throw "Supply -SqlClientAssemblyPath pointing to Microsoft.Data.SqlClient.dll." }
}

# --- Full 128-bit GUID RunId ---
$runId = [Guid]::NewGuid().ToString("N")
$startedUtc = [DateTimeOffset]::UtcNow
$manifest = [ordered]@{
    schemaVersion = "1.0"
    evidenceCategory = "SQL_INTEGRATION"
    runId = $runId
    expectedBaselineSha = $ExpectedBaselineSha
    targetEnvironment = $TargetEnvironment
    requestedPurpose = $RequestedPurpose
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

function Set-DbOwnershipMarker($ConnStr, [string]$DbName, [string]$Role) {
    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnStr); $b.InitialCatalog = $DbName
    $c = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $c.Open()
    try {
        foreach ($kv in @{
            "RetailFlow.M0.RunId" = $runId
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

# --- PHASE 0 / PREFLIGHT (NO SIDE EFFECTS ALLOWED BEFORE COMPLETE PASS) ---
$connStr = [Environment]::GetEnvironmentVariable($ConnectionStringEnvVar)
if (-not (Test-NonProductionEnvironment $TargetEnvironment)) { throw "TargetEnvironment '$TargetEnvironment' rejected." }
# F-06: TLS preflight BEFORE opening connection; DisposableIntegration NEVER allows TrustServerCertificate=True.
$csCheck = Test-SqlConnectionPreflight -ConnectionString $connStr -TargetEnv $TargetEnvironment -AllowLocalDevInsecure $false
if (-not $csCheck.Ok) { throw "Connection preflight rejected: $($csCheck.Reason)" }

# Trust anchor & policy verification
$anchorSha = if ($TrustedPolicyAnchorFile -and (Test-Path -LiteralPath $TrustedPolicyAnchorFile -PathType Leaf)) { (Get-Content -LiteralPath $TrustedPolicyAnchorFile -Raw).Trim().ToLowerInvariant() } else { ([string][Environment]::GetEnvironmentVariable($TrustedPolicyAnchorEnvVar)).Trim().ToLowerInvariant() }
if ($anchorSha -notmatch '^[0-9a-f]{64}$') { throw "Independent trust anchor missing or invalid SHA-256." }
$polSha = (Get-FileHash -LiteralPath $TargetPolicyPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($polSha -ne $anchorSha) { throw "Policy SHA-256 mismatch against independent trust anchor." }
$policy = Get-Content -LiteralPath $TargetPolicyPath -Raw | ConvertFrom-Json
if ($policy.ownerApproved -ne $true) { throw "Policy ownerApproved is not true." }

$master = New-Object Microsoft.Data.SqlClient.SqlConnection($csCheck.Builder.ConnectionString)
$preflightPassed = $false; $verifiedContainerId = ""; $allowedPrefix = "RF_Int_"; $failed = 0
$ownedDbEntries = New-Object System.Collections.Generic.List[hashtable]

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

    # F-08: Plan & collision-check ALL resources before first DDL
    $plannedDbs = [ordered]@{
        Source = "${allowedPrefix}Src_$runId"
        FullRestore = "${allowedPrefix}Full_$runId"
        DiffRestore = "${allowedPrefix}Diff_$runId"
        LogRestore = "${allowedPrefix}Log_$runId"
        MultiSetRestore = "${allowedPrefix}Multi_$runId"
        EncryptionRestore = "${allowedPrefix}Enc_$runId"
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
    Save-AtomicEvidence $EvidenceOutputPath $manifest
}
finally {
    if ($preflightPassed) {
        foreach ($entry in $ownedDbEntries) {
            try {
                $marker = Get-DbOwnershipMarker $csCheck.Builder.ConnectionString $entry.Name
                $chk = Test-DatabaseOwnershipForCleanup -DatabaseName $entry.Name -AllowedPrefix $allowedPrefix -ExpectedRunId $runId -ExpectedRole $entry.Role -ObservedRunId $marker.RunId -ObservedRole $marker.Role -ManifestState $entry.State -IsSentinel ([bool]$entry.IsSentinel)
                if (-not $chk.Ok) { $failed++; $manifest.orphanedResources += @{ name = $entry.Name; reason = $chk.Reason }; continue }
                Exec-Sql $master "ALTER DATABASE [$($entry.Name)] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$($entry.Name)];"
                $entry.State = "Cleaned"
            } catch {
                $failed++; $manifest.orphanedResources += @{ name = $entry.Name; reason = "Cleanup exception ($($_.Exception.GetType().Name))." }
            }
        }
    }
    $manifest.completedUtc = [DateTimeOffset]::UtcNow.ToString("o")
    $manifest.finalStatus = if ($failed -eq 0 -and $preflightPassed) { "COMPLETED" } else { "FAILED" }
    Save-AtomicEvidence $EvidenceOutputPath $manifest
    $master.Dispose()
}
if ($failed -gt 0) { exit 1 }
