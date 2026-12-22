Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$scriptPath = Join-Path $PSScriptRoot "Invoke-SqlRestoreDrill.ps1"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$passed = 0; $failed = 0
function Assert-True { param([bool]$Condition, [string]$Name) if ($Condition) { $script:passed++; Write-Output "PASS: $Name" } else { $script:failed++; Write-Output "FAIL: $Name" } }

# 1. AST Syntax & Static Security Checks
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$errors)
Assert-True ($errors.Count -eq 0) "AST syntax check has 0 parse errors"

$rawNoBlock = (Get-Content -Path $scriptPath -Raw) -replace '(?s)<#.*?#>', ''
$codeOnly = (($rawNoBlock -split "`r?`n") | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
Assert-True ($codeOnly -notmatch 'System\.Data\.SqlClient') "No legacy System.Data.SqlClient"
Assert-True ($codeOnly -match 'Microsoft\.Data\.SqlClient') "Uses Microsoft.Data.SqlClient"
Assert-True ($codeOnly -notmatch 'NO_INFOMSGS') "Does NOT suppress DBCC summary with NO_INFOMSGS"
Assert-True ($codeOnly -match 'add_InfoMessage') "Captures DBCC InfoMessage stream"
Assert-True ($codeOnly -notmatch 'REPAIR_ALLOW_DATA_LOSS') "Never uses REPAIR_ALLOW_DATA_LOSS"
Assert-True ($codeOnly -notmatch 'WITH\s+REPLACE') "Never uses WITH REPLACE"
Assert-True ($codeOnly -notmatch 'DROP\s+DATABASE') "Never automatically drops DB"
Assert-True ($codeOnly -match 'SELECT DB_NAME\(\)') "Verifies actual DB_NAME() after connect"
Assert-True ($codeOnly -match 'sys\.master_files mf CROSS APPLY sys\.dm_os_volume_stats') "Resolves actual destination volumes across master_files"

# Extract pure functions via AST
$pureNames = @(
    "Test-SafeSqlIdentifier", "Test-NonProductionEnvironment", "Test-ProtectedDatabaseName",
    "Test-ExactGitCommitSha", "Get-BackupEncryptionState", "Resolve-TrustedPolicyAnchorSha256",
    "Read-AndVerifyTargetPolicy", "Test-ServerAgainstTrustedPolicy", "Resolve-MatchingVolumeEntry",
    "Get-ExpectedMigrationsFromGitCommit", "Select-BackupHeaderSet", "Test-SingleHeaderIntegrity",
    "Test-BackupChainSemantics", "Test-DbccCheckDbOutput", "Build-RestoreMovePlan",
    "Test-MigrationHistorySet", "Escape-SqlStringLiteral", "Escape-SqlIdentifier"
)
foreach ($f in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) {
    if ($f.Name -in $pureNames) { Invoke-Expression $f.Extent.Text }
}

# 2. M0-R01: Encryption Metadata State Classification
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = ""; EncryptorType = ""; EncryptorThumbprint = "" }).State -eq "Unencrypted") "Blank encryption fields -> Unencrypted"
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "NO_ENCRYPTION"; EncryptorType = ""; EncryptorThumbprint = "" }).State -eq "Unencrypted") "KeyAlgorithm=NO_ENCRYPTION -> Unencrypted"
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "NO_Encryption"; EncryptorType = "NONE"; EncryptorThumbprint = "" }).State -eq "Unencrypted") "Case-insensitive NO_Encryption/NONE -> Unencrypted"
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = "CERTIFICATE"; EncryptorThumbprint = "AABBCC" }).State -eq "Encrypted") "AES_256 + CERTIFICATE + thumbprint -> Encrypted"
Assert-True (-not (Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = ""; EncryptorThumbprint = "" }).Ok) "AES_256 missing encryptor/thumbprint -> Unknown (fail closed)"
Assert-True (-not (Get-BackupEncryptionState @{ KeyAlgorithm = "WEIRD_ALG"; EncryptorType = "CERTIFICATE"; EncryptorThumbprint = "AA" }).Ok) "Unknown algorithm -> Unknown (fail closed)"

# 3. M0-R02: Longest Mount-Point Volume Resolution
$vols = @(
    @{ MountPoint = "C:\"; AvailableBytes = 50000 },
    @{ MountPoint = "C:\sql\data\"; AvailableBytes = 900000 },
    @{ MountPoint = "/var/opt/mssql"; AvailableBytes = 100000 },
    @{ MountPoint = "/var/opt/mssql/restore_data"; AvailableBytes = 800000 }
)
$wMatch = Resolve-MatchingVolumeEntry -DestinationDir "C:\sql\data\sub" -VolumeStatsRows $vols
Assert-True ($wMatch.Ok -and $wMatch.Volume.AvailableBytes -eq 900000) "Matches longest Windows mount point"
$lMatch = Resolve-MatchingVolumeEntry -DestinationDir "/var/opt/mssql/restore_data/db" -VolumeStatsRows $vols
Assert-True ($lMatch.Ok -and $lMatch.Volume.AvailableBytes -eq 800000) "Matches longest Linux Docker mount point"
Assert-True (-not (Resolve-MatchingVolumeEntry -DestinationDir "Z:\unmounted\path" -VolumeStatsRows $vols).Ok) "Rejects unresolvable volume mount point"

# 4. M0-R04 & M0-R05: Independent Trust Anchor & Full Policy Validation
$tmpDir = Join-Path $env:TEMP "rf_m023_test_$([Guid]::NewGuid().ToString('N').Substring(0,8))"
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null
try {
    $polFile = Join-Path $tmpDir "policy.json"
    '{"policyId":"p1","version":"1.0","ownerApproved":true,"approvedTargets":[{"serverName":"rf-iso-01","machineName":"m1","instanceName":"DEFAULT","environment":"IsolatedRestore","allowedPurpose":"M0-Restore-Drill","allowedDestinationDbPrefix":"RF_Drill_"}]}' | Set-Content -Path $polFile -Encoding UTF8
    $hash = (Get-FileHash -Path $polFile -Algorithm SHA256).Hash
    $anchorFile = Join-Path $tmpDir "anchor.sha256"
    $hash | Set-Content -Path $anchorFile -Encoding UTF8

    $aRes = Resolve-TrustedPolicyAnchorSha256 -AnchorEnvVar "" -AnchorFilePath $anchorFile
    Assert-True ($aRes.Ok -and $aRes.Sha256 -eq $hash.ToLowerInvariant()) "Reads valid trust anchor from file"
    Assert-True (-not (Resolve-TrustedPolicyAnchorSha256 -AnchorEnvVar "RF_NONEXISTENT_ANCHOR" -AnchorFilePath "").Ok) "Rejects missing independent trust anchor"
    $pRes = Read-AndVerifyTargetPolicy -PolicyPath $polFile -ExpectedSha256 $aRes.Sha256
    Assert-True ($pRes.Ok) "Verifies policy JSON against trust anchor"
    Assert-True ((Test-ServerAgainstTrustedPolicy $pRes.Policy "rf-iso-01" "m1" "DEFAULT" "IsolatedRestore" "M0-Restore-Drill" "RF_Drill_01").Ok) "Accepts exact server/purpose/prefix match"
    Assert-True (-not (Test-ServerAgainstTrustedPolicy $pRes.Policy "rf-iso-01" "m1" "DEFAULT" "IsolatedRestore" "Wrong-Purpose" "RF_Drill_01").Ok) "Rejects mismatched allowedPurpose"
    Assert-True (-not (Test-ServerAgainstTrustedPolicy $pRes.Policy "rf-iso-01" "m1" "DEFAULT" "IsolatedRestore" "M0-Restore-Drill" "BadPrefix_01").Ok) "Rejects DB name violating allowedDestinationDbPrefix"
} finally {
    Remove-Item -Path $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
}

# 5. M0-R06: Git Commit Migration Baseline Provenance
$gitRes = Get-ExpectedMigrationsFromGitCommit -CommitSha "a69aabd3a4354bbf321109aea13b1d9a2b0bc152" -RepoRoot $repoRoot
Assert-True ($gitRes.Ok -and $gitRes.MigrationIds.Count -eq 49) "Derives exact 49 migration IDs from Git commit a69aabd"
Assert-True (-not (Get-ExpectedMigrationsFromGitCommit -CommitSha "a69aabd" -RepoRoot $repoRoot).Ok) "Rejects non-40-char Git SHA"

# 6. Differential Base & DBCC Summary Tests
$full = @{ DatabaseName="RF"; BackupSetGUID="G1"; FamilyGUID="F1"; RecoveryForkID="R1"; BackupType=1; FirstLSN="100"; LastLSN="150"; IsDamaged=$false; HasIncompleteMetaData=$false; HasBackupChecksums=$true; IsCopyOnly=$false; KeyAlgorithm="NO_ENCRYPTION"; EncryptorType=""; EncryptorThumbprint="" }
$diff = @{ DatabaseName="RF"; BackupSetGUID="G2"; FamilyGUID="F1"; RecoveryForkID="R1"; BackupType=5; FirstLSN="200"; LastLSN="250"; DifferentialBaseLSN="100"; DifferentialBaseGUID="G1"; IsDamaged=$false; HasIncompleteMetaData=$false; HasBackupChecksums=$true; KeyAlgorithm="NO_ENCRYPTION"; EncryptorType=""; EncryptorThumbprint="" }
Assert-True ((Test-BackupChainSemantics -FullHeader $full -DiffHeader $diff -ExpectedSourceDb "RF").Ok) "Accepts NO_ENCRYPTION single-based FULL+DIFF"
Assert-True ((Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Drill_01'.") "RF_Drill_01").Ok) "Accepts explicit 0/0 DBCC summary"
Assert-True (-not (Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 1 consistency errors in database 'RF_Drill_01'.") "RF_Drill_01").Ok) "Rejects non-zero DBCC consistency error"

# 7. M0.3 Shared Library Tests (EncryptorThumbprint, SQL Server 2022 gate, Linux df parser)
. (Join-Path $PSScriptRoot "RestoreSafetyLib.ps1")
Assert-True ((Test-CertificateThumbprintMatch "0xaa:bb:cc" "AABBCC").Ok) "Thumbprint normalization & exact match passes"
Assert-True (-not (Test-CertificateThumbprintMatch "AABBCC" "DDEEFF").Ok) "Thumbprint mismatch rejected"
Assert-True (-not (Test-CertificatePrivateKeyState "NA" "NO_PRIVATE_KEY").Ok) "Rejects sys.certificates pvt_key_encryption_type=NA"
Assert-True (-not (Test-CertificatePrivateKeyState "" "NO_PRIVATE_KEY").Ok) "Rejects empty pvt_key_encryption_type / NO_PRIVATE_KEY"
Assert-True ((Test-CertificatePrivateKeyState "MK" "ENCRYPTED_BY_MASTER_KEY").Ok) "Accepts pvt_key_encryption_type=MK"
Assert-True ((Test-CertificatePrivateKeyState "PW" "ENCRYPTED_BY_PASSWORD").Ok) "Accepts pvt_key_encryption_type=PW"
Assert-True ((Test-CertificatePrivateKeyState "SK" "ENCRYPTED_BY_SERVICE_MASTER_KEY").Ok) "Accepts pvt_key_encryption_type=SK"
Assert-True (-not (Test-CertificatePrivateKeyState "XX" "UNKNOWN").Ok) "Rejects unknown pvt_key_encryption_type"
$asymHdr = @{ DatabaseName="RF"; BackupSetGUID="G1"; FamilyGUID="F1"; RecoveryForkID="R1"; BackupType=1; FirstLSN="100"; LastLSN="150"; IsDamaged=$false; HasIncompleteMetaData=$false; HasBackupChecksums=$true; IsCopyOnly=$false; KeyAlgorithm="AES_256"; EncryptorType="ASYMMETRIC KEY"; EncryptorThumbprint="AABBCC" }
Assert-True (-not (Test-SingleHeaderIntegrity -Header $asymHdr -ExpectedBackupType 1 -ExpectedSourceDb "RF" -CertName "MyCert").Ok) "Rejects unsupported ASYMMETRIC KEY encryptor type"
Assert-True ((Test-SqlServer2022Version "16.0.4155.1").Ok) "Accepts SQL Server 2022 (major 16)"
Assert-True (-not (Test-SqlServer2022Version "15.0.4360.1").Ok) "Rejects SQL Server 2019 (major 15)"
$dfGood = @("Filesystem 1B-blocks Used Available Use% Mounted on", "/dev/sda1 100000000 20000000 80000000 20% /var/opt/mssql")
$dfRes = Parse-LinuxDfAvailableBytes -DfLines $dfGood
Assert-True ($dfRes.Ok -and $dfRes.AvailableBytes -eq 80000000 -and $dfRes.MountPoint -eq "/var/opt/mssql") "Parses Linux df -PB1 output accurately"
Assert-True (-not (Parse-LinuxDfAvailableBytes -DfLines @("only-header")).Ok) "Rejects malformed df output"

# 8. Integration Harness AST Syntax Check
$intErrors = $null; $intTokens = $null
[void][System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot "Test-SqlRestoreDrillIntegration.ps1"), [ref]$intTokens, [ref]$intErrors)
Assert-True ($intErrors.Count -eq 0) "Integration harness AST syntax check has 0 parse errors"

Write-Output "=== M0.2.3 UNIT/STATIC SUMMARY: Passed=$passed, Failed=$failed ==="
if ($failed -gt 0) { exit 1 }
