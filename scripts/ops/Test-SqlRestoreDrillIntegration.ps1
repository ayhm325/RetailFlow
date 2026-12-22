<#
.SYNOPSIS
    RetailFlow M0.3 Disposable SQL Server 2022 Integration Test Harness (Safety-First Preflight).
.DESCRIPTION
    Executes full security & target-policy preflight BEFORE any CREATE DATABASE, BACKUP,
    RESTORE, ALTER DATABASE, DROP DATABASE, or filesystem cleanup.
    Uses shared RestoreSafetyLib.ps1 and Invoke-SqlRestoreDrill.ps1 against a disposable
    SQL Server 2022 container with synthetic test data ONLY (never production data).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ConnectionStringEnvVar,
    [Parameter(Mandatory = $true)][string]$TargetPolicyPath,
    [string]$TrustedPolicyAnchorEnvVar = "RETAILFLOW_TRUSTED_POLICY_SHA256",
    [string]$TrustedPolicyAnchorFile = "",
    [Parameter(Mandatory = $true)][string]$SqlServerBackupDir,
    [Parameter(Mandatory = $true)][string]$ExpectedBaselineSha,
    [string]$TargetEnvironment = "DisposableIntegration",
    [string]$RequestedPurpose = "M0.3-Disposable-Integration",
    [string]$LinuxContainerName = "",
    [string]$EncryptionCertName = "",
    [string]$SqlClientAssemblyPath = "",
    [string]$EvidenceOutputPath = "",
    [switch]$AllowLocalDevInsecureTls
)
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$sharedLib = Join-Path $PSScriptRoot "RestoreSafetyLib.ps1"
$drillScript = Join-Path $PSScriptRoot "Invoke-SqlRestoreDrill.ps1"
. $sharedLib

# Load Microsoft.Data.SqlClient
if (-not ([System.AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq "Microsoft.Data.SqlClient" })) {
    if ($SqlClientAssemblyPath -and (Test-Path -LiteralPath $SqlClientAssemblyPath)) { Add-Type -Path $SqlClientAssemblyPath }
    else { throw "Supply -SqlClientAssemblyPath pointing to Microsoft.Data.SqlClient.dll." }
}

# --- PHASE B: MANDATORY PREFLIGHT BEFORE ANY SIDE EFFECT ---
$connStr = [Environment]::GetEnvironmentVariable($ConnectionStringEnvVar)
if ([string]::IsNullOrWhiteSpace($connStr)) { throw "Env var '$ConnectionStringEnvVar' is empty." }
if (-not (Test-NonProductionEnvironment $TargetEnvironment)) { throw "TargetEnvironment '$TargetEnvironment' rejected." }

# Resolve independent trust anchor
$anchorSha = ""
if ($TrustedPolicyAnchorFile -and (Test-Path -LiteralPath $TrustedPolicyAnchorFile -PathType Leaf)) {
    $anchorSha = (Get-Content -LiteralPath $TrustedPolicyAnchorFile -Raw).Trim().ToLowerInvariant()
} elseif ($TrustedPolicyAnchorEnvVar) {
    $anchorSha = [string][Environment]::GetEnvironmentVariable($TrustedPolicyAnchorEnvVar)
    if ($anchorSha) { $anchorSha = $anchorSha.Trim().ToLowerInvariant() }
}
if ($anchorSha -notmatch '^[0-9a-f]{64}$') { throw "Independent policy trust anchor missing or invalid SHA-256." }
if (-not (Test-Path -LiteralPath $TargetPolicyPath -PathType Leaf)) { throw "Target policy file not found." }
$polSha = (Get-FileHash -LiteralPath $TargetPolicyPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($polSha -ne $anchorSha) { throw "Target policy SHA-256 mismatch against independent trust anchor." }
$policy = Get-Content -LiteralPath $TargetPolicyPath -Raw | ConvertFrom-Json
if ($policy.ownerApproved -ne $true) { throw "Target policy ownerApproved is not true." }

# Control connection must explicitly target master
$builder = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($connStr)
if ($builder.InitialCatalog.Trim().ToLowerInvariant() -ne "master") { throw "Control connection must target Database=master." }

$master = New-Object Microsoft.Data.SqlClient.SqlConnection($builder.ConnectionString)
$preflightPassed = $false
$createdDbs = New-Object System.Collections.Generic.List[string]
$createdFiles = New-Object System.Collections.Generic.List[string]
$passed = 0; $failed = 0

function Exec-Sql($Conn, [string]$Sql) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $Sql
    try { [void]$cmd.ExecuteNonQuery() } finally { $cmd.Dispose() }
}
function Scalar-Sql($Conn, [string]$Sql) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $Sql
    try { return $cmd.ExecuteScalar() } finally { $cmd.Dispose() }
}
function Assert-Exit([int]$Actual, [int]$Expected, [string]$Label) {
    if ($Actual -eq $Expected) { $script:passed++; Write-Output "PASS [$Actual]: $Label" }
    else { $script:failed++; Write-Output "FAIL [got=$Actual, expected=$Expected]: $Label" }
}

try {
    $master.Open()
    $curDb = [string](Scalar-Sql $master "SELECT DB_NAME();")
    if ($curDb.Trim().ToLowerInvariant() -ne "master") { throw "SELECT DB_NAME() returned '$curDb', expected 'master'." }

    $obsServer = [string](Scalar-Sql $master "SELECT CAST(ISNULL(SERVERPROPERTY('ServerName'), @@SERVERNAME) AS NVARCHAR(256));")
    $obsMachine = [string](Scalar-Sql $master "SELECT CAST(SERVERPROPERTY('MachineName') AS NVARCHAR(256));")
    $obsInstance = [string](Scalar-Sql $master "SELECT CAST(ISNULL(SERVERPROPERTY('InstanceName'), 'DEFAULT') AS NVARCHAR(256));")
    $prodVer = [string](Scalar-Sql $master "SELECT CAST(SERVERPROPERTY('ProductVersion') AS NVARCHAR(64));")

    # Verify SQL Server 2022 (major version 16)
    $verChk = Test-SqlServer2022Version $prodVer
    if (-not $verChk.Ok) { throw $verChk.Reason }

    # Reject production markers & require exact policy match (server/machine/instance/env/purpose/prefix)
    if ($obsServer -match '(^|[^A-Za-z0-9])(prod|production|live)([^A-Za-z0-9]|$)') { throw "Production marker in server identity '$obsServer'." }
    $matched = @($policy.approvedTargets | Where-Object {
        $_.serverName -eq $obsServer -and $_.machineName -eq $obsMachine -and
        $_.instanceName -eq $obsInstance -and $_.environment -eq $TargetEnvironment -and
        $_.allowedPurpose -eq $RequestedPurpose
    })
    if ($matched.Count -ne 1) { throw "Target server '$obsServer' / '$obsMachine' / '$obsInstance' / '$TargetEnvironment' / '$RequestedPurpose' not authorized in policy." }

    $runId = [Guid]::NewGuid().ToString("N").Substring(0, 8)
    $prefix = if ($matched[0].allowedDestinationDbPrefix) { [string]$matched[0].allowedDestinationDbPrefix } else { "RF_Int_" }
    $srcDb = "${prefix}Src_$runId"
    $dstFull = "${prefix}Full_$runId"
    $dstDiff = "${prefix}Diff_$runId"
    $dstLog = "${prefix}Log_$runId"
    $dstMulti = "${prefix}Multi_$runId"

    foreach ($dbName in @($srcDb, $dstFull, $dstDiff, $dstLog, $dstMulti)) {
        if (-not (Test-SafeSqlIdentifier $dbName)) { throw "Unsafe generated DB name '$dbName'." }
        $exists = Scalar-Sql $master "SELECT DB_ID(N'$dbName');"
        if ($null -ne $exists -and -not ($exists -is [System.DBNull])) { throw "Collision: DB '$dbName' already exists." }
    }

    # --- PREFLIGHT VERIFIED: SIDE EFFECTS NOW AUTHORIZED ---
    $preflightPassed = $true
    Write-Output "PREFLIGHT_OK: Server=$obsServer Version=$prodVer Policy=$($policy.policyId) RunId=$runId"

    $sep = if ($SqlServerBackupDir.Contains("/")) { "/" } else { "\" }
    $baseDir = $SqlServerBackupDir.TrimEnd('\', '/')
    $fullBak = "${baseDir}${sep}${srcDb}_FULL.bak"
    $diffBak = "${baseDir}${sep}${srcDb}_DIFF.bak"
    $logTrn  = "${baseDir}${sep}${srcDb}_LOG.trn"
    $multiBak = "${baseDir}${sep}${srcDb}_MULTI.bak"

    Exec-Sql $master "CREATE DATABASE [$srcDb];"
    $createdDbs.Add($srcDb)
    Exec-Sql $master "ALTER DATABASE [$srcDb] SET RECOVERY FULL;"

    $sb = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($builder.ConnectionString)
    $sb.InitialCatalog = $srcDb
    $srcConn = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString)
    $srcConn.Open()
    try {
        Exec-Sql $srcConn "CREATE TABLE dbo.__EFMigrationsHistory (MigrationId nvarchar(150) NOT NULL PRIMARY KEY, ProductVersion nvarchar(32) NOT NULL); CREATE TABLE dbo.Stores (Id uniqueidentifier NOT NULL PRIMARY KEY, Name nvarchar(200) NOT NULL);"
        $migs = & git ls-tree --name-only $ExpectedBaselineSha "src/RetailFlow.Infrastructure/Persistence/Migrations/" |
            ForEach-Object { [System.IO.Path]::GetFileName($_) } |
            Where-Object { $_ -like "*.cs" -and $_ -notlike "*.Designer.cs" -and $_ -notlike "*ModelSnapshot.cs" } |
            ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_) } | Sort-Object
        foreach ($m in $migs) { Exec-Sql $srcConn "INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (N'$m', N'10.0.16');" }
        Exec-Sql $srcConn "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'IntFull');"
    } finally { $srcConn.Dispose() }

    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$fullBak' WITH CHECKSUM, INIT;"; $createdFiles.Add($fullBak)
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBak' WITH CHECKSUM, INIT;"; $createdFiles.Add($multiBak)

    $srcConn = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $srcConn.Open()
    try { Exec-Sql $srcConn "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'IntDiff');" } finally { $srcConn.Dispose() }
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$diffBak' WITH DIFFERENTIAL, CHECKSUM, INIT;"; $createdFiles.Add($diffBak)
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBak' WITH CHECKSUM, NOINIT;"

    $srcConn = New-Object Microsoft.Data.SqlClient.SqlConnection($sb.ConnectionString); $srcConn.Open()
    try { Exec-Sql $srcConn "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'IntLog');" } finally { $srcConn.Dispose() }
    Exec-Sql $master "BACKUP LOG [$srcDb] TO DISK = N'$logTrn' WITH CHECKSUM, INIT;"; $createdFiles.Add($logTrn)

    $common = @{
        TargetPolicyPath = $TargetPolicyPath; TrustedPolicyAnchorEnvVar = $TrustedPolicyAnchorEnvVar
        TrustedPolicyAnchorFile = $TrustedPolicyAnchorFile; TargetEnvironment = $TargetEnvironment
        RequestedPurpose = $RequestedPurpose; ExpectedSourceDatabase = $srcDb
        ExpectedBaselineSha = $ExpectedBaselineSha; ConnectionStringEnvVar = $ConnectionStringEnvVar
        MinimumExpectedTables = 2; SqlClientAssemblyPath = $SqlClientAssemblyPath
    }
    if ($LinuxContainerName) { $common["LinuxContainerName"] = $LinuxContainerName }
    if ($AllowLocalDevInsecureTls) { $common["AllowLocalDevInsecureTls"] = $true }

    & $drillScript @common -FullBackupPath $fullBak -DestinationDatabase $dstFull | Out-Null
    Assert-Exit $LASTEXITCODE 0 "E1: FULL-only restore + DBCC 0/0 + migration match"; $createdDbs.Add($dstFull)

    & $drillScript @common -FullBackupPath $fullBak -DifferentialBackupPath $diffBak -DestinationDatabase $dstDiff | Out-Null
    Assert-Exit $LASTEXITCODE 0 "E2: FULL + DIFF restore (FirstLSN + BackupSetGUID)"; $createdDbs.Add($dstDiff)

    & $drillScript @common -FullBackupPath $fullBak -DifferentialBackupPath $diffBak -LogBackupPaths @($logTrn) -DestinationDatabase $dstLog | Out-Null
    Assert-Exit $LASTEXITCODE 0 "E3: FULL + DIFF + LOG restore"; $createdDbs.Add($dstLog)

    & $drillScript @common -FullBackupPath $multiBak -DestinationDatabase $dstMulti | Out-Null
    Assert-Exit $LASTEXITCODE 13 "E4a: Ambiguous multi-set rejected"

    & $drillScript @common -FullBackupPath $multiBak -FullBackupPosition 2 -DestinationDatabase $dstMulti | Out-Null
    Assert-Exit $LASTEXITCODE 0 "E4b: Explicit FILE = 2 restored"; $createdDbs.Add($dstMulti)

    & $drillScript @common -FullBackupPath $fullBak -DestinationDatabase $dstFull | Out-Null
    Assert-Exit $LASTEXITCODE 14 "F8: Existing destination DB collision rejected"

    if ($EncryptionCertName) {
        $encBak = "${baseDir}${sep}${srcDb}_ENC.bak"
        Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$encBak' WITH CHECKSUM, INIT, ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = [$EncryptionCertName]);"
        $createdFiles.Add($encBak)
        $dstEnc = "${prefix}Enc_$runId"
        & $drillScript @common -FullBackupPath $encBak -ExpectedEncryptionCertName $EncryptionCertName -DestinationDatabase $dstEnc | Out-Null
        Assert-Exit $LASTEXITCODE 0 "E5: Encrypted backup restore with matching thumbprint"; $createdDbs.Add($dstEnc)
    }
}
finally {
    if ($preflightPassed) {
        foreach ($db in $createdDbs) {
            try { Exec-Sql $master "IF DB_ID(N'$db') IS NOT NULL BEGIN ALTER DATABASE [$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$db]; END" }
            catch { $script:failed++; Write-Error "CLEANUP_FAILED for DB [$db]." -ErrorAction Continue }
        }
        if ($LinuxContainerName) {
            foreach ($f in $createdFiles) {
                try {
                    & docker exec $LinuxContainerName rm -f -- $f | Out-Null
                    if ($LASTEXITCODE -ne 0) { $script:failed++; Write-Error "CLEANUP_FAILED for file '$f' (exit $LASTEXITCODE)." -ErrorAction Continue }
                } catch { $script:failed++; Write-Error "CLEANUP_FAILED for file '$f'." -ErrorAction Continue }
            }
        }
    }
    $master.Dispose()
}

Write-Output "=== SQL_INTEGRATION SUMMARY: Passed=$passed, Failed=$failed ==="
if ($failed -gt 0) { exit 1 }
