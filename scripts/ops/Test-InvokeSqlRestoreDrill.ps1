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
$hAst = [System.Management.Automation.Language.Parser]::ParseFile($harnessPath, [ref]$t2, [ref]$e2)
Assert-True ($e2.Count -eq 0) "Test-SqlRestoreDrillIntegration.ps1 AST has 0 errors"

$t3 = $null; $e3 = $null
[void][System.Management.Automation.Language.Parser]::ParseFile($libPath, [ref]$t3, [ref]$e3)
Assert-True ($e3.Count -eq 0) "RestoreSafetyLib.ps1 AST has 0 errors"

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
Assert-True ($codeOnly -match 'Aggregate-CapacityByPhysicalVolume') "Aggregates capacity by physical volume (F-14)"
Assert-True ($codeOnly -match 'Publish-EvidenceAtomicNoOverwrite') "Uses non-overwriting atomic evidence publisher (F-16)"

$hRawNoBlock = (Get-Content -Path $harnessPath -Raw) -replace '(?s)<#.*?#>', ''
$hCodeOnly = (($hRawNoBlock -split "`r?`n") | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
Assert-True ($hCodeOnly -notmatch 'rm\s+-rf') "Harness never uses unrestricted rm -rf (F-13)"
Assert-True ($hCodeOnly -match 'sp_updateextendedproperty') "Harness reconciles restored DB markers with sp_updateextendedproperty (F-11)"
Assert-True ($hCodeOnly -match 'Resolve-M03FinalStatus') "Harness uses authoritative final-status predicate (F-10)"
Assert-True ($hCodeOnly -match 'Write-JournalEvent') "Harness writes append-only lifecycle journal (F-16)"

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

# 6. F-11: Extended Property Lifecycle & Strict Cleanup Authorization
$runId = [Guid]::NewGuid().ToString("N")
$sha40 = "c079cde96610dceec51bcf725bfccac2cbe7e381"
$nowIso = [DateTimeOffset]::UtcNow.ToString("o")

Assert-True (Test-SourceOwnershipMarkerAbsent @{}).Ok "Source DB with no existing properties passes absence check"
Assert-True (-not (Test-SourceOwnershipMarkerAbsent @{ "RetailFlow.M0.RunId" = "old-run" }).Ok) "Source DB with existing RunId fails absence check"

Assert-True (Test-InheritedOwnershipMarker @{ RunId = $runId; Role = "Source"; RepositorySha = $sha40; CreatedUtc = $nowIso } $runId $sha40 "Source").Ok "Valid inherited marker passes reconciliation check"
Assert-True (-not (Test-InheritedOwnershipMarker @{ RunId = "other-run"; Role = "Source"; RepositorySha = $sha40; CreatedUtc = $nowIso } $runId $sha40 "Source").Ok) "Rejects inherited marker with wrong RunId"
Assert-True (-not (Test-InheritedOwnershipMarker @{ RunId = $runId; Role = "Source"; RepositorySha = "badsha"; CreatedUtc = $nowIso } $runId $sha40 "Source").Ok) "Rejects inherited marker with wrong RepositorySha"
Assert-True (-not (Test-InheritedOwnershipMarker @{ RunId = $runId; Role = "Source"; RepositorySha = $sha40; CreatedUtc = "not-a-date" } $runId $sha40 "Source").Ok) "Rejects inherited marker with malformed CreatedUtc"
Assert-True (-not (Test-InheritedOwnershipMarker @{ RunId = $runId; Role = "FullRestore"; RepositorySha = $sha40; CreatedUtc = $nowIso } $runId $sha40 "Source").Ok) "Rejects inherited marker with unexpected source role"

Assert-True ((Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ExpectedRepositorySha $sha40 -ExpectedDatabaseName "RF_Int_Full_$runId" -ExpectedTargetServer "sql-iso-01" -ObservedRunId $runId -ObservedRole "FullRestore" -ObservedRepositorySha $sha40 -ObservedCreatedUtc $nowIso -ObservedTargetServer "sql-iso-01" -ManifestState "OwnershipVerified" -IsSentinel $false).Ok) "Allows cleanup when all ownership proofs match and state is OwnershipVerified"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ObservedRunId $runId -ObservedRole "FullRestore" -ManifestState "Created" -IsSentinel $false).Ok) "Rejects cleanup when ManifestState is only Created (F-11)"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ObservedRunId "other-run" -ObservedRole "FullRestore" -ManifestState "OwnershipVerified" -IsSentinel $false).Ok) "Blocks cleanup on RunId mismatch"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ObservedRunId "" -ObservedRole "FullRestore" -ManifestState "OwnershipVerified" -IsSentinel $false).Ok) "Blocks cleanup on missing ownership marker"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ObservedRunId $runId -ObservedRole "Source" -ManifestState "OwnershipVerified" -IsSentinel $false).Ok) "Blocks cleanup on role mismatch"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ObservedRunId $runId -ObservedRole "FullRestore" -ManifestState "OwnershipVerified" -IsSentinel $true).Ok) "Never drops collision sentinel"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ObservedRunId $runId -ObservedRole "FullRestore" -ManifestState "CreationFailed" -IsSentinel $false).Ok) "Never drops DB with ManifestState=CreationFailed"

# 7. F-10: Final-Status Predicate Tests
$regAllPass = New-M03ScenarioRegistry
foreach ($s in $regAllPass) { [void](Update-M03ScenarioState $regAllPass $s.id "PASS" "OK" 0) }
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regAllPass) -EvidenceValidationPassed $true).FinalStatus -eq "COMPLETED") "All required PASS + preflight + evidence -> COMPLETED"

$regOneFail = New-M03ScenarioRegistry
foreach ($s in $regOneFail) { [void](Update-M03ScenarioState $regOneFail $s.id "PASS" "OK" 0) }
[void](Update-M03ScenarioState $regOneFail "E1_FULL_RESTORE" "FAIL" "BAD" 1)
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regOneFail) -EvidenceValidationPassed $true).FinalStatus -eq "FAILED") "One required FAIL -> FAILED"

$regOneSkipped = New-M03ScenarioRegistry
foreach ($s in $regOneSkipped) { [void](Update-M03ScenarioState $regOneSkipped $s.id "PASS" "OK" 0) }
[void](Update-M03ScenarioState $regOneSkipped "E5_ENCRYPTED_RESTORE" "SKIPPED")
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regOneSkipped) -EvidenceValidationPassed $true).FinalStatus -ne "COMPLETED") "Mandatory scenario SKIPPED -> never COMPLETED"

Assert-True ((Resolve-M03FinalStatus -PreflightPassed $false -Scenarios @() -DockerUnavailable $true).FinalStatus -eq "BLOCKED") "Docker unavailable -> BLOCKED"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regAllPass) -CleanupFailures 1 -EvidenceValidationPassed $true).FinalStatus -eq "FAILED") "Cleanup failure -> FAILED"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regAllPass) -OrphanedResources @(@{ name = "db1"; intentionalSentinel = $false }) -EvidenceValidationPassed $true).FinalStatus -eq "FAILED") "Non-sentinel orphan resource -> FAILED"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @() -EvidenceValidationPassed $true).FinalStatus -ne "COMPLETED") "No executed scenarios -> never COMPLETED"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -PreflightOnly $true -Scenarios @()).FinalStatus -eq "OFFLINE_PREFLIGHT") "Preflight-only -> OFFLINE_PREFLIGHT (never COMPLETED)"

# 8. F-12 / F-13: Resource State Machine & Path Safety Tests
$dbE = New-DatabaseResourceEntry -RunId $runId -DatabaseName "RF_Int_Src_$runId" -ResourceRole "Source" -ExpectedPrefix "RF_Int_" -RepositorySha $sha40 -TargetServerIdentity "sql-iso-01"
Assert-True ($dbE.resourceState -eq "Planned") "DB entry starts in Planned"
[void](Update-DatabaseResourceManifest $dbE "CreationStarted")
[void](Update-DatabaseResourceManifest $dbE "OwnershipUnknown")
$blockedInvalid = $false
try { [void](Update-DatabaseResourceManifest $dbE "Cleaned") } catch { $blockedInvalid = $true }
Assert-True $blockedInvalid "Blocks invalid OwnershipUnknown -> Cleaned transition (F-12)"

Assert-True ((Test-SafeBackupPath -ApprovedRoot "/var/opt/mssql/backup" -CandidatePath "/var/opt/mssql/backup/retailflow-m0.3/$runId" -IsLinuxPath $true).Ok) "Allows Linux path inside approved root"
Assert-True (-not (Test-SafeBackupPath -ApprovedRoot "/var/opt/mssql/backup" -CandidatePath "/var/opt/mssql/backup/../etc/passwd" -IsLinuxPath $true).Ok) "Rejects Linux path traversal '..'"
Assert-True (-not (Test-SafeBackupPath -ApprovedRoot "/var/opt/mssql/backup" -CandidatePath "/tmp/outside" -IsLinuxPath $true).Ok) "Rejects Linux path outside approved root"

# 9. F-14: Physical Volume Capacity Aggregation Tests
$movesSameVol = @(
    @{ PhysicalDest = "D:\SQLData\db_data_1.mdf"; DestinationDir = "D:\SQLData"; Size = 70000000000 },
    @{ PhysicalDest = "D:\SQLLogs\db_log_1.ldf";  DestinationDir = "D:\SQLLogs"; Size = 70000000000 }
)
$resSameVol = @{
    "D:\SQLData" = @{ VolumeId = "D:"; MountPoint = "D:\"; AvailableBytes = 100000000000 }
    "D:\SQLLogs" = @{ VolumeId = "D:"; MountPoint = "D:\"; AvailableBytes = 100000000000 }
}
Assert-True (-not (Aggregate-CapacityByPhysicalVolume -FileMoves $movesSameVol -ResolvedVolumesByDir $resSameVol -SafetyMargin 1.0).Ok) "Rejects 70GB+70GB on single 100GB physical volume (F-14)"

$resDiffVol = @{
    "D:\SQLData" = @{ VolumeId = "D:"; MountPoint = "D:\"; AvailableBytes = 100000000000 }
    "E:\SQLLogs" = @{ VolumeId = "E:"; MountPoint = "E:\"; AvailableBytes = 100000000000 }
}
$movesDiffVol = @(
    @{ PhysicalDest = "D:\SQLData\db_data_1.mdf"; DestinationDir = "D:\SQLData"; Size = 70000000000 },
    @{ PhysicalDest = "E:\SQLLogs\db_log_1.ldf";  DestinationDir = "E:\SQLLogs"; Size = 70000000000 }
)
Assert-True ((Aggregate-CapacityByPhysicalVolume -FileMoves $movesDiffVol -ResolvedVolumesByDir $resDiffVol -SafetyMargin 1.15).Ok) "Approves 70GB*1.15 on two separate 100GB volumes (F-14)"
Assert-True (-not (Aggregate-CapacityByPhysicalVolume -FileMoves $movesSameVol -ResolvedVolumesByDir @{ "D:\SQLData" = $resSameVol["D:\SQLData"] } -SafetyMargin 1.15).Ok) "Rejects unresolvable destination volume (F-14)"
Assert-True ((Parse-LinuxDfAvailableBytes @("Filesystem 1B-blocks Used Available Use% Mounted on", "/dev/sda1 1000 200 800 20% /var/opt/mssql")).Ok) "Parses valid Linux df -PB1 output"
Assert-True (-not (Parse-LinuxDfAvailableBytes @("bad header")).Ok) "Rejects malformed Linux df -PB1 output"

# 10. F-15: Docker Image Authenticity, Digest, Context & Port Binding Tests
$goodId = "a" * 64
$goodDigest = "sha256:" + ("b" * 64)
$badDigest = "sha256:" + ("c" * 64)
$imgGood = [pscustomobject]@{ RepoDigests = @("mcr.microsoft.com/mssql/server@$goodDigest"); Architecture = "amd64" }
$imgNoDigest = [pscustomobject]@{ RepoDigests = @(); Architecture = "amd64" }
$cGood = [pscustomobject]@{
    Id = $goodId
    State = [pscustomobject]@{ Running = $true }
    Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-iso-01" }
    NetworkSettings = [pscustomobject]@{ Ports = [pscustomobject]@{ "1433/tcp" = @([pscustomobject]@{ HostIp = "127.0.0.1"; HostPort = "14330" }) } }
}
$cStopped = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $false }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-iso-01" } }
$cWrongHost = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $true }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-prod-01" } }
$cSpoofImg = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $true }; Config = [pscustomobject]@{ Image = "evil.registry.example/mcr.microsoft.com/mssql/server:2022-latest"; Hostname = "sql-iso-01" } }

Assert-True ((Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgGood -ExpectedHostPort 14330 -ExpectedArchitecture "amd64").Ok) "Accepts verified official MCR SQL 2022 container with digest, arch & port"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cStopped -ExpectedSqlMachineName "sql-iso-01").Ok) "Rejects stopped container"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cWrongHost -ExpectedSqlMachineName "sql-iso-01").Ok) "Rejects container hostname mismatch"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cSpoofImg -ExpectedSqlMachineName "sql-iso-01").Ok) "Rejects spoofed non-Microsoft registry image (F-15)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgNoDigest).Ok) "Rejects missing RepoDigests when digest required (F-15)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($badDigest) -ImageInspectObj $imgGood).Ok) "Rejects unapproved image digest (F-15)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ExpectedHostPort 14331).Ok) "Rejects mismatched host port binding (F-15)"
Assert-True ((Test-DockerContextLocal -ContextName "desktop-linux" -DockerEndpoint "npipe:////./pipe/dockerDesktopLinuxEngine" -ApprovedContextName "desktop-linux").Ok) "Accepts approved local Docker context"
Assert-True (-not (Test-DockerContextLocal -ContextName "remote" -DockerEndpoint "tcp://10.0.0.9:2376").Ok) "Rejects remote tcp:// Docker daemon (F-15)"

# 11. F-16: Evidence Journal & Non-Overwriting Publication Tests
$tmpTestDir = Join-Path ([System.IO.Path]::GetTempPath()) ("rf-m03-test-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmpTestDir -Force | Out-Null
try {
    $jFile = Join-Path $tmpTestDir "events.jsonl"
    [void](Write-JournalEvent -JournalPath $jFile -RunId $runId -ResourceType "Database" -ResourceId "RF_Test" -PreviousState "Planned" -NewState "CreationStarted" -Operation "CREATE" -Result "STARTED")
    $jLines = @(Get-Content -LiteralPath $jFile)
    Assert-True ($jLines.Count -eq 1 -and (($jLines[0] | ConvertFrom-Json).runId -eq $runId)) "Journal writes valid flushed JSONL event (F-16)"

    $evPath = Join-Path $tmpTestDir "manifest.json"
    Assert-True ((Publish-EvidenceAtomicNoOverwrite -DestinationPath $evPath -EvidenceObject @{ runId = $runId; ok = $true } -RunId $runId).Ok) "Publishes new evidence file atomically"
    Assert-True (-not (Publish-EvidenceAtomicNoOverwrite -DestinationPath $evPath -EvidenceObject @{ runId = "other-run" } -RunId "other-run" -AllowSameRunReplace).Ok) "Refuses to overwrite evidence belonging to another RunId (F-16)"
} finally {
    Remove-Item -LiteralPath $tmpTestDir -Recurse -Force -ErrorAction SilentlyContinue
}

# 12. Git Migration Provenance & DBCC Summary & SQL 2022 Gate
$gitRes = Get-ExpectedMigrationsFromGitCommit -CommitSha "a69aabd3a4354bbf321109aea13b1d9a2b0bc152" -RepoRoot $repoRoot
Assert-True ($gitRes.Ok -and $gitRes.MigrationIds.Count -eq 49) "Derives exact 49 migration IDs from a69aabd"
Assert-True ((Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Drill_01'.") "RF_Drill_01").Ok) "Accepts explicit 0/0 DBCC summary"
Assert-True (-not (Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 1 consistency errors in database 'RF_Drill_01'.") "RF_Drill_01").Ok) "Rejects non-zero DBCC consistency error"
Assert-True ((Test-SqlServer2022Version "16.0.4155.1").Ok) "Accepts SQL Server 2022 (major 16)"
Assert-True (-not (Test-SqlServer2022Version "17.0.1000.1").Ok) "Rejects SQL Server 2025 (major 17)"

Write-Output "=== M0.3 FINAL REMEDIATED UNIT/STATIC SUMMARY: Passed=$passed, Failed=$failed ==="
if ($failed -gt 0) { exit 1 }
