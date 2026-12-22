Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$scriptPath = Join-Path $PSScriptRoot "Invoke-SqlRestoreDrill.ps1"
$harnessPath = Join-Path $PSScriptRoot "Test-SqlRestoreDrillIntegration.ps1"
$libPath = Join-Path $PSScriptRoot "RestoreSafetyLib.ps1"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$passed = 0; $failed = 0
function Assert-True { param([bool]$Condition, [string]$Name) if ($Condition) { $script:passed++; Write-Output "PASS: $Name" } else { $script:failed++; Write-Output "FAIL: $Name" } }

# 1. AST Syntax & F-03 Duplicate Security Function Elimination Check
$t1 = $null; $e1 = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$t1, [ref]$e1)
Assert-True ($e1.Count -eq 0) "Invoke-SqlRestoreDrill.ps1 AST has 0 errors"

$t2 = $null; $e2 = $null
[void][System.Management.Automation.Language.Parser]::ParseFile($harnessPath, [ref]$t2, [ref]$e2)
Assert-True ($e2.Count -eq 0) "Test-SqlRestoreDrillIntegration.ps1 AST has 0 errors"

$drillFuncNames = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false) | ForEach-Object { $_.Name })
Assert-True ($drillFuncNames -notcontains "Test-NonProductionEnvironment") "No duplicate Test-NonProductionEnvironment in Invoke-SqlRestoreDrill.ps1 (F-03)"
Assert-True ($drillFuncNames -notcontains "Get-BackupEncryptionState") "No duplicate Get-BackupEncryptionState in Invoke-SqlRestoreDrill.ps1 (F-03)"
Assert-True ($drillFuncNames -notcontains "Test-ConnectionStringAndControlDb") "No duplicate TLS preflight in Invoke-SqlRestoreDrill.ps1 (F-03)"

# 2. Static Safety Checks
$rawNoBlock = (Get-Content -Path $scriptPath -Raw) -replace '(?s)<#.*?#>', ''
$codeOnly = (($rawNoBlock -split "`r?`n") | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
Assert-True ($codeOnly -notmatch 'System\.Data\.SqlClient') "No legacy System.Data.SqlClient"
Assert-True ($codeOnly -notmatch 'NO_INFOMSGS') "Does NOT suppress DBCC summary with NO_INFOMSGS"
Assert-True ($codeOnly -match 'add_InfoMessage') "Captures DBCC InfoMessage stream"
Assert-True ($codeOnly -notmatch 'REPAIR_ALLOW_DATA_LOSS') "Never uses REPAIR_ALLOW_DATA_LOSS"
Assert-True ($codeOnly -notmatch 'WITH\s+REPLACE') "Never uses WITH REPLACE"
Assert-True ($codeOnly -notmatch 'DROP\s+DATABASE') "Never automatically drops DB"
Assert-True ($codeOnly -match 'SELECT DB_NAME\(\)') "Verifies actual DB_NAME() after connect"
Assert-True ($codeOnly -match 'Convert-ThumbprintBytesToHex') "Converts binary EncryptorThumbprint bytes (F-04)"

# Load authoritative shared library + drill helpers
. $libPath
foreach ($f in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) {
    if ($f.Name -in @("Test-ExactGitCommitSha", "Get-ExpectedMigrationsFromGitCommit", "Test-SingleHeaderIntegrity", "Test-BackupChainSemantics", "Test-DbccCheckDbOutput", "Build-RestoreMovePlan", "Test-MigrationHistorySet", "Resolve-MatchingVolumeEntry")) {
        Invoke-Expression $f.Extent.Text
    }
}

# 3. F-03: Environment Allowlist
Assert-True (Test-NonProductionEnvironment "DisposableIntegration") "Accepts DisposableIntegration consistently"
Assert-True (Test-NonProductionEnvironment "IsolatedRestore") "Accepts IsolatedRestore"
Assert-True (-not (Test-NonProductionEnvironment "Production")) "Rejects Production"
Assert-True (-not (Test-NonProductionEnvironment "UnknownEnv")) "Rejects UnknownEnv"
Assert-True (-not (Test-NonProductionEnvironment "")) "Rejects empty environment"

# 4. F-04: Actual 20-byte binary thumbprint tests
$tp1 = New-Object byte[] 20; for ($i = 0; $i -lt 20; $i++) { $tp1[$i] = [byte]($i + 1) }
$tp2 = New-Object byte[] 20; for ($i = 0; $i -lt 20; $i++) { $tp2[$i] = [byte]($i + 2) }
$hex1 = (Convert-ThumbprintBytesToHex $tp1).Hex
$hex2 = (Convert-ThumbprintBytesToHex $tp2).Hex
Assert-True ((Convert-ThumbprintBytesToHex $tp1).Ok -and $hex1.Length -eq 40) "Converts valid 20-byte array to 40-hex string"
Assert-True (-not (Convert-ThumbprintBytesToHex $null).Ok) "Rejects NULL thumbprint"
Assert-True (-not (Convert-ThumbprintBytesToHex ([System.DBNull]::Value)).Ok) "Rejects DBNull thumbprint"
Assert-True (-not (Convert-ThumbprintBytesToHex (New-Object byte[] 16)).Ok) "Rejects wrong length (16 bytes)"
Assert-True (-not (Convert-ThumbprintBytesToHex "not-bytes").Ok) "Rejects non-byte[] type"
Assert-True ((Test-CertificateThumbprintMatch $hex1 ("0x" + $hex1.ToLowerInvariant())).Ok) "Matches 40-hex thumbprint ignoring 0x and case"
Assert-True (-not (Test-CertificateThumbprintMatch $hex1 $hex2).Ok) "Rejects mismatched 20-byte thumbprints"

# 5. F-05: Unified Encryption Classification & sys.certificates codes
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "NO_ENCRYPTION"; EncryptorType = ""; EncryptorThumbprint = "" }).State -eq "Unencrypted") "NO_ENCRYPTION -> Unencrypted"
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = "CERTIFICATE"; EncryptorThumbprint = $hex1 }).State -eq "Encrypted") "AES_256 + CERTIFICATE + 40-hex -> Encrypted"
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = "ASYMMETRIC KEY"; EncryptorThumbprint = $hex1 }).State -eq "UnsupportedEncryptor") "ASYMMETRIC KEY -> UnsupportedEncryptor"
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = "CERTIFICATE"; EncryptorThumbprint = "BAD" }).State -eq "Unknown") "Malformed thumbprint -> Unknown"
Assert-True (-not (Test-CertificatePrivateKeyState "NA" "NO_PRIVATE_KEY").Ok) "Rejects pvt_key_encryption_type=NA"
Assert-True ((Test-CertificatePrivateKeyState "MK" "ENCRYPTED_BY_MASTER_KEY").Ok) "Accepts pvt_key_encryption_type=MK"
Assert-True ((Test-CertificatePrivateKeyState "PW" "ENCRYPTED_BY_PASSWORD").Ok) "Accepts pvt_key_encryption_type=PW"
Assert-True ((Test-CertificatePrivateKeyState "SK" "ENCRYPTED_BY_SERVICE_MASTER_KEY").Ok) "Accepts pvt_key_encryption_type=SK"

# 6. F-01: Database Ownership Gate Tests
$runId = [Guid]::NewGuid().ToString("N")
Assert-True ((Test-DatabaseOwnershipForCleanup "RF_Int_Full_$runId" "RF_Int_" $runId "FullRestore" $runId "FullRestore" "OwnershipVerified" $false).Ok) "Allows cleanup when RunId, Role, Prefix, and ManifestState match"
Assert-True (-not (Test-DatabaseOwnershipForCleanup "RF_Int_Full_$runId" "RF_Int_" $runId "FullRestore" "other-run" "FullRestore" "OwnershipVerified" $false).Ok) "Blocks cleanup on RunId mismatch"
Assert-True (-not (Test-DatabaseOwnershipForCleanup "RF_Int_Full_$runId" "RF_Int_" $runId "FullRestore" "" "FullRestore" "OwnershipVerified" $false).Ok) "Blocks cleanup on missing ownership marker"
Assert-True (-not (Test-DatabaseOwnershipForCleanup "RF_Int_Full_$runId" "RF_Int_" $runId "FullRestore" $runId "Source" "OwnershipVerified" $false).Ok) "Blocks cleanup on role mismatch"
Assert-True (-not (Test-DatabaseOwnershipForCleanup "RF_Int_Full_$runId" "RF_Int_" $runId "FullRestore" $runId "FullRestore" "OwnershipVerified" $true).Ok) "Never drops collision sentinel"
Assert-True (-not (Test-DatabaseOwnershipForCleanup "RF_Int_Full_$runId" "RF_Int_" $runId "FullRestore" $runId "FullRestore" "CreationFailed" $false).Ok) "Never drops DB with ManifestState=CreationFailed"

# 7. F-07: Docker Container Identity Binding Tests
$goodId = "a" * 64
$cGood = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $true }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-iso-01" } }
$cStopped = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $false }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-iso-01" } }
$cWrongHost = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $true }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-prod-01" } }
$cWrongImg = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $true }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2019-latest"; Hostname = "sql-iso-01" } }
Assert-True ((Test-DockerContainerIdentity $cGood "sql-iso-01").Ok) "Accepts valid running SQL 2022 container matching MachineName"
Assert-True (-not (Test-DockerContainerIdentity $cStopped "sql-iso-01").Ok) "Rejects stopped container"
Assert-True (-not (Test-DockerContainerIdentity $cWrongHost "sql-iso-01").Ok) "Rejects container hostname mismatch"
Assert-True (-not (Test-DockerContainerIdentity $cWrongImg "sql-iso-01").Ok) "Rejects non-SQL-2022 image"

# 8. Git Migration Provenance & DBCC Summary & SQL 2022 Gate
$gitRes = Get-ExpectedMigrationsFromGitCommit -CommitSha "a69aabd3a4354bbf321109aea13b1d9a2b0bc152" -RepoRoot $repoRoot
Assert-True ($gitRes.Ok -and $gitRes.MigrationIds.Count -eq 49) "Derives exact 49 migration IDs from a69aabd"
Assert-True ((Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Drill_01'.") "RF_Drill_01").Ok) "Accepts explicit 0/0 DBCC summary"
Assert-True (-not (Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 1 consistency errors in database 'RF_Drill_01'.") "RF_Drill_01").Ok) "Rejects non-zero DBCC consistency error"
Assert-True ((Test-SqlServer2022Version "16.0.4155.1").Ok) "Accepts SQL Server 2022 (major 16)"
Assert-True (-not (Test-SqlServer2022Version "17.0.1000.1").Ok) "Rejects SQL Server 2025 (major 17)"

Write-Output "=== M0.3 REMEDIATED UNIT/STATIC SUMMARY: Passed=$passed, Failed=$failed ==="
if ($failed -gt 0) { exit 1 }
