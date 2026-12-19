[CmdletBinding()]
param(
    [string]$Server = "localhost",
    [string]$ConnectionString = "Server=localhost;Database=master;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True",
    [int]$MinimumExpectedTables = 45
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# RetailFlow Isolated SQL Server Backup & Restore Drill (Finding 03 / GAP-011)
# Executes Full -> Differential -> Transaction Log backup and isolated restore verification
# without touching any production or local development database.

Add-Type -AssemblyName System.Data

$drillId = [Guid]::NewGuid().ToString("N").Substring(0, 12)
$srcDb = "RetailFlowDrillSrc_$drillId"
$dstDb = "RetailFlowDrillDst_$drillId"
$fullBak = ""
$diffBak = ""
$logTrn = ""
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

function Invoke-SqlNonQuery {
    param([System.Data.SqlClient.SqlConnection]$Conn, [string]$Sql)
    $cmd = $Conn.CreateCommand()
    $cmd.CommandTimeout = 120
    $cmd.CommandText = $Sql
    [void]$cmd.ExecuteNonQuery()
}

function Invoke-SqlScalar {
    param([System.Data.SqlClient.SqlConnection]$Conn, [string]$Sql)
    $cmd = $Conn.CreateCommand()
    $cmd.CommandTimeout = 120
    $cmd.CommandText = $Sql
    return $cmd.ExecuteScalar()
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$masterConn = New-Object System.Data.SqlClient.SqlConnection($ConnectionString)
$masterConn.Open()

try {
    Write-Host "[1/7] Creating isolated source database [$srcDb] with RECOVERY FULL..."
    Invoke-SqlNonQuery $masterConn "CREATE DATABASE [$srcDb]; ALTER DATABASE [$srcDb] SET RECOVERY FULL;"

    $srcConnStr = ($ConnectionString -replace "Database=master", "Database=$srcDb")
    Write-Host "[2/7] Applying EF Core migrations to [$srcDb]..."
    dotnet ef database update --project (Join-Path $repoRoot "src\RetailFlow.Infrastructure") --startup-project (Join-Path $repoRoot "src\RetailFlow.Api") --configuration Release --no-build --connection "$srcConnStr" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "EF Core migration failed on [$srcDb]." }

    $srcConn = New-Object System.Data.SqlClient.SqlConnection($srcConnStr)
    $srcConn.Open()
    try {
        # Seed baseline row before FULL backup
        $storeA = [Guid]::NewGuid()
        Invoke-SqlNonQuery $srcConn "INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc) VALUES ('$storeA', 'Drill Store Full', 'drill-full-$drillId', 2, 1, SYSUTCDATETIME());"
    }
    finally {
        $srcConn.Dispose()
    }

    $bakDir = [string](Invoke-SqlScalar $masterConn "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(4000))")
    $dataDir = [string](Invoke-SqlScalar $masterConn "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS NVARCHAR(4000))")
    $logDir = [string](Invoke-SqlScalar $masterConn "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS NVARCHAR(4000))")

    $fullBak = Join-Path $bakDir "${srcDb}_FULL.bak"
    $diffBak = Join-Path $bakDir "${srcDb}_DIFF.bak"
    $logTrn  = Join-Path $bakDir "${srcDb}_LOG.trn"

    Write-Host "[3/7] Running FULL backup + RESTORE VERIFYONLY..."
    Invoke-SqlNonQuery $masterConn "BACKUP DATABASE [$srcDb] TO DISK = N'$fullBak' WITH CHECKSUM, INIT;"
    Invoke-SqlNonQuery $masterConn "RESTORE VERIFYONLY FROM DISK = N'$fullBak' WITH CHECKSUM;"

    $srcConn = New-Object System.Data.SqlClient.SqlConnection($srcConnStr)
    $srcConn.Open()
    try {
        $storeB = [Guid]::NewGuid()
        Invoke-SqlNonQuery $srcConn "INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc) VALUES ('$storeB', 'Drill Store Diff', 'drill-diff-$drillId', 2, 1, SYSUTCDATETIME());"
    }
    finally {
        $srcConn.Dispose()
    }

    Write-Host "[4/7] Running DIFFERENTIAL backup + RESTORE VERIFYONLY..."
    Invoke-SqlNonQuery $masterConn "BACKUP DATABASE [$srcDb] TO DISK = N'$diffBak' WITH DIFFERENTIAL, CHECKSUM, INIT;"
    Invoke-SqlNonQuery $masterConn "RESTORE VERIFYONLY FROM DISK = N'$diffBak' WITH CHECKSUM;"

    $srcConn = New-Object System.Data.SqlClient.SqlConnection($srcConnStr)
    $srcConn.Open()
    try {
        $storeC = [Guid]::NewGuid()
        Invoke-SqlNonQuery $srcConn "INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc) VALUES ('$storeC', 'Drill Store Log', 'drill-log-$drillId', 2, 1, SYSUTCDATETIME());"
    }
    finally {
        $srcConn.Dispose()
    }

    Write-Host "[5/7] Running TRANSACTION LOG backup + RESTORE VERIFYONLY..."
    Invoke-SqlNonQuery $masterConn "BACKUP LOG [$srcDb] TO DISK = N'$logTrn' WITH CHECKSUM, INIT;"
    Invoke-SqlNonQuery $masterConn "RESTORE VERIFYONLY FROM DISK = N'$logTrn' WITH CHECKSUM;"

    # Discover logical file names
    $fileCmd = $masterConn.CreateCommand()
    $fileCmd.CommandText = "RESTORE FILELISTONLY FROM DISK = N'$fullBak'"
    $reader = $fileCmd.ExecuteReader()
    $dataLogical = ""
    $logLogical = ""
    while ($reader.Read()) {
        if ($reader.GetString(2) -eq "D") { $dataLogical = $reader.GetString(0) }
        if ($reader.GetString(2) -eq "L") { $logLogical = $reader.GetString(0) }
    }
    $reader.Close()

    Write-Host "[6/7] Restoring FULL -> DIFF -> LOG chain into isolated [$dstDb]..."
    $mdfPath = Join-Path $dataDir "$dstDb.mdf"
    $ldfPath = Join-Path $logDir "${dstDb}_log.ldf"
    Invoke-SqlNonQuery $masterConn "RESTORE DATABASE [$dstDb] FROM DISK = N'$fullBak' WITH MOVE N'$dataLogical' TO N'$mdfPath', MOVE N'$logLogical' TO N'$ldfPath', NORECOVERY, REPLACE;"
    Invoke-SqlNonQuery $masterConn "RESTORE DATABASE [$dstDb] FROM DISK = N'$diffBak' WITH NORECOVERY;"
    Invoke-SqlNonQuery $masterConn "RESTORE LOG [$dstDb] FROM DISK = N'$logTrn' WITH RECOVERY;"

    Write-Host "[7/7] Verifying restored schema, migrations, and point-in-time data..."
    $dstConnStr = ($ConnectionString -replace "Database=master", "Database=$dstDb")
    $dstConn = New-Object System.Data.SqlClient.SqlConnection($dstConnStr)
    $dstConn.Open()
    try {
        $tableCount = [int](Invoke-SqlScalar $dstConn "SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped = 0")
        $migCount   = [int](Invoke-SqlScalar $dstConn "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory")
        $storeCount = [int](Invoke-SqlScalar $dstConn "SELECT COUNT(*) FROM dbo.Stores")
        if ($tableCount -lt $MinimumExpectedTables) {
            throw "Expected at least $MinimumExpectedTables tables, found $tableCount."
        }
        if ($storeCount -ne 3) {
            throw "Expected 3 Stores across Full+Diff+Log chain, found $storeCount."
        }
        $stopwatch.Stop()
        Write-Host ("RESTORE DRILL PASSED: Tables={0}, Migrations={1}, Stores(Full+Diff+Log)={2}, ElapsedSeconds={3:N2}" -f $tableCount, $migCount, $storeCount, $stopwatch.Elapsed.TotalSeconds)
    }
    finally {
        $dstConn.Dispose()
    }
}
finally {
    foreach ($db in @($srcDb, $dstDb)) {
        try {
            Invoke-SqlNonQuery $masterConn "IF DB_ID(N'$db') IS NOT NULL BEGIN ALTER DATABASE [$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$db]; END"
        }
        catch { }
    }
    foreach ($f in @($fullBak, $diffBak, $logTrn)) {
        if ($f) {
            try { if (Test-Path $f) { Remove-Item $f -Force -ErrorAction SilentlyContinue } } catch { }
        }
    }
    $masterConn.Dispose()
}
