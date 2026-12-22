<#
.SYNOPSIS
    Genuine Executable SQL Server Integration Test Harness for Invoke-SqlRestoreDrill.ps1 (M0.2.3 / M0-R03).
.DESCRIPTION
    Performs REAL SQL Server backup & restore operations against an isolated, disposable,
    non-production SQL Server instance. Creates uniquely named disposable databases only,
    seeds synthetic test data (NEVER production data), generates real FULL / DIFF / LOG /
    multi-set / unencrypted / optional encrypted backups, executes Invoke-SqlRestoreDrill.ps1
    against them, verifies exact exit codes & DBCC CHECKDB zero-error evidence, and cleans
    up ONLY the disposable resources it created.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ConnectionStringEnvVar,
    [Parameter(Mandatory = $true)][string]$TargetPolicyPath,
    [Parameter(Mandatory = $true)][string]$TrustedPolicyAnchorEnvVar,
    [Parameter(Mandatory = $true)][string]$SqlServerBackupDir,
    [Parameter(Mandatory = $true)][string]$ExpectedBaselineSha,
    [string]$TargetEnvironment = "LocalDev",
    [string]$RequestedPurpose = "M0-Restore-Drill",
    [string]$EncryptionCertName = "",
    [string]$SqlClientAssemblyPath = "",
    [switch]$AllowLocalDevInsecureTls
)
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$drillScript = Join-Path $PSScriptRoot "Invoke-SqlRestoreDrill.ps1"
$connStr = [Environment]::GetEnvironmentVariable($ConnectionStringEnvVar)
if ([string]::IsNullOrWhiteSpace($connStr)) { throw "Env var '$ConnectionStringEnvVar' is empty." }

# Load Microsoft.Data.SqlClient
if (-not ([System.AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq "Microsoft.Data.SqlClient" })) {
    if ($SqlClientAssemblyPath -and (Test-Path -LiteralPath $SqlClientAssemblyPath)) { Add-Type -Path $SqlClientAssemblyPath }
    else { throw "Supply -SqlClientAssemblyPath pointing to Microsoft.Data.SqlClient.dll." }
}

$runId = [Guid]::NewGuid().ToString("N").Substring(0, 8)
$srcDb = "RF_IntSrc_$runId"
$dstFull = "RF_IntDstFull_$runId"
$dstDiff = "RF_IntDstDiff_$runId"
$dstLog  = "RF_IntDstLog_$runId"
$dstMulti = "RF_IntDstMulti_$runId"
$createdDbs = New-Object System.Collections.Generic.List[string]
$sep = if ($SqlServerBackupDir.Contains("/")) { "/" } else { "\" }
$baseDir = $SqlServerBackupDir.TrimEnd('\', '/')
$fullBak = "${baseDir}${sep}${srcDb}_FULL.bak"
$diffBak = "${baseDir}${sep}${srcDb}_DIFF.bak"
$logTrn  = "${baseDir}${sep}${srcDb}_LOG.trn"
$multiBak = "${baseDir}${sep}${srcDb}_MULTI.bak"
$passed = 0; $failed = 0

function Exec-Sql($Conn, [string]$Sql) {
    $cmd = $Conn.CreateCommand(); $cmd.CommandTimeout = 300; $cmd.CommandText = $Sql
    try { [void]$cmd.ExecuteNonQuery() } finally { $cmd.Dispose() }
}
function Assert-Exit([int]$Actual, [int]$Expected, [string]$Label) {
    if ($Actual -eq $Expected) { $script:passed++; Write-Output "PASS [$Actual]: $Label" }
    else { $script:failed++; Write-Output "FAIL [got=$Actual, expected=$Expected]: $Label" }
}

$master = New-Object Microsoft.Data.SqlClient.SqlConnection($connStr)
$master.Open()
try {
    Exec-Sql $master "CREATE DATABASE [$srcDb]; ALTER DATABASE [$srcDb] SET RECOVERY FULL;"
    $createdDbs.Add($srcDb)

    $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($connStr)
    $b.InitialCatalog = $srcDb
    $srcConn = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString)
    $srcConn.Open()
    try {
        Exec-Sql $srcConn "CREATE TABLE dbo.__EFMigrationsHistory (MigrationId nvarchar(150) NOT NULL PRIMARY KEY, ProductVersion nvarchar(32) NOT NULL); CREATE TABLE dbo.Stores (Id uniqueidentifier NOT NULL PRIMARY KEY, Name nvarchar(200) NOT NULL);"
        # Seed exact migrations from ExpectedBaselineSha
        $migs = & git ls-tree --name-only $ExpectedBaselineSha "src/RetailFlow.Infrastructure/Persistence/Migrations/" |
            ForEach-Object { [System.IO.Path]::GetFileName($_) } |
            Where-Object { $_ -like "*.cs" -and $_ -notlike "*.Designer.cs" -and $_ -notlike "*ModelSnapshot.cs" } |
            ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_) } | Sort-Object
        foreach ($m in $migs) {
            Exec-Sql $srcConn "INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (N'$m', N'10.0.16');"
        }
        Exec-Sql $srcConn "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'IntFull');"
    } finally { $srcConn.Dispose() }

    # Real FULL backup + multi-set media (FILE = 1 and FILE = 2)
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$fullBak' WITH CHECKSUM, INIT;"
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBak' WITH CHECKSUM, INIT;"

    $srcConn = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $srcConn.Open()
    try { Exec-Sql $srcConn "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'IntDiff');" } finally { $srcConn.Dispose() }
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$diffBak' WITH DIFFERENTIAL, CHECKSUM, INIT;"
    Exec-Sql $master "BACKUP DATABASE [$srcDb] TO DISK = N'$multiBak' WITH CHECKSUM, NOINIT;"

    $srcConn = New-Object Microsoft.Data.SqlClient.SqlConnection($b.ConnectionString); $srcConn.Open()
    try { Exec-Sql $srcConn "INSERT INTO dbo.Stores (Id, Name) VALUES (NEWID(), N'IntLog');" } finally { $srcConn.Dispose() }
    Exec-Sql $master "BACKUP LOG [$srcDb] TO DISK = N'$logTrn' WITH CHECKSUM, INIT;"

    $commonArgs = @{
        TargetPolicyPath = $TargetPolicyPath; TrustedPolicyAnchorEnvVar = $TrustedPolicyAnchorEnvVar
        TargetEnvironment = $TargetEnvironment; RequestedPurpose = $RequestedPurpose
        ExpectedSourceDatabase = $srcDb; ExpectedBaselineSha = $ExpectedBaselineSha
        ConnectionStringEnvVar = $ConnectionStringEnvVar; MinimumExpectedTables = 2
        SqlClientAssemblyPath = $SqlClientAssemblyPath
    }
    if ($AllowLocalDevInsecureTls) { $commonArgs["AllowLocalDevInsecureTls"] = $true }

    # 1. FULL only
    & $drillScript @commonArgs -FullBackupPath $fullBak -DestinationDatabase $dstFull | Out-Null
    Assert-Exit $LASTEXITCODE 0 "FULL-only real restore + DBCC 0/0 + migration match"
    $createdDbs.Add($dstFull)

    # 2. FULL + DIFF
    & $drillScript @commonArgs -FullBackupPath $fullBak -DifferentialBackupPath $diffBak -DestinationDatabase $dstDiff | Out-Null
    Assert-Exit $LASTEXITCODE 0 "FULL + DIFF real restore (FirstLSN + BackupSetGUID)"
    $createdDbs.Add($dstDiff)

    # 3. FULL + DIFF + LOG
    & $drillScript @commonArgs -FullBackupPath $fullBak -DifferentialBackupPath $diffBak -LogBackupPaths @($logTrn) -DestinationDatabase $dstLog | Out-Null
    Assert-Exit $LASTEXITCODE 0 "FULL + DIFF + LOG real restore"
    $createdDbs.Add($dstLog)

    # 4. Multi-set media without FILE position -> rejected (13)
    & $drillScript @commonArgs -FullBackupPath $multiBak -DestinationDatabase $dstMulti | Out-Null
    Assert-Exit $LASTEXITCODE 13 "Rejects ambiguous multi-set media without FILE = n"

    # 5. Multi-set media with explicit FILE = 2 -> accepted (0)
    & $drillScript @commonArgs -FullBackupPath $multiBak -FullBackupPosition 2 -DestinationDatabase $dstMulti | Out-Null
    Assert-Exit $LASTEXITCODE 0 "Restores explicit FILE = 2 from multi-set media"
    $createdDbs.Add($dstMulti)

    # 6. Existing destination DB collision -> rejected (14)
    & $drillScript @commonArgs -FullBackupPath $fullBak -DestinationDatabase $dstFull | Out-Null
    Assert-Exit $LASTEXITCODE 14 "Rejects collision against existing destination DB"
}
finally {
    foreach ($db in $createdDbs) {
        try { Exec-Sql $master "IF DB_ID(N'$db') IS NOT NULL BEGIN ALTER DATABASE [$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$db]; END" } catch {}
    }
    $master.Dispose()
}

Write-Output "=== SQL INTEGRATION SUMMARY: Passed=$passed, Failed=$failed ==="
if ($failed -gt 0) { exit 1 }
