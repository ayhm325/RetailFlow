Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$scriptPath = Join-Path $PSScriptRoot "Invoke-SqlRestoreDrill.ps1"
$harnessPath = Join-Path $PSScriptRoot "Test-SqlRestoreDrillIntegration.ps1"
$libPath = Join-Path $PSScriptRoot "RestoreSafetyLib.ps1"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$passed = 0; $failed = 0
function Assert-True { param([bool]$Condition, [string]$Name) if ($Condition) { $script:passed++; Write-Output "PASS: $Name" } else { $script:failed++; Write-Output "FAIL: $Name" } }

# 1. AST Syntax & Duplicate Function Check
$t1 = $null; $e1 = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$t1, [ref]$e1)
Assert-True ($e1.Count -eq 0) "Invoke-SqlRestoreDrill.ps1 AST has 0 errors"

$t2 = $null; $e2 = $null
[void][System.Management.Automation.Language.Parser]::ParseFile($harnessPath, [ref]$t2, [ref]$e2)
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
Assert-True ($codeOnly -match 'vs\.volume_id') "Queries Windows volume_id from sys.dm_os_volume_stats (F-14)"
Assert-True ($codeOnly -match 'preDbccIdentity') "Child drill captures Pre-DBCC identity before DBCC (F-19)"
Assert-True ($codeOnly -match 'postDbccIdentity') "Child drill captures Post-DBCC identity after DBCC (F-19)"
Assert-True ($codeOnly -match 'SET LANGUAGE us_english') "Child drill sets explicit us_english session language for DBCC summary parser (F-19)"
Assert-True ($codeOnly -match 'if \(-not \$evSaved\)') "Save-Evidence failure forces non-zero exit (F-16)"

$hRawNoBlock = (Get-Content -Path $harnessPath -Raw) -replace '(?s)<#.*?#>', ''
$hCodeOnly = (($hRawNoBlock -split "`r?`n") | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
Assert-True ($hCodeOnly -notmatch 'rm\s+-rf') "Harness never uses unrestricted rm -rf (F-13)"
Assert-True ($hCodeOnly -notmatch 'Remove-Item.*-Recurse') "Harness never uses Remove-Item -Recurse (F-13)"
Assert-True ($hCodeOnly -match 'sp_updateextendedproperty') "Harness reconciles restored DB markers with sp_updateextendedproperty (F-11)"
Assert-True ($hCodeOnly -match 'Resolve-M03FinalStatus') "Harness uses authoritative final-status resolver (F-10)"
Assert-True ($hCodeOnly -match 'Publish-CompletionReceipt') "Harness publishes immutable completion receipt (F-16)"
Assert-True ($hCodeOnly -match 'Test-JournalIntegrity') "Harness validates journal integrity before finalizing (F-16)"
Assert-True ($hCodeOnly -match 'endpoint-challenge-') "Harness verifies SQL endpoint-to-container challenge binding (F-15)"
Assert-True ($hCodeOnly -match '_data_1\.mdf') "File collision sentinel targets exact restore destination file (Sec 16)"

# Load authoritative shared library + drill helpers
. $libPath
foreach ($f in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) {
    if ($f.Name -in @("Test-ExactGitCommitSha", "Get-ExpectedMigrationsFromGitCommit", "Test-SingleHeaderIntegrity", "Test-BackupChainSemantics", "Test-DbccCheckDbOutput", "Build-RestoreMovePlan", "Test-MigrationHistorySet", "Resolve-MatchingVolumeEntry")) {
        Invoke-Expression $f.Extent.Text
    }
}

# 3. Environment & SQL Identifier Safety
Assert-True (Test-NonProductionEnvironment "DisposableIntegration") "Accepts DisposableIntegration consistently"
Assert-True (Test-NonProductionEnvironment "IsolatedRestore") "Accepts IsolatedRestore"
Assert-True (-not (Test-NonProductionEnvironment "Production")) "Rejects Production"
Assert-True (-not (Test-NonProductionEnvironment "")) "Rejects empty environment"
Assert-True ((ConvertTo-SqlQuotedIdentifier "RF_Cert_01").Ok) "Quotes valid SQL identifier safely"
Assert-True (-not (ConvertTo-SqlQuotedIdentifier "bad]name;DROP").Ok) "Rejects unsafe SQL identifier characters (F-17)"

# 4. Binary Thumbprint (F-04)
$tp1 = New-Object byte[] 20; for ($i = 0; $i -lt 20; $i++) { $tp1[$i] = [byte]($i + 1) }
$tp2 = New-Object byte[] 20; for ($i = 0; $i -lt 20; $i++) { $tp2[$i] = [byte]($i + 2) }
$hex1 = (Convert-ThumbprintBytesToHex $tp1).Hex
$hex2 = (Convert-ThumbprintBytesToHex $tp2).Hex
Assert-True ((Convert-ThumbprintBytesToHex $tp1).Ok -and $hex1.Length -eq 40) "Converts valid 20-byte array to 40-hex string"
Assert-True (-not (Convert-ThumbprintBytesToHex $null).Ok) "Rejects NULL thumbprint"
Assert-True (-not (Convert-ThumbprintBytesToHex ([System.DBNull]::Value)).Ok) "Rejects DBNull thumbprint"
Assert-True (-not (Convert-ThumbprintBytesToHex (New-Object byte[] 16)).Ok) "Rejects wrong length (16 bytes)"
Assert-True ((Test-CertificateThumbprintMatch $hex1 ("0x" + $hex1.ToLowerInvariant())).Ok) "Matches 40-hex thumbprint ignoring 0x and case"
Assert-True (-not (Test-CertificateThumbprintMatch $hex1 $hex2).Ok) "Rejects mismatched 20-byte thumbprints"

# 5. F-05 / F-17: Microsoft-accurate Encryption Classification
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "NO_ENCRYPTION"; EncryptorType = ""; EncryptorThumbprint = "" }).State -eq "Unencrypted") "NO_ENCRYPTION -> Unencrypted"
Assert-True ((Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = "CERTIFICATE"; EncryptorThumbprint = $hex1 }).State -eq "Encrypted") "AES_256 + CERTIFICATE -> Encrypted"
$akState = Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = "ASYMMETRIC KEY"; EncryptorThumbprint = $hex1 }
Assert-True ($akState.State -eq "AsymmetricKeyCatalogLookupRequired" -and -not $akState.Ok -and $null -eq $akState.SqlServerSupported) "RESTORE HEADERONLY ASYMMETRIC KEY requires SQL catalog lookup (no invented IsEkmProviderBacked) (F-17)"
$ekmGuid = "11111111-2222-3333-4444-555555555555"
Assert-True ((Test-AsymmetricKeyEkmCatalogMetadata -CatalogRows @(@{ ThumbprintHex = $hex1; provider_type = "CRYPTOGRAPHIC PROVIDER"; ProviderName = "TestEKM"; ProviderGuid = $ekmGuid; ProviderIsEnabled = $true }) -ExpectedProviderGuid $ekmGuid -ExpectedThumbprint $hex1).Code -eq "EKM_ASYMMETRIC_KEY_VERIFIED") "Catalog row with matching thumbprint + CRYPTOGRAPHIC PROVIDER + enabled GUID -> EKM_ASYMMETRIC_KEY_VERIFIED (F-17)"
Assert-True ((Test-AsymmetricKeyEkmCatalogMetadata -CatalogRows @(@{ ThumbprintHex = $hex2; provider_type = "CRYPTOGRAPHIC PROVIDER"; ProviderName = "TestEKM"; ProviderGuid = $ekmGuid; ProviderIsEnabled = $true }) -ExpectedProviderGuid $ekmGuid -ExpectedThumbprint $hex1).Code -eq "ENCRYPTOR_THUMBPRINT_MISMATCH") "EKM catalog row with wrong thumbprint rejected (F-17)"
Assert-True ((Test-AsymmetricKeyEkmCatalogMetadata -CatalogRows @(@{ ThumbprintHex = $hex1; provider_type = ""; ProviderName = ""; ProviderGuid = ""; ProviderIsEnabled = $false }) -ExpectedProviderGuid $ekmGuid -ExpectedThumbprint $hex1).Code -eq "NON_EKM_ASYMMETRIC_KEY_REJECTED") "Catalog row with NULL provider_type -> NON_EKM_ASYMMETRIC_KEY_REJECTED (F-17)"
Assert-True ((Test-AsymmetricKeyEkmCatalogMetadata -CatalogRows @(@{ ThumbprintHex = $hex1; provider_type = "CRYPTOGRAPHIC PROVIDER"; ProviderName = "TestEKM"; ProviderGuid = $ekmGuid; ProviderIsEnabled = $false }) -ExpectedProviderGuid $ekmGuid -ExpectedThumbprint $hex1).Code -eq "EKM_PROVIDER_DISABLED") "Disabled EKM provider rejected (F-17)"
Assert-True ((Test-AsymmetricKeyEkmCatalogMetadata -CatalogRows @(@{ ThumbprintHex = $hex1; provider_type = "CRYPTOGRAPHIC PROVIDER"; ProviderName = "TestEKM"; ProviderGuid = "99999999-9999-9999-9999-999999999999"; ProviderIsEnabled = $true }) -ExpectedProviderGuid $ekmGuid -ExpectedThumbprint $hex1).Code -eq "EKM_PROVIDER_MISMATCH") "Wrong EKM provider GUID rejected (F-17)"
Assert-True ((Test-AsymmetricKeyEkmCatalogMetadata -CatalogRows @() -ExpectedProviderGuid $ekmGuid -ExpectedThumbprint $hex1).Code -eq "ENCRYPTOR_NOT_FOUND") "Empty asymmetric_keys catalog result -> ENCRYPTOR_NOT_FOUND (F-17)"
Assert-True ((Test-AsymmetricKeyEkmCatalogMetadata -CatalogRows @(@{ ThumbprintHex = $hex1; provider_type = "CRYPTOGRAPHIC PROVIDER" }, @{ ThumbprintHex = $hex1; provider_type = "CRYPTOGRAPHIC PROVIDER" }) -ExpectedProviderGuid $ekmGuid -ExpectedThumbprint $hex1).Code -eq "ENCRYPTOR_AMBIGUOUS") "Duplicate asymmetric_keys catalog match -> ENCRYPTOR_AMBIGUOUS (F-17)"
$invState = Get-BackupEncryptionState @{ KeyAlgorithm = "AES_256"; EncryptorType = "INVALID_ENCRYPTOR"; EncryptorThumbprint = $hex1 }
Assert-True ($invState.State -eq "UnsupportedEncryptor" -and $invState.SqlServerSupported -eq $false -and -not $invState.Ok) "Invalid encryptor type rejected as UnsupportedEncryptor (F-17)"
Assert-True ((Test-EncryptorTypeContract "EKM_ASYMMETRIC_KEY").Ok) "Encryptor contract recognizes EKM_ASYMMETRIC_KEY"
Assert-True (-not (Test-EncryptorTypeContract "ASYMMETRIC KEY").Ok) "Encryptor contract rejects non-EKM ASYMMETRIC KEY (F-17)"
Assert-True (-not (Test-EncryptorTypeContract "PASSPHRASE").Ok) "Encryptor contract rejects invalid PASSPHRASE"
Assert-True ((Test-CertificatePolicyMatch "RF_Cert_01" "RF_Cert_01" $hex1 $hex1).Ok) "Certificate policy match succeeds on exact name and thumbprint"
Assert-True (-not (Test-CertificatePolicyMatch "RF_Cert_01" "RF_Cert_01" $hex1 "").Ok) "Certificate policy match rejects missing observed thumbprint (F-17)"
Assert-True (-not (Test-CertificatePolicyMatch "RF_Cert_01" "RF_Cert_01" "" $hex1).Ok) "Certificate policy match rejects missing expected thumbprint (F-17)"
Assert-True (-not (Test-CertificatePolicyMatch "RF_Cert_01" "RF_Other_Cert" $hex1 $hex1).Ok) "Rejects caller override of approvedEncryptionCertName (F-17)"
Assert-True (-not (Test-CertificatePrivateKeyState "NA" "NO_PRIVATE_KEY").Ok) "Rejects pvt_key_encryption_type=NA"
Assert-True ((Test-CertificatePrivateKeyState "MK" "ENCRYPTED_BY_MASTER_KEY").Ok) "Accepts pvt_key_encryption_type=MK"
Assert-True ((Test-CertificatePrivateKeyState "PW" "ENCRYPTED_BY_PASSWORD").Ok) "Accepts pvt_key_encryption_type=PW"
Assert-True ((Test-CertificatePrivateKeyState "SK" "ENCRYPTED_BY_SERVICE_MASTER_KEY").Ok) "Accepts pvt_key_encryption_type=SK"

# 6. F-10: Authoritative Scenario State Machine & Resolver Matrix
$regPos = New-M03ScenarioRegistry
Assert-True ($regPos.Count -eq 22) "Registry contains all 22 required scenarios"
foreach ($s in $regPos) {
    [void](Update-M03ScenarioState $regPos $s.id "RUNNING")
    [void](Update-M03ScenarioState $regPos $s.id "PASS" "OK" 0)
}
$resCompleted = Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regPos) -EvidenceValidationPassed $true -SqlIntegrationExecuted $true -CompletionReceiptVerified $true -RequireDockerIdentity $true -DockerIdentityVerified $true
Assert-True ($resCompleted.FinalStatus -eq "COMPLETED") "All required PASS + receipt + SQL + Docker -> COMPLETED (F-10)"

$termOverwrite = $false
try { [void](Update-M03ScenarioState $regPos "E1_FULL_RESTORE" "FAILED") } catch { $termOverwrite = $true }
Assert-True $termOverwrite "Blocks terminal scenario state overwrite PASS -> FAILED (F-10)"

$regFail = New-M03ScenarioRegistry
foreach ($s in $regFail) { [void](Update-M03ScenarioState $regFail $s.id "RUNNING"); [void](Update-M03ScenarioState $regFail $s.id "PASS" "OK" 0) }
$regFail[3].status = "FAILED"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regFail) -EvidenceValidationPassed $true -SqlIntegrationExecuted $true -CompletionReceiptVerified $true).FinalStatus -eq "FAILED") "One required FAILED -> FAILED"

$regSkip = New-M03ScenarioRegistry
foreach ($s in $regSkip) { [void](Update-M03ScenarioState $regSkip $s.id "RUNNING"); [void](Update-M03ScenarioState $regSkip $s.id "PASS" "OK" 0) }
$regSkip[11].status = "SKIPPED"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regSkip) -EvidenceValidationPassed $true -SqlIntegrationExecuted $true -CompletionReceiptVerified $true).FinalStatus -ne "COMPLETED") "Mandatory SKIPPED -> never COMPLETED"

$regRun = New-M03ScenarioRegistry
foreach ($s in $regRun) { [void](Update-M03ScenarioState $regRun $s.id "RUNNING"); if ($s.id -ne "E2_FULL_DIFF_RESTORE") { [void](Update-M03ScenarioState $regRun $s.id "PASS" "OK" 0) } }
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regRun) -EvidenceValidationPassed $true -SqlIntegrationExecuted $true -CompletionReceiptVerified $true).FinalStatus -ne "COMPLETED") "Scenario stuck RUNNING -> never COMPLETED"

$regMissing = @($regPos | Where-Object { $_.id -ne "E5_ENCRYPTED_RESTORE" })
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios $regMissing -EvidenceValidationPassed $true -SqlIntegrationExecuted $true -CompletionReceiptVerified $true).FinalStatus -ne "COMPLETED") "Omitted required scenario -> never COMPLETED (F-10)"

Assert-True ((Resolve-M03FinalStatus -PreflightPassed $false -Scenarios @() -DockerUnavailable $true -MutationsStarted $false).FinalStatus -eq "BLOCKED") "Docker unavailable before mutation -> BLOCKED (F-10)"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regPos) -SqlIntegrationExecuted $false -EvidenceValidationPassed $true -CompletionReceiptVerified $true).FinalStatus -ne "COMPLETED") "Without real SQL execution -> never COMPLETED"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -Scenarios @($regPos) -EvidenceValidationPassed $true -SqlIntegrationExecuted $true -CompletionReceiptVerified $false).FinalStatus -ne "COMPLETED") "Without verified completion receipt -> never COMPLETED (F-16)"
Assert-True ((Resolve-M03FinalStatus -PreflightPassed $true -PreflightOnly $true -Scenarios @()).FinalStatus -eq "OFFLINE_PREFLIGHT") "Preflight-only -> OFFLINE_PREFLIGHT"

# 7. F-11 & F-12: Extended Property Lifecycle & Strict Cleanup Gate
$runId = [Guid]::NewGuid().ToString("N")
$sha40 = "8a1226082d8f55201758af78381b2e2a27f4aa10"
$nowIso = [DateTimeOffset]::UtcNow.ToString("o")

Assert-True (Test-SourceOwnershipMarkerAbsent @{}).Ok "Empty source DB passes absence check"
Assert-True (-not (Test-SourceOwnershipMarkerAbsent @{ "RetailFlow.M0.RestoreCreatedUtc" = $nowIso }).Ok) "Source DB with existing RestoreCreatedUtc rejected"
Assert-True (Test-InheritedOwnershipMarker @{ RunId = $runId; Role = "Source"; RepositorySha = $sha40; CreatedUtc = $nowIso } $runId $sha40 "Source").Ok "Valid inherited marker passes"
Assert-True (-not (Test-InheritedOwnershipMarker @{ RunId = $runId; Role = "Source"; RepositorySha = $sha40; CreatedUtc = $nowIso; RestoreCreatedUtc = $nowIso } $runId $sha40 "Source").Ok) "Duplicate RestoreCreatedUtc on inherited DB rejected (F-11)"

Assert-True ((Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ExpectedRepositorySha $sha40 -ExpectedDatabaseName "RF_Int_Full_$runId" -ExpectedTargetServer "sql-iso-01" -ObservedRunId $runId -ObservedRole "FullRestore" -ObservedRepositorySha $sha40 -ObservedCreatedUtc $nowIso -ObservedTargetServer "sql-iso-01" -ManifestState "OwnershipVerified" -IsSentinel $false).Ok) "Allows cleanup when all mandatory ownership fields match"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ExpectedRepositorySha $sha40 -ExpectedDatabaseName "RF_Int_Full_$runId" -ExpectedTargetServer "sql-iso-01" -ObservedRunId $runId -ObservedRole "FullRestore" -ObservedRepositorySha "" -ObservedCreatedUtc $nowIso -ObservedTargetServer "sql-iso-01" -ManifestState "OwnershipVerified" -IsSentinel $false).Ok) "Rejects cleanup when ObservedRepositorySha is empty (F-12)"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ExpectedRepositorySha $sha40 -ExpectedDatabaseName "RF_Int_Full_$runId" -ExpectedTargetServer "sql-iso-01" -ObservedRunId $runId -ObservedRole "FullRestore" -ObservedRepositorySha $sha40 -ObservedCreatedUtc $nowIso -ObservedTargetServer "other-srv" -ManifestState "OwnershipVerified" -IsSentinel $false).Ok) "Rejects cleanup on target server mismatch (F-12)"
Assert-True (-not (Test-DatabaseOwnershipForCleanup -DatabaseName "RF_Int_Full_$runId" -AllowedPrefix "RF_Int_" -ExpectedRunId $runId -ExpectedRole "FullRestore" -ExpectedRepositorySha $sha40 -ExpectedDatabaseName "RF_Int_Full_$runId" -ExpectedTargetServer "sql-iso-01" -ObservedRunId $runId -ObservedRole "FullRestore" -ObservedRepositorySha $sha40 -ObservedCreatedUtc $nowIso -ObservedTargetServer "sql-iso-01" -ManifestState "Created" -IsSentinel $false).Ok) "Rejects cleanup when state is only Created"

$dbE = New-DatabaseResourceEntry -RunId $runId -DatabaseName "RF_Int_Src_$runId" -ResourceRole "Source" -ExpectedPrefix "RF_Int_" -RepositorySha $sha40 -TargetServerIdentity "sql-iso-01"
[void](Update-DatabaseResourceManifest $dbE "CreationStarted")
[void](Update-DatabaseResourceManifest $dbE "Created")
$badJump = $false
try { [void](Update-DatabaseResourceManifest $dbE "Cleaned") } catch { $badJump = $true }
Assert-True $badJump "Blocks invalid Created -> Cleaned DB transition (F-12)"

# 8. F-13: Path Safety & File State Machine
Assert-True ((Test-SafeBackupPath -ApprovedRoot "/var/opt/mssql/backup" -CandidatePath "/var/opt/mssql/backup/retailflow-m0.3/$runId" -IsLinuxPath $true).Ok) "Allows absolute Linux path inside root"
Assert-True (-not (Test-SafeBackupPath -ApprovedRoot "/var/opt/mssql/backup" -CandidatePath "relative/path" -IsLinuxPath $true).Ok) "Rejects relative Linux path"
Assert-True (-not (Test-SafeBackupPath -ApprovedRoot "/var/opt/mssql/backup" -CandidatePath "/var/opt/mssql/backup/../etc/passwd" -IsLinuxPath $true).Ok) "Rejects Linux path traversal"
$fe = New-BackupFileResourceEntry -RunId $runId -RelativePath "full.bak" -CanonicalPath "/var/opt/mssql/backup/full.bak" -FileRole "FullBackup" -ExpectedSqlOperation "BACKUP"
$badFileJump = $false
try { [void](Update-BackupFileResourceManifest $fe "Cleaned") } catch { $badFileJump = $true }
Assert-True $badFileJump "Blocks invalid Planned -> Cleaned file transition (F-13)"

# 9. F-14: Physical Volume Capacity (Shared Device Across Two Mount Points!)
$dfA = Parse-LinuxDfAvailableBytes @("Filesystem 1B-blocks Used Available Use% Mounted on", "/dev/sda1 100000000000 0 100000000000 0% /mnt/data")
$dfB = Parse-LinuxDfAvailableBytes @("Filesystem 1B-blocks Used Available Use% Mounted on", "/dev/sda1 100000000000 0 100000000000 0% /mnt/logs")
Assert-True ($dfA.DeviceId -eq $dfB.DeviceId) "Two mount points on /dev/sda1 share identical DeviceId (F-14)"
$movesSharedDev = @(
    @{ PhysicalDest = "/mnt/data/db_data_1.mdf"; DestinationDir = "/mnt/data"; Size = 70000000000 },
    @{ PhysicalDest = "/mnt/logs/db_log_1.ldf";  DestinationDir = "/mnt/logs"; Size = 70000000000 }
)
$resSharedDev = @{
    "/mnt/data" = @{ VolumeId = $dfA.DeviceId; MountPoint = $dfA.MountPoint; AvailableBytes = $dfA.AvailableBytes }
    "/mnt/logs" = @{ VolumeId = $dfB.DeviceId; MountPoint = $dfB.MountPoint; AvailableBytes = $dfB.AvailableBytes }
}
Assert-True (-not (Aggregate-CapacityByPhysicalVolume -FileMoves $movesSharedDev -ResolvedVolumesByDir $resSharedDev -SafetyMargin 1.0).Ok) "Rejects 70GB+70GB across two mounts on single 100GB /dev/sda1 (F-14)"

# 10. F-15: Strict Policy, Docker Context Override, Image OS/Arch/Digest Binding
$goodId = "a" * 64
$goodDigest = "sha256:" + ("b" * 64)
$badDigest = "sha256:" + ("c" * 64)
$imgGood = [pscustomobject]@{ RepoDigests = @("mcr.microsoft.com/mssql/server@$goodDigest"); Architecture = "amd64"; Os = "linux" }
$imgNoDigest = [pscustomobject]@{ RepoDigests = @(); Architecture = "amd64"; Os = "linux" }
$imgWrongOs = [pscustomobject]@{ RepoDigests = @("mcr.microsoft.com/mssql/server@$goodDigest"); Architecture = "amd64"; Os = "windows" }
$cGood = [pscustomobject]@{
    Id = $goodId; State = [pscustomobject]@{ Running = $true }
    Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-iso-01" }
    NetworkSettings = [pscustomobject]@{ Ports = [pscustomobject]@{ "1433/tcp" = @([pscustomobject]@{ HostIp = "127.0.0.1"; HostPort = "14330" }) } }
}
$cStopped = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $false }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-iso-01" } }
$cWrongHost = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $true }; Config = [pscustomobject]@{ Image = "mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04"; Hostname = "sql-prod-01" } }
$cSpoofImg = [pscustomobject]@{ Id = $goodId; State = [pscustomobject]@{ Running = $true }; Config = [pscustomobject]@{ Image = "evil.registry.example/mcr.microsoft.com/mssql/server:2022-latest"; Hostname = "sql-iso-01" } }

Assert-True ((Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgGood -ExpectedHostPort 14330 -ExpectedArchitecture "amd64" -ExpectedOs "linux" -ExpectedContainerId $goodId).Ok) "Accepts fully verified MCR SQL 2022 container"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cStopped -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgGood).Ok) "Rejects stopped container (restored regression)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cWrongHost -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgGood).Ok) "Rejects container hostname mismatch (restored regression)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cSpoofImg -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgGood).Ok) "Rejects spoofed non-Microsoft registry image (restored regression)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgNoDigest).Ok) "Rejects missing RepoDigests (restored regression)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($badDigest) -ImageInspectObj $imgGood).Ok) "Rejects unapproved image digest (restored regression)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgGood -ExpectedHostPort 14331).Ok) "Rejects wrong host port binding (restored regression)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgWrongOs -ExpectedOs "linux").Ok) "Rejects wrong image OS (F-15)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @() -ImageInspectObj $imgGood).Ok) "Rejects empty approved digest list (F-15)"
Assert-True (-not (Test-DockerContainerIdentity -InspectObj $cGood -ExpectedSqlMachineName "sql-iso-01" -ApprovedImageDigests @($goodDigest) -ImageInspectObj $imgGood -ExpectedContainerId ("f" * 64)).Ok) "Rejects container ID change/recreation (F-15)"
Assert-True (-not (Test-DockerContextLocal -ContextName "remote" -DockerEndpoint "tcp://10.0.0.9:2376" -ApprovedContextName "remote").Ok) "Rejects remote tcp:// Docker daemon (restored regression)"
Assert-True (-not (Test-DockerContextLocal -ContextName "desktop-linux" -DockerEndpoint "npipe:////./pipe/dockerDesktopLinuxEngine" -ApprovedContextName "desktop-linux" -DockerHostEnv "tcp://evil:2375").Ok) "Rejects DOCKER_HOST env override (F-15)"

$goodPol = [pscustomobject]@{
    serverName = "sql-iso-01"; machineName = "sql-iso-01"; instanceName = "DEFAULT"
    environment = "DisposableIntegration"; allowedPurpose = "M0.3-Disposable-Integration"
    allowedDestinationDbPrefix = "RF_Int_"; expectedSqlMajorVersion = 16
    expectedTlsMode = "StrictOrMandatoryNoTrustOverride"
    approvedDockerContext = "desktop-linux"; approvedDockerEndpointClass = "LocalNamedPipe"
    approvedImageRepository = "mcr.microsoft.com/mssql/server"; approvedImageDigests = @($goodDigest)
    expectedArchitecture = "amd64"; expectedOs = "linux"; expectedHostPort = 14330
    containerIdentityMode = "PreProvisioned"; expectedContainerId = $goodId
    sqlDatabaseIsolation = "DedicatedDisposableInstance"
    approvedStorageMountPolicy = "VerifiedContainerBackingDevice"
    expectedEncryptorType = "CERTIFICATE"; expectedEncryptionAlgorithm = "AES_256"
    approvedEncryptionCertName = "RF_Cert_01"; expectedCertificateThumbprint = $hex1
}
Assert-True ((Test-DisposableIntegrationPolicy $goodPol).Ok) "Accepts complete v4.0.0 mandatory disposable policy (F-15)"
$badPol = $goodPol.PSObject.Copy(); $badPol.approvedImageDigests = @()
Assert-True (-not (Test-DisposableIntegrationPolicy $badPol).Ok) "Rejects policy with empty approvedImageDigests (F-15)"
$badPolNoCid = $goodPol.PSObject.Copy(); $badPolNoCid.expectedContainerId = ""
Assert-True (-not (Test-DisposableIntegrationPolicy $badPolNoCid).Ok) "Rejects PreProvisioned policy missing expectedContainerId (F-15)"
$badPolNoTp = $goodPol.PSObject.Copy(); $badPolNoTp.expectedCertificateThumbprint = ""
Assert-True (-not (Test-DisposableIntegrationPolicy $badPolNoTp).Ok) "Rejects CERTIFICATE policy missing expectedCertificateThumbprint (F-17)"

# 11. F-16: Sequenced Journal Integrity & Immutable Completion Receipt
$tmpTestDir = Join-Path ([System.IO.Path]::GetTempPath()) ("rf-m03-ind-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmpTestDir -Force | Out-Null
try {
    $jFile = Join-Path $tmpTestDir "events.jsonl"
    [void](Write-JournalEvent -JournalPath $jFile -RunId $runId -SequenceNumber 1 -ScenarioId "PREFLIGHT" -ResourceType "System" -ResourceId "host" -PreviousState "NOT_RUN" -NewState "PASS" -Operation "PREFLIGHT" -Result "OK")
    [void](Write-JournalEvent -JournalPath $jFile -RunId $runId -SequenceNumber 2 -ScenarioId "SRC" -ResourceType "Database" -ResourceId "RF_Src" -PreviousState "Planned" -NewState "CreationStarted" -Operation "CREATE" -Result "STARTED")
    [void](Write-JournalEvent -JournalPath $jFile -RunId $runId -SequenceNumber 3 -ScenarioId "SRC" -ResourceType "Database" -ResourceId "RF_Src" -PreviousState "CreationStarted" -NewState "Created" -Operation "CREATE" -Result "OK")
    Assert-True ((Test-JournalIntegrity -JournalPath $jFile -ExpectedRunId $runId).Ok) "Validates sequential journal integrity (F-16)"
    Assert-True (-not (Test-JournalIntegrity -JournalPath $jFile -ExpectedRunId "wrong-run").Ok) "Rejects journal with mismatched RunId (F-16)"

    $candPath = Join-Path $tmpTestDir "candidate-manifest.json"
    $stubCandPath = Join-Path $tmpTestDir "stub-candidate.json"
    $regPath = Join-Path $tmpTestDir "scenario-registry.json"
    $recPath = Join-Path $tmpTestDir "completion-receipt.json"
    $trustedPolSha = "d" * 64
    $fullReg = New-M03ScenarioRegistry
    foreach ($sc in $fullReg) { [void](Update-M03ScenarioState $fullReg $sc.id "RUNNING"); [void](Update-M03ScenarioState $fullReg $sc.id "PASS" "OK" 0) }
    $fullCand = [ordered]@{
        runId               = $runId
        expectedBaselineSha = $sha40
        policySha256        = $trustedPolSha
        finalStatus         = "OPERATIONAL_CHECKS_PASSED_PENDING_COMPLETION_RECEIPT"
        scenarios           = @($fullReg)
        databases           = @(
            @{ resourceId = "${runId}:Source:RF_Src"; databaseName = "RF_Src"; resourceState = "Cleaned" },
            @{ resourceId = "${runId}:FullRestore:RF_Full"; databaseName = "RF_Full"; resourceState = "Cleaned" }
        )
        files               = @(
            @{ resourceId = "${runId}:FullBackup:full.bak"; relativePath = "full.bak"; resourceState = "Cleaned" },
            @{ resourceId = "${runId}:DiffBackup:diff.bak"; relativePath = "diff.bak"; resourceState = "Cleaned" }
        )
    }
    $expDbIdsFixture = @("${runId}:Source:RF_Src", "${runId}:FullRestore:RF_Full")
    $expFileIdsFixture = @("${runId}:FullBackup:full.bak", "${runId}:DiffBackup:diff.bak")
    Assert-True ((Publish-EvidenceAtomicNoOverwrite -DestinationPath $regPath -EvidenceObject @($fullReg) -RunId $runId).Ok) "Publishes frozen scenario-registry.json"
    Assert-True ((Publish-EvidenceAtomicNoOverwrite -DestinationPath $candPath -EvidenceObject $fullCand -RunId $runId).Ok) "Publishes full valid candidate manifest"

    # Stub candidate manifest MUST be rejected!
    [void](Publish-EvidenceAtomicNoOverwrite -DestinationPath $stubCandPath -EvidenceObject @{ runId = $runId; finalStatus = "OPERATIONAL_CHECKS_PASSED_PENDING_COMPLETION_RECEIPT" } -RunId $runId)
    Assert-True (-not (Test-CandidateManifest -CandidateManifestPath $stubCandPath -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha).Ok) "Rejects stub Candidate Manifest missing scenarios/databases/files (F-16)"

    # Non-COMPLETED receipt must be refused
    Assert-True (-not (Publish-CompletionReceipt -ReceiptPath $recPath -RunId $runId -CandidateManifestPath $candPath -JournalPath $jFile -ScenarioRegistryPath $regPath -FinalStatus "FAILED" -RepositorySha $sha40 -ApprovedPolicySha256 $trustedPolSha).Ok) "Refuses to issue CompletionReceipt for FAILED run (F-16)"

    $recRes = Publish-CompletionReceipt -ReceiptPath $recPath -RunId $runId -CandidateManifestPath $candPath -JournalPath $jFile -ScenarioRegistryPath $regPath -FinalStatus "COMPLETED" -RepositorySha $sha40 -ApprovedPolicySha256 $trustedPolSha -RequiredScenarioCount 22 -PassedScenarioCount 22 -ResourceVerificationResult "PASS" -CleanupVerificationResult "PASS" -DockerIdentityRequired $true -DockerIdentityResult "PASS" -SqlIntegrationExecuted $true -SqlIntegrationResult "PASS"
    Assert-True ($recRes.Ok) "Publishes v3.0 immutable completion receipt (F-16)"
    Assert-True ((Test-CompletionReceipt -ReceiptPath $recPath -ExpectedEvidenceDir $tmpTestDir -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha -ExpectedRequiredScenarioIds $script:RequiredM03ScenarioIds -ExpectedDatabaseResourceIds $expDbIdsFixture -ExpectedFileResourceIds $expFileIdsFixture -DockerIdentityRequired $true -SqlIntegrationRequired $true).Ok) "Independent verifier validates v3.0 receipt + full Candidate Manifest using external trusted inputs (F-16)"
    Assert-True (-not (Test-CompletionReceipt -ReceiptPath $recPath -ExpectedEvidenceDir $tmpTestDir -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha -ExpectedRequiredScenarioIds $script:RequiredM03ScenarioIds -ExpectedDatabaseResourceIds $expDbIdsFixture -ExpectedFileResourceIds $expFileIdsFixture -DockerIdentityRequired $false -SqlIntegrationRequired $true).Ok) "Rejects receipt when dockerIdentityRequired disagrees with trusted input (F-16)"
    Assert-True (-not (Test-CompletionReceipt -ReceiptPath $recPath -ExpectedEvidenceDir $tmpTestDir -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 ("e" * 64) -ExpectedRequiredScenarioIds $script:RequiredM03ScenarioIds -ExpectedDatabaseResourceIds $expDbIdsFixture -ExpectedFileResourceIds $expFileIdsFixture -DockerIdentityRequired $true -SqlIntegrationRequired $true).Ok) "Rejects receipt with unapproved policy SHA-256 (F-16)"
    Assert-True (-not (Test-CompletionReceipt -ReceiptPath $recPath -ExpectedEvidenceDir $tmpTestDir -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha -ExpectedRequiredScenarioIds ($script:RequiredM03ScenarioIds + @("EXTRA_REQUIRED_SCENARIO")) -ExpectedDatabaseResourceIds $expDbIdsFixture -ExpectedFileResourceIds $expFileIdsFixture -DockerIdentityRequired $true -SqlIntegrationRequired $true).Ok) "Rejects receipt when trusted required scenario is missing from frozen registry (F-16)"
    Assert-True (-not (Test-CandidateManifest -CandidateManifestPath $candPath -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha -ExpectedRequiredScenarioIds $script:RequiredM03ScenarioIds -ExpectedScenarioRegistry @($fullReg)).Ok) "Candidate Manifest rejects empty expected DB/file resource sets (F-16)"
    Assert-True (-not (Publish-CompletionReceipt -ReceiptPath $recPath -RunId $runId -CandidateManifestPath $candPath -JournalPath $jFile -ScenarioRegistryPath $regPath -FinalStatus "COMPLETED" -RepositorySha $sha40 -ApprovedPolicySha256 $trustedPolSha).Ok) "Refuses to overwrite existing completion receipt (F-16)"

    # String "false" MUST be rejected by strict JSON Boolean validator (no [bool]"false" -> True bug!)
    $boolBugThrown = $false
    try { [void](Get-RequiredTypedProperty ([pscustomobject]@{ sqlIntegrationExecuted = "false" }) "sqlIntegrationExecuted" "Boolean") } catch { $boolBugThrown = $true }
    Assert-True $boolBugThrown "Rejects string 'false' for JSON Boolean property (F-16)"

    $badJFile = Join-Path $tmpTestDir "bad-events.jsonl"
    [void](Write-JournalEvent -JournalPath $badJFile -RunId $runId -SequenceNumber 1 -ScenarioId "DB" -ResourceType "Database" -ResourceId "RF_Db" -PreviousState "Planned" -NewState "CreationStarted" -Operation "CREATE" -Result "OK")
    [void](Write-JournalEvent -JournalPath $badJFile -RunId $runId -SequenceNumber 2 -ScenarioId "DB" -ResourceType "Database" -ResourceId "RF_Db" -PreviousState "Created" -NewState "Cleaned" -Operation "DROP" -Result "ILLEGAL")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $badJFile -ExpectedRunId $runId).Ok) "Journal validator rejects illegal Created -> Cleaned transition (F-16)"

    $badInitJFile = Join-Path $tmpTestDir "bad-init-events.jsonl"
    [void](Write-JournalEvent -JournalPath $badInitJFile -RunId $runId -SequenceNumber 1 -ScenarioId "DB" -ResourceType "Database" -ResourceId "RF_Db" -PreviousState "Cleaned" -NewState "Cleaned" -Operation "OP" -Result "ILLEGAL")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $badInitJFile -ExpectedRunId $runId).Ok) "Journal validator rejects invalid initial state Cleaned (F-16)"

    $travJFile = Join-Path $tmpTestDir "trav-events.jsonl"
    [void](Write-JournalEvent -JournalPath $travJFile -RunId $runId -SequenceNumber 1 -ScenarioId "PRE" -ResourceType "System" -ResourceId "host" -PreviousState "NOT_RUN" -NewState "PASS" -Operation "OP" -Result "OK" -EvidenceRef "../outside.json")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $travJFile -ExpectedRunId $runId -ExpectedEvidenceRoot $tmpTestDir -ValidateEvidenceFiles).Ok) "Journal validator rejects evidence path traversal (F-16)"

    $unkTypeJFile = Join-Path $tmpTestDir "unk-type-events.jsonl"
    [void](Write-JournalEvent -JournalPath $unkTypeJFile -RunId $runId -SequenceNumber 1 -ScenarioId "DB" -ResourceType "RogueType" -ResourceId "X" -PreviousState "A" -NewState "B" -Operation "OP" -Result "OK")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $unkTypeJFile -ExpectedRunId $runId).Ok) "Journal validator rejects unknown ResourceType (closed allowlist) (F-16)"

    $badScJFile = Join-Path $tmpTestDir "bad-sc-events.jsonl"
    [void](Write-JournalEvent -JournalPath $badScJFile -RunId $runId -SequenceNumber 1 -ScenarioId "SC1" -ResourceType "Scenario" -ResourceId "SC1" -PreviousState "PASS" -NewState "FAILED" -Operation "OP" -Result "ILLEGAL")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $badScJFile -ExpectedRunId $runId).Ok) "Journal validator rejects illegal Scenario PASS -> FAILED transition (F-16)"

    $discJFile = Join-Path $tmpTestDir "disc-events.jsonl"
    [void](Write-JournalEvent -JournalPath $discJFile -RunId $runId -SequenceNumber 1 -ScenarioId "DB" -ResourceType "Database" -ResourceId "RF_Db" -PreviousState "Planned" -NewState "CreationStarted" -Operation "CREATE" -Result "STARTED")
    [void](Write-JournalEvent -JournalPath $discJFile -RunId $runId -SequenceNumber 2 -ScenarioId "DB" -ResourceType "Database" -ResourceId "RF_Db" -PreviousState "Planned" -NewState "CreationStarted" -Operation "CREATE" -Result "DISCONTINUOUS")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $discJFile -ExpectedRunId $runId).Ok) "Stateful journal validator rejects state discontinuity (F-16)"

    $unkStateCandPath = Join-Path $tmpTestDir "unk-state-cand.json"
    $unkStateCand = [ordered]@{
        runId = $runId; expectedBaselineSha = $sha40; policySha256 = $trustedPolSha
        finalStatus = "OPERATIONAL_CHECKS_PASSED_PENDING_COMPLETION_RECEIPT"
        scenarios = @($fullReg)
        databases = @(@{ databaseName = "RF_Src"; resourceState = "UnexpectedState" }, @{ databaseName = "RF_Full"; resourceState = "Cleaned" })
        files = @(@{ relativePath = "full.bak"; resourceState = "Cleaned" }, @{ relativePath = "diff.bak"; resourceState = "Cleaned" })
    }
    [void](Publish-EvidenceAtomicNoOverwrite -DestinationPath $unkStateCandPath -EvidenceObject $unkStateCand -RunId $runId)
    Assert-True (-not (Test-CandidateManifest -CandidateManifestPath $unkStateCandPath -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha).Ok) "Candidate Manifest positive allowlist rejects UnexpectedState DB (F-16)"

    $failScReg = New-M03ScenarioRegistry
    foreach ($sc in $failScReg) { [void](Update-M03ScenarioState $failScReg $sc.id "RUNNING"); [void](Update-M03ScenarioState $failScReg $sc.id "PASS" "OK" 0) }
    $failScReg[0].status = "FAILED"
    $failScCandPath = Join-Path $tmpTestDir "fail-sc-cand.json"
    $failScCand = [ordered]@{
        runId = $runId; expectedBaselineSha = $sha40; policySha256 = $trustedPolSha
        finalStatus = "OPERATIONAL_CHECKS_PASSED_PENDING_COMPLETION_RECEIPT"
        scenarios = @($failScReg)
        databases = @(@{ databaseName = "RF_Src"; resourceState = "Cleaned" }, @{ databaseName = "RF_Full"; resourceState = "Cleaned" })
        files = @(@{ relativePath = "full.bak"; resourceState = "Cleaned" }, @{ relativePath = "diff.bak"; resourceState = "Cleaned" })
    }
    [void](Publish-EvidenceAtomicNoOverwrite -DestinationPath $failScCandPath -EvidenceObject $failScCand -RunId $runId)
    Assert-True (-not (Test-CandidateManifest -CandidateManifestPath $failScCandPath -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha).Ok) "Candidate Manifest rejects required scenario in FAILED state (F-16)"

    $divCandCheck = Test-CandidateManifest -CandidateManifestPath $candPath -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha -ExpectedRequiredScenarioIds $script:RequiredM03ScenarioIds -ExpectedScenarioRegistry @($failScReg)
    Assert-True (-not $divCandCheck.Ok) "Candidate Manifest rejects divergence from frozen scenario-registry.json (F-16)"

    $separateIdEntry = New-DatabaseResourceEntry -RunId $runId -DatabaseName "RF_Full" -ResourceRole "FullRestore" -ExpectedPrefix "RF_" -RepositorySha $sha40 -TargetServerIdentity "sql-iso-01"
    Assert-True ($separateIdEntry.resourceId -eq "${runId}:FullRestore:RF_Full" -and [string]::IsNullOrWhiteSpace($separateIdEntry.databaseGuid)) "DB ResourceId is separate immutable run identity distinct from SQL databaseGuid (F-19)"

    # F-16: Mandatory evidenceRef & rooted/UNC rejection inside Test-JournalIntegrity
    $mandEvJ = Join-Path $tmpTestDir "mand-ev-events.jsonl"
    [void](Write-JournalEvent -JournalPath $mandEvJ -RunId $runId -SequenceNumber 1 -ScenarioId "DBCC" -EventType "DBCC_VERIFIED" -ResourceType "System" -ResourceId "host" -PreviousState "NOT_RUN" -NewState "PASS" -Operation "DBCC" -Result "OK")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $mandEvJ -ExpectedRunId $runId -ExpectedEvidenceRoot $tmpTestDir -ValidateEvidenceFiles).Ok) "Journal rejects mandatory DBCC_VERIFIED event missing evidenceRef (F-16)"
    $uncJ = Join-Path $tmpTestDir "unc-ev-events.jsonl"
    [void](Write-JournalEvent -JournalPath $uncJ -RunId $runId -SequenceNumber 1 -ScenarioId "PRE" -ResourceType "System" -ResourceId "host" -PreviousState "NOT_RUN" -NewState "PASS" -Operation "OP" -Result "OK" -EvidenceRef "\\server\share\ev.json")
    Assert-True (-not (Test-JournalIntegrity -JournalPath $uncJ -ExpectedRunId $runId -ExpectedEvidenceRoot $tmpTestDir -ValidateEvidenceFiles).Ok) "Journal rejects UNC evidence path (F-16)"

    # Real file-byte SHA-256 verification (positive + 1-byte tamper negative)
    $realEvDir = Join-Path $tmpTestDir "ev"
    New-Item -ItemType Directory -Path $realEvDir -Force | Out-Null
    $realEvFile = Join-Path $realEvDir "real-ev.json"
    [System.IO.File]::WriteAllText($realEvFile, '{"ok":true}', (New-Object System.Text.UTF8Encoding($false)))
    $realEvSha = (Get-FileHash -LiteralPath $realEvFile -Algorithm SHA256).Hash.ToLowerInvariant()
    $realEvJ = Join-Path $tmpTestDir "real-sha-events.jsonl"
    $realEvtLine = ([ordered]@{
        eventId = [Guid]::NewGuid().ToString("N"); runId = $runId; sequenceNumber = 1
        timestampUtc = [DateTimeOffset]::UtcNow.ToString("o"); scenarioId = "DBCC"
        eventType = "DBCC_VERIFIED"; resourceType = "System"; resourceId = "host"
        previousState = "NOT_RUN"; newState = "PASS"; operation = "DBCC"; result = "OK"
        evidenceRef = "ev\real-ev.json"; evidenceSha256 = $realEvSha
    } | ConvertTo-Json -Compress) + [Environment]::NewLine
    [System.IO.File]::WriteAllText($realEvJ, $realEvtLine, (New-Object System.Text.UTF8Encoding($false)))
    Assert-True ((Test-JournalIntegrity -JournalPath $realEvJ -ExpectedRunId $runId -ExpectedEvidenceRoot $tmpTestDir -ValidateEvidenceFiles).Ok) "Journal accepts real evidence file with matching SHA-256 (F-16)"
    [System.IO.File]::WriteAllText($realEvFile, '{"ok":false}', (New-Object System.Text.UTF8Encoding($false)))
    Assert-True (-not (Test-JournalIntegrity -JournalPath $realEvJ -ExpectedRunId $runId -ExpectedEvidenceRoot $tmpTestDir -ValidateEvidenceFiles).Ok) "Journal rejects tampered evidence file after 1-byte modification (F-16)"

    # Real Windows Directory Junction Reparse Point test (no admin required)
    $juncTarget = Join-Path ([System.IO.Path]::GetTempPath()) ("rf-junc-tgt-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $juncTarget -Force | Out-Null
    $juncLink = Join-Path $tmpTestDir "junc-dir"
    try {
        [System.IO.File]::WriteAllText((Join-Path $juncTarget "escape.json"), '{"x":1}', (New-Object System.Text.UTF8Encoding($false)))
        $null = & cmd.exe /c mklink /J "`"$juncLink`"" "`"$juncTarget`"" 2>&1
        if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $juncLink)) {
            $juncSafe = Test-SafeBackupPath -ApprovedRoot $tmpTestDir -CandidatePath (Join-Path $juncLink "escape.json") -IsLinuxPath $false
            Assert-True (-not $juncSafe.Ok) "Test-SafeBackupPath rejects real Windows directory junction reparse point (F-16)"
        } else {
            Write-Output "SKIPPED: mklink /J unavailable in this environment (exit=$LASTEXITCODE)"
        }
    } finally {
        if (Test-Path -LiteralPath $juncLink) { & cmd.exe /c rmdir "`"$juncLink`"" 2>&1 | Out-Null }
        if (Test-Path -LiteralPath $juncTarget) { Remove-Item -LiteralPath $juncTarget -Recurse -Force -ErrorAction SilentlyContinue }
    }

    # Real CLI phase-mode rejection tests against Invoke-SqlRestoreDrill.ps1
    $dummyPol = Join-Path $tmpTestDir "dummy.json"
    [System.IO.File]::WriteAllText($dummyPol, '{}', (New-Object System.Text.UTF8Encoding($false)))
    $psExeLocal = (Get-Process -Id $PID).Path
    $pBoth = Start-Process -FilePath $psExeLocal -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $scriptPath, "-FullBackupPath", "x.bak", "-TargetPolicyPath", $dummyPol, "-TargetEnvironment", "DisposableIntegration", "-DestinationDatabase", "RF_Test", "-RestoreOnly", "-DbccOnly") -NoNewWindow -Wait -PassThru -RedirectStandardOutput (Join-Path $tmpTestDir "both.out") -RedirectStandardError (Join-Path $tmpTestDir "both.err")
    Assert-True ($pBoth.ExitCode -eq 10) "Invoke-SqlRestoreDrill rejects invalid -RestoreOnly -DbccOnly combination (exit 10) (F-19)"
    $pNoReg = Start-Process -FilePath $psExeLocal -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $scriptPath, "-FullBackupPath", "x.bak", "-TargetPolicyPath", $dummyPol, "-TargetEnvironment", "DisposableIntegration", "-DestinationDatabase", "RF_Test", "-DbccOnly") -NoNewWindow -Wait -PassThru -RedirectStandardOutput (Join-Path $tmpTestDir "noreg.out") -RedirectStandardError (Join-Path $tmpTestDir "noreg.err")
    Assert-True ($pNoReg.ExitCode -eq 10) "Invoke-SqlRestoreDrill rejects -DbccOnly without registered identity (exit 10) (F-19)"

    # F-16: Candidate Manifest expected file resourceId set equality (NOT relativePath!) + Assert-ExactStringSet
    Assert-True ((Test-CandidateManifest -CandidateManifestPath $candPath -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha -ExpectedDatabaseResourceIds $expDbIdsFixture -ExpectedFileResourceIds $expFileIdsFixture).Ok) "Candidate Manifest matches exact file resourceId set (F-16)"
    Assert-True (-not (Test-CandidateManifest -CandidateManifestPath $candPath -TrustedRunId $runId -TrustedRepositorySha $sha40 -TrustedPolicySha256 $trustedPolSha -ExpectedDatabaseResourceIds $expDbIdsFixture -ExpectedFileResourceIds @("full.bak", "diff.bak")).Ok) "Candidate Manifest refuses comparing file resourceId against relativePath (F-16)"
    $dupThrown = $false
    try { [void](Assert-ExactStringSet -Expected @("a", "a") -Actual @("a") -SetName "TestSet") } catch { $dupThrown = $true }
    Assert-True $dupThrown "Assert-ExactStringSet rejects duplicate identities before sorting (F-16)"
    $noRootJ = Test-JournalIntegrity -JournalPath $jFile -ExpectedRunId $runId -ValidateEvidenceFiles
    Assert-True (-not $noRootJ.Ok) "Journal validator requires ExpectedEvidenceRoot when ValidateEvidenceFiles is set (F-16)"
    $fileIdEntry = New-BackupFileResourceEntry -RunId $runId -RelativePath "full.bak" -CanonicalPath "/var/opt/mssql/backup/full.bak" -FileRole "FullBackup" -ExpectedSqlOperation "BACKUP"
    Assert-True ($fileIdEntry.resourceId -eq "${runId}:FullBackup:full.bak" -and $fileIdEntry.resourceId -ne $fileIdEntry.relativePath) "File ResourceId is distinct from relativePath (F-16)"

    # F-19: Test-DbccExecutionResult positive & negative matrix (full 7-field identity contract + Registered == Pre == Post!)
    $idA = @{ DatabaseId = 10; DatabaseGuid = "11111111-1111-1111-1111-111111111111"; FamilyGuid = "99999999-9999-9999-9999-999999999999"; RecoveryForkGuid = "88888888-8888-8888-8888-888888888888"; DatabaseName = "RF_Full"; DatabaseState = "ONLINE"; TargetServerIdentity = "sql-iso-01" }
    $idB = @{ DatabaseId = 10; DatabaseGuid = "22222222-2222-2222-2222-222222222222"; FamilyGuid = "99999999-9999-9999-9999-999999999999"; RecoveryForkGuid = "88888888-8888-8888-8888-888888888888"; DatabaseName = "RF_Full"; DatabaseState = "ONLINE"; TargetServerIdentity = "sql-iso-01" }
    $idOff = $idA.Clone(); $idOff.DatabaseState = "OFFLINE"
    $goodDbccRec = @{
        ProcessExitCode = 0; SqlCommandSucceeded = $true; SqlExceptionOccurred = $false
        ResourceId = $separateIdEntry.resourceId; DatabaseName = "RF_Full"; TargetServerIdentity = "sql-iso-01"
        Summary = @{ AllocationErrors = 0; ConsistencyErrors = 0; DatabaseName = "RF_Full" }
        RegisteredRestoreIdentity = $idA; PreDbccIdentity = $idA; PostDbccIdentity = $idA
        EvidenceVerified = $true; EvidenceSha256 = ("a" * 64)
    }
    Assert-True ((Test-DbccExecutionResult -Result $goodDbccRec -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Ok) "Test-DbccExecutionResult accepts verified clean DBCC with 7-field identity (F-19)"
    $badReg = $goodDbccRec.Clone(); $badReg.RegisteredRestoreIdentity = $idB
    Assert-True ((Test-DbccExecutionResult -Result $badReg -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Code -eq "DBCC_REGISTERED_IDENTITY_MISMATCH") "Test-DbccExecutionResult rejects Registered != Pre mismatch (F-19)"
    $badOff = $goodDbccRec.Clone(); $badOff.PreDbccIdentity = $idOff; $badOff.PostDbccIdentity = $idOff
    Assert-True ((Test-DbccExecutionResult -Result $badOff -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Code -eq "DBCC_DATABASE_NOT_ONLINE") "Test-DbccExecutionResult rejects OFFLINE database (F-19)"
    $badAlloc = $goodDbccRec.Clone(); $badAlloc.Summary = @{ AllocationErrors = 1; ConsistencyErrors = 0; DatabaseName = "RF_Full" }
    Assert-True ((Test-DbccExecutionResult -Result $badAlloc -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Code -eq "DBCC_ALLOCATION_ERRORS") "Test-DbccExecutionResult rejects non-zero allocation errors (F-19)"
    $badCons = $goodDbccRec.Clone(); $badCons.Summary = @{ AllocationErrors = 0; ConsistencyErrors = 2; DatabaseName = "RF_Full" }
    Assert-True ((Test-DbccExecutionResult -Result $badCons -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Code -eq "DBCC_CONSISTENCY_ERRORS") "Test-DbccExecutionResult rejects non-zero consistency errors (F-19)"
    $badIdChg = $goodDbccRec.Clone(); $badIdChg.PostDbccIdentity = $idB
    Assert-True ((Test-DbccExecutionResult -Result $badIdChg -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Code -eq "DBCC_DATABASE_IDENTITY_CHANGED") "Test-DbccExecutionResult rejects Pre/Post DatabaseGuid change (F-19)"
    $badEv = $goodDbccRec.Clone(); $badEv.EvidenceSha256 = ""
    Assert-True ((Test-DbccExecutionResult -Result $badEv -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Code -eq "DBCC_EVIDENCE_INVALID") "Test-DbccExecutionResult rejects missing evidence SHA-256 (F-19)"
    $badExit = $goodDbccRec.Clone(); $badExit.ProcessExitCode = 17
    Assert-True ((Test-DbccExecutionResult -Result $badExit -ExpectedResourceId $separateIdEntry.resourceId -ExpectedDatabaseName "RF_Full" -ExpectedTargetServerIdentity "sql-iso-01").Code -eq "DBCC_PROCESS_FAILED") "Test-DbccExecutionResult rejects non-zero process exit (F-19)"

    # F-19: Exact DBCC database identity set equality tests (with DatabaseId, DatabaseGuid, FamilyGuid!)
    $g1 = "11111111-1111-1111-1111-111111111111"
    $g2 = "22222222-2222-2222-2222-222222222222"
    $fg = "99999999-9999-9999-9999-999999999999"
    $expDbs = @(
        @{ ResourceId = $g1; DatabaseName = "RF_Full"; DatabaseId = 10; DatabaseGuid = $g1; FamilyGuid = $fg; TargetServerIdentity = "sql-iso-01" },
        @{ ResourceId = $g2; DatabaseName = "RF_Diff"; DatabaseId = 11; DatabaseGuid = $g2; FamilyGuid = $fg; TargetServerIdentity = "sql-iso-01" }
    )
    $goodDbcc = @(
        @{ ResourceId = $g1; DatabaseName = "RF_Full"; DatabaseId = 10; DatabaseGuid = $g1; FamilyGuid = $fg; TargetServerIdentity = "sql-iso-01"; Status = "PASS" },
        @{ ResourceId = $g2; DatabaseName = "RF_Diff"; DatabaseId = 11; DatabaseGuid = $g2; FamilyGuid = $fg; TargetServerIdentity = "sql-iso-01"; Status = "PASS" }
    )
    $wrongGuidDbcc = @(
        @{ ResourceId = $g1; DatabaseName = "RF_Full"; DatabaseId = 10; DatabaseGuid = "33333333-3333-3333-3333-333333333333"; FamilyGuid = $fg; TargetServerIdentity = "sql-iso-01"; Status = "PASS" },
        @{ ResourceId = $g2; DatabaseName = "RF_Diff"; DatabaseId = 11; DatabaseGuid = $g2; FamilyGuid = $fg; TargetServerIdentity = "sql-iso-01"; Status = "PASS" }
    )
    $wrongSrvDbcc = @(
        @{ ResourceId = $g1; DatabaseName = "RF_Full"; DatabaseId = 10; DatabaseGuid = $g1; FamilyGuid = $fg; TargetServerIdentity = "sql-iso-01"; Status = "PASS" },
        @{ ResourceId = $g2; DatabaseName = "RF_Diff"; DatabaseId = 11; DatabaseGuid = $g2; FamilyGuid = $fg; TargetServerIdentity = "other-sql"; Status = "PASS" }
    )
    Assert-True ((Test-DbccDatabaseIdentitySet -ExpectedDatabases $expDbs -DbccResults $goodDbcc).Ok) "Exact DBCC identity set match with DatabaseGuid/FamilyGuid/DatabaseId passes (F-19)"
    Assert-True (-not (Test-DbccDatabaseIdentitySet -ExpectedDatabases $expDbs -DbccResults $wrongGuidDbcc).Ok) "Same DB name/id but wrong DatabaseGuid rejected (F-19)"
    Assert-True (-not (Test-DbccDatabaseIdentitySet -ExpectedDatabases $expDbs -DbccResults $wrongSrvDbcc).Ok) "DBCC result from wrong target server rejected (F-19)"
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

# 13. Consolidated Closure Regression Suite — F-19 Identity Contract, Restore-Ready, DBCC Evidence, Process Launch & F-16 Bypass Removal
$runIdC = [Guid]::NewGuid().ToString("N")
$gDb = "11111111-2222-3333-4444-555555555551"
$gFm = "11111111-2222-3333-4444-555555555552"
$gRk = "11111111-2222-3333-4444-555555555553"
$gAlt = "99999999-2222-3333-4444-555555555559"
$goodIdC = @{
    RunId = $runIdC; DatabaseId = 12; DatabaseGuid = $gDb; FamilyGuid = $gFm; RecoveryForkGuid = $gRk
    DatabaseName = "RF_Int_Full"; DatabaseState = "ONLINE"; TargetServerIdentity = "sql-iso-01"
}
Assert-True ((Test-DatabaseIdentityContract -Identity $goodIdC -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -RequireRunId).Ok) "Identity contract accepts valid 7-field + RunId snapshot (F-19)"
$idBadRun = $goodIdC.Clone(); $idBadRun.RunId = "other-run"
Assert-True (-not (Test-DatabaseIdentityContract -Identity $idBadRun -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -RequireRunId).Ok) "Identity contract rejects RunId mismatch (F-19)"
foreach ($badDbId in @("12", $true, 12.5, [decimal]12, 0, -5, ([long]([int]::MaxValue) + 1))) {
    $idBadNum = $goodIdC.Clone(); $idBadNum.DatabaseId = $badDbId
    Assert-True (-not (Test-DatabaseIdentityContract -Identity $idBadNum -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -RequireRunId).Ok) "Identity contract rejects invalid DatabaseId type/value ($($badDbId.GetType().Name):$badDbId) (F-19)"
}
foreach ($gField in @("DatabaseGuid", "FamilyGuid", "RecoveryForkGuid")) {
    $idEmptyG = $goodIdC.Clone(); $idEmptyG[$gField] = [Guid]::Empty.ToString("D")
    Assert-True (-not (Test-DatabaseIdentityContract -Identity $idEmptyG -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01").Ok) "Identity contract rejects Guid.Empty for $gField (F-19)"
    $idBadG = $goodIdC.Clone(); $idBadG[$gField] = "not-a-guid"
    Assert-True (-not (Test-DatabaseIdentityContract -Identity $idBadG -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01").Ok) "Identity contract rejects malformed $gField (F-19)"
}
$idBadSrv = $goodIdC.Clone(); $idBadSrv.TargetServerIdentity = "other-server"
Assert-True (-not (Test-DatabaseIdentityContract -Identity $idBadSrv -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01").Ok) "Identity contract rejects TargetServerIdentity mismatch (F-19)"
$idBadName = $goodIdC.Clone(); $idBadName.DatabaseName = "RF_Other"
Assert-True (-not (Test-DatabaseIdentityContract -Identity $idBadName -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01").Ok) "Identity contract rejects DatabaseName mismatch (F-19)"
$idBadOff = $goodIdC.Clone(); $idBadOff.DatabaseState = "OFFLINE"
Assert-True (-not (Test-DatabaseIdentityContract -Identity $idBadOff -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01").Ok) "Identity contract rejects OFFLINE state (F-19)"
$idDiffGuid = $goodIdC.Clone(); $idDiffGuid.DatabaseGuid = $gAlt
Assert-True (-not (Test-DatabaseIdentityContract -Identity $goodIdC -CompareTo $idDiffGuid -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -RequireRunId).Ok) "Identity contract rejects Registered != Pre DatabaseGuid (F-19)"

# Test-RestoreReadyEvidence positive & negative suite
$t1Iso = "2026-12-23T10:00:00.0000000+00:00"
$t2Iso = "2026-12-23T10:01:00.0000000+00:00"
$goodRev = [pscustomobject]@{
    exitCode = 0; evidenceCategory = "LIVE_RESTORE_EXECUTION"; outcome = "RESTORE_READY"
    destinationDb = "RF_Int_Full"; startedUtc = $t1Iso; completedUtc = $t2Iso
    details = [pscustomobject]@{
        runId = $runIdC; observedServer = "sql-iso-01"; controlDatabase = "master"
        policyId = "pol-1"; policySha256 = ("a" * 64); expectedBaselineSha = ("b" * 40)
        restoreStartUtc = $t1Iso; restoreCompleteUtc = $t2Iso
    }
}
Assert-True ((Test-RestoreReadyEvidence -EvidenceObject $goodRev -ExpectedDestinationDb "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-RestoreReadyEvidence accepts complete valid object (F-19)"
Assert-True (-not (Test-RestoreReadyEvidence -EvidenceObject $goodRev -ExpectedDestinationDb "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -ObservedProcessExitCode 1).Ok) "Test-RestoreReadyEvidence rejects non-zero Parent OS exit (F-19)"
Assert-True (-not (Test-RestoreReadyEvidence -EvidenceObject "not-an-object" -ExpectedDestinationDb "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-RestoreReadyEvidence rejects non-object JSON root (F-19)"
$badRevOut = $goodRev | ConvertTo-Json -Depth 6 | ConvertFrom-Json; $badRevOut.outcome = "LIVE_RESTORE_PASS"
Assert-True (-not (Test-RestoreReadyEvidence -EvidenceObject $badRevOut -ExpectedDestinationDb "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-RestoreReadyEvidence rejects forged LIVE_RESTORE_PASS outcome (F-19)"
$badRevRun = $goodRev | ConvertTo-Json -Depth 6 | ConvertFrom-Json; $badRevRun.details.runId = "wrong-run"
Assert-True (-not (Test-RestoreReadyEvidence -EvidenceObject $badRevRun -ExpectedDestinationDb "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-RestoreReadyEvidence rejects mismatched runId (F-19)"
$badRevTs = $goodRev | ConvertTo-Json -Depth 6 | ConvertFrom-Json; $badRevTs.details.restoreStartUtc = $t2Iso; $badRevTs.details.restoreCompleteUtc = $t1Iso
Assert-True (-not (Test-RestoreReadyEvidence -EvidenceObject $badRevTs -ExpectedDestinationDb "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-RestoreReadyEvidence rejects reversed Restore timestamps (F-19)"
$badRevExit = $goodRev | ConvertTo-Json -Depth 6 | ConvertFrom-Json; $badRevExit.exitCode = 14
Assert-True (-not (Test-RestoreReadyEvidence -EvidenceObject $badRevExit -ExpectedDestinationDb "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-RestoreReadyEvidence rejects contradictory Child exitCode (F-19)"

# Test-DbccChildEvidenceContract positive & negative suite (synthetic fixtures — NOT live SQL!)
$goodDbccEv = [pscustomobject]@{
    exitCode = 0; evidenceCategory = "LIVE_RESTORE_EXECUTION"; outcome = "DBCC_CHECK_PASS"
    destinationDb = "RF_Int_Full"
    details = [pscustomobject]@{
        runId = $runIdC; targetServerIdentity = "sql-iso-01"; sessionLanguage = "us_english"
        sqlCommandAttempted = $true; sqlCommandCompleted = $true; sqlExceptionOccurred = $false
        sqlInfoMessages = @([pscustomobject]@{ Sequence = 1; Number = 2501; Class = 0; State = 1; Procedure = ""; LineNumber = 1; Message = "CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Int_Full'." })
        dbccSummaryPresent = $true; dbccSummaryParsed = $true; dbccDatabaseName = "RF_Int_Full"
        dbccAllocationErrors = 0; dbccConsistencyErrors = 0; dbccSucceeded = $true
        dbccStartUtc = $t1Iso; dbccCompleteUtc = $t2Iso
        preDbccIdentity = [pscustomobject]$goodIdC; postDbccIdentity = [pscustomobject]$goodIdC
    }
}
Assert-True ((Test-DbccChildEvidenceContract -EvidenceObject $goodDbccEv -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-DbccChildEvidenceContract accepts complete typed synthetic DBCC evidence (F-19)"
foreach ($dropProp in @("sqlExceptionOccurred", "sqlCommandAttempted", "dbccSummaryPresent", "dbccSummaryParsed")) {
    $evDrop = $goodDbccEv | ConvertTo-Json -Depth 8 | ConvertFrom-Json
    $evDrop.details.PSObject.Properties.Remove($dropProp)
    Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $evDrop -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-DbccChildEvidenceContract rejects missing $dropProp (no false default) (F-19)"
}
$evStrBool = $goodDbccEv | ConvertTo-Json -Depth 8 | ConvertFrom-Json; $evStrBool.details.sqlCommandCompleted = "true"
Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $evStrBool -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-DbccChildEvidenceContract rejects string 'true' for Boolean (F-19)"
$evExc = $goodDbccEv | ConvertTo-Json -Depth 8 | ConvertFrom-Json; $evExc.details.sqlExceptionOccurred = $true
Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $evExc -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-DbccChildEvidenceContract rejects sqlExceptionOccurred=true (F-19)"
$evErrCnt = $goodDbccEv | ConvertTo-Json -Depth 8 | ConvertFrom-Json; $evErrCnt.details.dbccConsistencyErrors = 3
Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $evErrCnt -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Test-DbccChildEvidenceContract rejects non-zero consistency errors (F-19)"

# Synthetic DBCC parser actual value preservation
$pOk = Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Int_Full'.") "RF_Int_Full"
Assert-True ($pOk.Ok -and $pOk.SummaryPresent -and $pOk.SummaryParsed -and $pOk.AllocationErrors -eq 0 -and $pOk.ConsistencyErrors -eq 0 -and $pOk.CheckedDatabase -eq "RF_Int_Full") "Test-DbccCheckDbOutput returns actual parsed summary fields (F-19)"
$pMulti = Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Int_Full'.", "CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Int_Full'.") "RF_Int_Full"
Assert-True (-not $pMulti.Ok -and $pMulti.SummaryPresent -and -not $pMulti.SummaryParsed) "Test-DbccCheckDbOutput rejects ambiguous multiple summaries (F-19)"
$pWrongDb = Test-DbccCheckDbOutput @("CHECKDB found 0 allocation errors and 0 consistency errors in database 'OtherDb'.") "RF_Int_Full"
Assert-True (-not $pWrongDb.Ok -and $pWrongDb.CheckedDatabase -eq "OtherDb") "Test-DbccCheckDbOutput rejects wrong DB summary while preserving parsed name (F-19)"
$pMiss = Test-DbccCheckDbOutput @("Info message without summary") "RF_Int_Full"
Assert-True (-not $pMiss.Ok -and -not $pMiss.SummaryPresent -and -not $pMiss.SummaryParsed) "Test-DbccCheckDbOutput rejects missing summary (F-19)"

# F-16: Verify -AllowEmptyResourceSetsForTest bypass removed & prefix-sibling path rejected
$cmCmd = Get-Command Test-CandidateManifest
Assert-True (-not $cmCmd.Parameters.ContainsKey("AllowEmptyResourceSetsForTest")) "Test-CandidateManifest no longer exposes AllowEmptyResourceSetsForTest bypass (F-16)"
$sibBase = Join-Path ([System.IO.Path]::GetTempPath()) ("rf-sib-" + [Guid]::NewGuid().ToString("N"))
$sibEvil = "${sibBase}-evil\secret.json"
Assert-True (-not (Test-SafeBackupPath -ApprovedRoot $sibBase -CandidatePath $sibEvil -IsLinuxPath $false).Ok) "Test-SafeBackupPath rejects prefix-sibling escape (F-16)"
Assert-True (-not (Test-SafeBackupPath -ApprovedRoot $sibBase -CandidatePath "\\server\share\evil.json" -IsLinuxPath $false).Ok) "Test-SafeBackupPath rejects UNC escape from local root (F-16)"

# Real Invoke-DrillChildProcess test with path containing spaces
$spDir = Join-Path ([System.IO.Path]::GetTempPath()) ("rf space test " + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $spDir -Force | Out-Null
try {
    $spOut = Join-Path $spDir "child out.txt"
    $spErr = Join-Path $spDir "child err.txt"
    $psSelf = (Get-Process -Id $PID).Path
    $spRes = Invoke-DrillChildProcess -FilePath $psSelf -Arguments @("-NoProfile", "-Command", "Write-Output 'SPACE_OK'; exit 0") -StdoutPath $spOut -StderrPath $spErr
    Assert-True ($spRes.Ok -and $spRes.ExitCode -eq 0 -and ((Get-Content -LiteralPath $spOut -Raw).Trim() -eq "SPACE_OK")) "Invoke-DrillChildProcess handles paths with spaces and captures stdout/exit (F-19)"
} finally {
    Remove-Item -LiteralPath $spDir -Recurse -Force -ErrorAction SilentlyContinue
}

# 14. Final Acceptance Defect Closure — Producer/Consumer Outcome, InfoMessage Reparse, Orchestration Ordering & Process Result Contract
# --- Defect 1: Real Save-Evidence producer -> disk JSON -> Parent Test-DbccChildEvidenceContract ---
Assert-True ((Resolve-DrillPhaseOutcome -ExitCode 0 -RestoreOnly) -ceq "RESTORE_READY") "Canonical RestoreOnly outcome is RESTORE_READY (Def 1)"
Assert-True ((Resolve-DrillPhaseOutcome -ExitCode 0 -DbccOnly) -ceq "DBCC_CHECK_PASS") "Canonical DbccOnly outcome is DBCC_CHECK_PASS (Def 1)"
Assert-True ((Resolve-DrillPhaseOutcome -ExitCode 1 -DbccOnly) -ceq "FAILED") "Canonical non-zero DbccOnly outcome is FAILED (Def 1)"

$prodDir = Join-Path ([System.IO.Path]::GetTempPath()) ("rf-prod-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $prodDir -Force | Out-Null
try {
    $saveEvAst = $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq "Save-Evidence" }, $false)[0]
    $prodEvPath = Join-Path $prodDir "child-dbcc-emitted.json"
    $prodScript = {
        param($SaveAstText, $OutPath, $RunIdVal, $IdObj, $T1, $T2)
        Invoke-Expression $SaveAstText
        $EvidenceOutputPath = $OutPath
        $OfflinePreflightOnly = $false; $RestoreOnly = $false; $DbccOnly = $true
        $TargetEnvironment = "DisposableIntegration"; $RequestedPurpose = "M0.3-Disposable-Integration"
        $ExpectedBaselineSha = ("b" * 40); $DestinationDatabase = "RF_Int_Full"
        $script:StartUtc = [DateTimeOffset]::Parse($T1)
        $script:LogEntries = New-Object System.Collections.Generic.List[object]
        $details = [ordered]@{
            runId = $RunIdVal; targetServerIdentity = "sql-iso-01"; sessionLanguage = "us_english"
            sqlCommandAttempted = $true; sqlCommandCompleted = $true; sqlExceptionOccurred = $false
            sqlExceptionDetails = @()
            sqlInfoMessages = @(
                [ordered]@{ Sequence = 1; Number = 0; Class = 0; State = 0; Procedure = ""; LineNumber = 1; Message = "DBCC results for 'RF_Int_Full'." },
                [ordered]@{ Sequence = 2; Number = 2501; Class = 0; State = 1; Procedure = ""; LineNumber = 1; Message = "CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Int_Full'." }
            )
            dbccSummaryPresent = $true; dbccSummaryParsed = $true; dbccDatabaseName = "RF_Int_Full"
            dbccAllocationErrors = 0; dbccConsistencyErrors = 0; dbccSucceeded = $true
            dbccStartUtc = $T1; dbccCompleteUtc = $T2
            preDbccIdentity = $IdObj; postDbccIdentity = $IdObj
        }
        return (Save-Evidence -ExitCode 0 -Summary "DBCC_CHECK_PASS test" -Details $details)
    }
    $savedOk = & $prodScript $saveEvAst.Extent.Text $prodEvPath $runIdC $goodIdC $t1Iso $t2Iso
    $emittedObj = Get-Content -LiteralPath $prodEvPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($savedOk -eq $true -and $emittedObj.outcome -ceq "DBCC_CHECK_PASS") "Real Save-Evidence producer emits canonical DBCC_CHECK_PASS JSON to disk (Def 1)"
    $p2c = Test-DbccChildEvidenceContract -EvidenceObject $emittedObj -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0
    Assert-True ($p2c.Ok) "Real Parent Test-DbccChildEvidenceContract accepts JSON emitted by real Child Save-Evidence producer (Def 1)"
    $emittedRestoreOut = $emittedObj | ConvertTo-Json -Depth 8 | ConvertFrom-Json; $emittedRestoreOut.outcome = "RESTORE_READY"
    Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $emittedRestoreOut -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Parent rejects RESTORE_READY outcome supplied as DBCC evidence (Def 1)"
    Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $emittedObj -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 17).Ok) "Parent rejects non-zero OS exit even when Child JSON outcome is DBCC_CHECK_PASS (Def 1)"
} finally {
    Remove-Item -LiteralPath $prodDir -Recurse -Force -ErrorAction SilentlyContinue
}

# --- Defect 2: Raw SQL InfoMessage structural validation & Parent re-parsing ---
$validInfo1 = [ordered]@{ Sequence = 1; Number = 0; Class = 0; State = 0; Procedure = ""; LineNumber = 1; Message = "DBCC results for 'RF_Int_Full'." }
$validInfo2 = [ordered]@{ Sequence = 2; Number = 2501; Class = 0; State = 1; Procedure = ""; LineNumber = 1; Message = "CHECKDB found 0 allocation errors and 0 consistency errors in database 'RF_Int_Full'." }
Assert-True ((Test-SqlInfoMessageRecords -Messages @($validInfo1, $validInfo2)).Ok) "Test-SqlInfoMessageRecords accepts ordered valid InfoMessage objects (Def 2)"
Assert-True (-not (Test-SqlInfoMessageRecords -Messages @()).Ok) "Test-SqlInfoMessageRecords rejects empty array (Def 2)"
Assert-True (-not (Test-SqlInfoMessageRecords -Messages @($null)).Ok) "Test-SqlInfoMessageRecords rejects null element (Def 2)"
Assert-True (-not (Test-SqlInfoMessageRecords -Messages @("plain string")).Ok) "Test-SqlInfoMessageRecords rejects plain string instead of object (Def 2)"
Assert-True (-not (Test-SqlInfoMessageRecords -Messages @([ordered]@{ Sequence = 1; Number = 0; Class = 0; State = 0; Procedure = ""; LineNumber = 1; Message = "   " })).Ok) "Test-SqlInfoMessageRecords rejects whitespace Message text (Def 2)"
Assert-True (-not (Test-SqlInfoMessageRecords -Messages @($validInfo1, $validInfo1)).Ok) "Test-SqlInfoMessageRecords rejects duplicate Sequence values (Def 2)"

$evDisagreeCnt = $goodDbccEv | ConvertTo-Json -Depth 8 | ConvertFrom-Json
$evDisagreeCnt.details.sqlInfoMessages = @([pscustomobject]@{ Sequence = 1; Number = 2501; Class = 0; State = 1; Procedure = ""; LineNumber = 1; Message = "CHECKDB found 1 allocation errors and 0 consistency errors in database 'RF_Int_Full'." })
Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $evDisagreeCnt -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Parent rejects Child claiming 0/0 when raw InfoMessages report 1 allocation error (Def 2)"

$evEmptyInfo = $goodDbccEv | ConvertTo-Json -Depth 8 | ConvertFrom-Json; $evEmptyInfo.details.sqlInfoMessages = @()
Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $evEmptyInfo -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Parent rejects Child claiming dbccSucceeded=true with empty sqlInfoMessages (Def 2)"

$evStrFalse = $goodDbccEv | ConvertTo-Json -Depth 8 | ConvertFrom-Json; $evStrFalse.details.sqlExceptionOccurred = "false"
Assert-True (-not (Test-DbccChildEvidenceContract -EvidenceObject $evStrFalse -ExpectedDatabaseName "RF_Int_Full" -ExpectedTargetServerIdentity "sql-iso-01" -RegisteredRestoreIdentity $goodIdC -ExpectedRunId $runIdC -ObservedProcessExitCode 0).Ok) "Parent rejects string 'false' for sqlExceptionOccurred (Def 2)"

# --- Defect 3: Real Invoke-M03RestoreAndReconcile orchestration ordering (ORCHESTRATION / MOCKED DEPENDENCIES) ---
$mkProcRes = {
    param([int]$ExitCode = 0)
    return [ordered]@{
        StartAttempted = $true; ProcessStarted = $true; ProcessStartException = ""
        ProcessTerminated = $true; ProcessExitCode = $ExitCode
        StdOutCaptureSucceeded = $true; StdErrCaptureSucceeded = $true
        StdOutCaptureError = ""; StdErrCaptureError = ""
        EvidenceWriteSucceeded = $true; EvidenceWriteError = ""
        OverallInvocationSucceeded = $true
    }
}
$trace = New-Object System.Collections.Generic.List[string]
$orchPos = Invoke-M03RestoreAndReconcile `
    -ScenarioId "E1_FULL_RESTORE" -DestDb "RF_Int_Full" -Role "FullRestore" -RunId $runIdC -TargetServerIdentity "sql-iso-01" -ExpectedResourceId "${runIdC}:FullRestore:RF_Int_Full" `
    -InvokeRestoreChild { $trace.Add("RESTORE_START"); $trace.Add("RESTORE_EXIT"); return (& $mkProcRes 0) } `
    -ReadRestoreReadyEvidence { $trace.Add("RESTORE_READY_READ"); return $goodRev } `
    -ReconcileOwnership { $trace.Add("OWNERSHIP_RECONCILE"); return @{ ok = $true } } `
    -VerifyTargetData { $trace.Add("TARGET_DATA_VERIFY"); return $true } `
    -CaptureRegisteredIdentity { $trace.Add("PARENT_ID_REGISTER"); return $goodIdC } `
    -WriteIdentityHandoff { param($r) $trace.Add("HANDOFF_WRITE"); return "C:\fake\handoff.json" } `
    -InvokeDbccChild { param($h) $trace.Add("DBCC_START"); $trace.Add("DBCC_EXIT"); return (& $mkProcRes 0) } `
    -ReadDbccEvidence { $trace.Add("DBCC_EV_READ"); return $goodDbccEv } `
    -ComputeDbccEvidenceSha256 { $trace.Add("DBCC_SHA"); return ("a" * 64) } `
    -VerifyPostDbccReadOnly { $trace.Add("POST_DBCC_READONLY"); return $true } `
    -OnScenarioPass { param($cv, $sh) $trace.Add("SCENARIO_PASS") } `
    -OnScenarioFail { param($c, $r) $trace.Add("SCENARIO_FAIL:$c") }
$expectedOrder = "RESTORE_START,RESTORE_EXIT,RESTORE_READY_READ,OWNERSHIP_RECONCILE,TARGET_DATA_VERIFY,PARENT_ID_REGISTER,HANDOFF_WRITE,DBCC_START,DBCC_EXIT,DBCC_EV_READ,DBCC_SHA,POST_DBCC_READONLY,SCENARIO_PASS"
Assert-True ($orchPos.Ok -and (($trace -join ',') -ceq $expectedOrder)) "Orchestration executes exact Ownership -> Data -> Registration -> Handoff -> DBCC -> Post-ReadOnly -> PASS order (Def 3)"

foreach ($failStage in @("RESTORE", "RESTORE_READY", "OWNERSHIP", "TARGET_DATA", "REGISTER", "HANDOFF", "DBCC_EXIT", "DBCC_EV", "POST_DBCC")) {
    $tNeg = New-Object System.Collections.Generic.List[string]
    $negRes = Invoke-M03RestoreAndReconcile `
        -ScenarioId "E1_FULL_RESTORE" -DestDb "RF_Int_Full" -Role "FullRestore" -RunId $runIdC -TargetServerIdentity "sql-iso-01" -ExpectedResourceId "${runIdC}:FullRestore:RF_Int_Full" `
        -InvokeRestoreChild { $tNeg.Add("RESTORE"); if ($failStage -eq "RESTORE") { return (& $mkProcRes 14) }; return (& $mkProcRes 0) } `
        -ReadRestoreReadyEvidence { $tNeg.Add("RESTORE_READY"); if ($failStage -eq "RESTORE_READY") { return @{ outcome = "WRONG" } }; return $goodRev } `
        -ReconcileOwnership { $tNeg.Add("OWNERSHIP"); if ($failStage -eq "OWNERSHIP") { throw "marker mismatch" }; return @{ ok = $true } } `
        -VerifyTargetData { $tNeg.Add("TARGET_DATA"); return ($failStage -ne "TARGET_DATA") } `
        -CaptureRegisteredIdentity { $tNeg.Add("REGISTER"); if ($failStage -eq "REGISTER") { throw "id query failed" }; return $goodIdC } `
        -WriteIdentityHandoff { param($r) $tNeg.Add("HANDOFF"); if ($failStage -eq "HANDOFF") { throw "disk full" }; return "handoff.json" } `
        -InvokeDbccChild { param($h) $tNeg.Add("DBCC"); if ($failStage -eq "DBCC_EXIT") { return (& $mkProcRes 17) }; return (& $mkProcRes 0) } `
        -ReadDbccEvidence { $tNeg.Add("DBCC_EV"); if ($failStage -eq "DBCC_EV") { return $evEmptyInfo }; return $goodDbccEv } `
        -ComputeDbccEvidenceSha256 { return ("a" * 64) } `
        -VerifyPostDbccReadOnly { $tNeg.Add("POST_DBCC"); return ($failStage -ne "POST_DBCC") } `
        -OnScenarioPass { param($cv, $sh) $tNeg.Add("PASS") } `
        -OnScenarioFail { param($c, $r) $tNeg.Add("FAIL") }
    $noPass = (-not $negRes.Ok) -and ($tNeg -notcontains "PASS") -and ($tNeg -contains "FAIL")
    $blockedDownstream = if ($failStage -in @("RESTORE", "RESTORE_READY", "OWNERSHIP", "TARGET_DATA")) { ($tNeg -notcontains "REGISTER") -and ($tNeg -notcontains "DBCC") } elseif ($failStage -in @("REGISTER", "HANDOFF")) { ($tNeg -notcontains "DBCC") } else { $true }
    Assert-True ($noPass -and $blockedDownstream) "Orchestration failure at $failStage blocks downstream stages and PASS (Def 3)"
}

# --- Defect 4: Process start / termination / stdout / stderr / evidence write separation ---
$fakeOut = Join-Path ([System.IO.Path]::GetTempPath()) ("rf-p4-" + [Guid]::NewGuid().ToString("N") + ".out")
$fakeErr = "$fakeOut.err"
$mkFakeProc = { param($code) return ([pscustomobject]@{ ExitCode = $code } | Add-Member -MemberType ScriptMethod -Name WaitForExit -Value { } -PassThru | Add-Member -MemberType ScriptMethod -Name Dispose -Value { } -PassThru) }
try {
    $pStartFail = Invoke-DrillChildProcess -FilePath "x" -Arguments @("a") -StdoutPath $fakeOut -StderrPath $fakeErr -ProcessStarter { throw "CreateProcess denied" }
    Assert-True (-not $pStartFail.ProcessStarted -and -not $pStartFail.ProcessTerminated -and $null -eq $pStartFail.ProcessExitCode -and -not [string]::IsNullOrWhiteSpace($pStartFail.ProcessStartException)) "Process start failure does not fabricate ExitCode (Def 4)"

    $pStdOutFail = Invoke-DrillChildProcess -FilePath "x" -Arguments @("a") -StdoutPath $fakeOut -StderrPath $fakeErr -ProcessStarter { & $mkFakeProc 0 } -StdOutReader { throw "stdout pipe broken" } -StdErrReader { "ok" }
    Assert-True ($pStdOutFail.ProcessStarted -and $pStdOutFail.ProcessTerminated -and $pStdOutFail.ProcessExitCode -eq 0 -and -not $pStdOutFail.StdOutCaptureSucceeded -and $pStdOutFail.StdErrCaptureSucceeded -and -not $pStdOutFail.OverallInvocationSucceeded) "stdout failure preserves ProcessStarted/ExitCode=0 and StdErrCaptureSucceeded=true (Def 4)"

    $pStdErrFail = Invoke-DrillChildProcess -FilePath "x" -Arguments @("a") -StdoutPath $fakeOut -StderrPath $fakeErr -ProcessStarter { & $mkFakeProc 0 } -StdOutReader { "ok" } -StdErrReader { throw "stderr pipe broken" }
    Assert-True ($pStdErrFail.ProcessStarted -and $pStdErrFail.ProcessTerminated -and $pStdErrFail.ProcessExitCode -eq 0 -and $pStdErrFail.StdOutCaptureSucceeded -and -not $pStdErrFail.StdErrCaptureSucceeded -and -not $pStdErrFail.OverallInvocationSucceeded) "stderr failure preserves ProcessStarted/ExitCode=0 and StdOutCaptureSucceeded=true (Def 4)"

    $pWriteFail = Invoke-DrillChildProcess -FilePath "x" -Arguments @("a") -StdoutPath $fakeOut -StderrPath $fakeErr -ProcessStarter { & $mkFakeProc 0 } -StdOutReader { "ok" } -StdErrReader { "" } -FileWriter { throw "disk full" }
    Assert-True ($pWriteFail.ProcessStarted -and $pWriteFail.ProcessTerminated -and $pWriteFail.ProcessExitCode -eq 0 -and $pWriteFail.StdOutCaptureSucceeded -and $pWriteFail.StdErrCaptureSucceeded -and -not $pWriteFail.EvidenceWriteSucceeded -and -not $pWriteFail.OverallInvocationSucceeded) "Evidence write failure preserves ProcessStarted/ExitCode=0 and stream states (Def 4)"

    $pNonZero = Invoke-DrillChildProcess -FilePath "x" -Arguments @("a") -StdoutPath $fakeOut -StderrPath $fakeErr -ProcessStarter { & $mkFakeProc 17 } -StdOutReader { "out" } -StdErrReader { "err" }
    Assert-True ($pNonZero.ProcessStarted -and $pNonZero.ProcessTerminated -and $pNonZero.ProcessExitCode -eq 17 -and $pNonZero.StdOutCaptureSucceeded -and $pNonZero.StdErrCaptureSucceeded -and $pNonZero.EvidenceWriteSucceeded) "Non-zero exit preserves actual OS ExitCode=17 and captured streams (Def 4)"
} finally {
    Remove-Item -LiteralPath $fakeOut, $fakeErr -Force -ErrorAction SilentlyContinue
}

# 15. Process Result Contract & END_TO_END PROCESS/ORCHESTRATION (Controlled Non-SQL Dependencies)
$htOk = @{
    StartAttempted = $true; ProcessStarted = $true; ProcessTerminated = $true; ProcessExitCode = 0
    StdOutCaptureSucceeded = $true; StdErrCaptureSucceeded = $true; EvidenceWriteSucceeded = $true; OverallInvocationSucceeded = $true
}
$odOk = [ordered]@{
    StartAttempted = $true; ProcessStarted = $true; ProcessTerminated = $true; ProcessExitCode = 0
    StdOutCaptureSucceeded = $true; StdErrCaptureSucceeded = $true; EvidenceWriteSucceeded = $true; OverallInvocationSucceeded = $true
}
Assert-True ((Test-ProcessResultContract -Result $htOk).Ok) "Test-ProcessResultContract accepts valid Hashtable (PRC)"
Assert-True ((Test-ProcessResultContract -Result $odOk).Ok) "Test-ProcessResultContract accepts valid OrderedDictionary (PRC)"
Assert-True ((Test-ProcessResultContract -Result ([pscustomobject]$htOk)).Code -eq "PROCESS_RESULT_INVALID_TYPE") "Test-ProcessResultContract rejects PSCustomObject (PRC)"
Assert-True ((Test-ProcessResultContract -Result $null).Code -eq "PROCESS_RESULT_NULL") "Test-ProcessResultContract rejects null result (PRC)"
Assert-True ((Test-ProcessResultContract -Result "not-a-dict").Code -eq "PROCESS_RESULT_INVALID_TYPE") "Test-ProcessResultContract rejects unsupported string object (PRC)"
$htMissKey = $htOk.Clone(); $htMissKey.Remove("ProcessExitCode")
Assert-True ((Test-ProcessResultContract -Result $htMissKey).Code -eq "PROCESS_RESULT_MISSING_FIELD") "Test-ProcessResultContract rejects missing ProcessExitCode (PRC)"
$htNullExit = $htOk.Clone(); $htNullExit.ProcessExitCode = $null
Assert-True ((Test-ProcessResultContract -Result $htNullExit).Code -eq "PROCESS_RESULT_INVALID_EXIT_CODE") "Test-ProcessResultContract rejects null ProcessExitCode after termination (PRC)"
$htStrExit = $htOk.Clone(); $htStrExit.ProcessExitCode = "0"
Assert-True ((Test-ProcessResultContract -Result $htStrExit).Code -eq "PROCESS_RESULT_INVALID_EXIT_CODE") "Test-ProcessResultContract rejects string ProcessExitCode (PRC)"
$htBoolExit = $htOk.Clone(); $htBoolExit.ProcessExitCode = $false
Assert-True ((Test-ProcessResultContract -Result $htBoolExit).Code -eq "PROCESS_RESULT_INVALID_EXIT_CODE") "Test-ProcessResultContract rejects Boolean ProcessExitCode (PRC)"
$htNoStart = $htOk.Clone(); $htNoStart.ProcessStarted = $false; $htNoStart.ProcessTerminated = $false; $htNoStart.ProcessExitCode = $null
Assert-True ((Test-ProcessResultContract -Result $htNoStart).Code -eq "PROCESS_START_FAILED") "Test-ProcessResultContract rejects ProcessStarted=false (PRC)"
$htNoTerm = $htOk.Clone(); $htNoTerm.ProcessTerminated = $false; $htNoTerm.ProcessExitCode = $null
Assert-True ((Test-ProcessResultContract -Result $htNoTerm).Code -eq "PROCESS_NOT_TERMINATED") "Test-ProcessResultContract rejects ProcessTerminated=false (PRC)"
$htMissOverall = $htOk.Clone(); $htMissOverall.Remove("OverallInvocationSucceeded")
Assert-True ((Test-ProcessResultContract -Result $htMissOverall).Code -eq "PROCESS_RESULT_MISSING_FIELD") "Test-ProcessResultContract rejects missing OverallInvocationSucceeded (PRC)"
$htFalseOverall = $htOk.Clone(); $htFalseOverall.OverallInvocationSucceeded = $false
Assert-True ((Test-ProcessResultContract -Result $htFalseOverall).Code -eq "PROCESS_OVERALL_FAILED") "Test-ProcessResultContract rejects OverallInvocationSucceeded=false (PRC)"

# Real END_TO_END: invoke REAL Invoke-DrillChildProcess -> pass ACTUAL returned OrderedDictionary directly into REAL Invoke-M03RestoreAndReconcile
$e2eDir = Join-Path ([System.IO.Path]::GetTempPath()) ("rf-e2e-prc-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $e2eDir -Force | Out-Null
try {
    $psReal = (Get-Process -Id $PID).Path
    $capturedRestoreObj = $null
    $capturedDbccObj = $null
    $e2eRes = Invoke-M03RestoreAndReconcile `
        -ScenarioId "E1_FULL_RESTORE" -DestDb "RF_Int_Full" -Role "FullRestore" -RunId $runIdC -TargetServerIdentity "sql-iso-01" -ExpectedResourceId "${runIdC}:FullRestore:RF_Int_Full" `
        -InvokeRestoreChild {
            $r = Invoke-DrillChildProcess -FilePath $psReal -Arguments @("-NoProfile", "-Command", "Write-Output 'E2E_RESTORE'; exit 0") -StdoutPath (Join-Path $e2eDir "r.out") -StderrPath (Join-Path $e2eDir "r.err")
            $script:capturedRestoreObj = $r
            return $r
        } `
        -ReadRestoreReadyEvidence { return $goodRev } `
        -ReconcileOwnership { return @{ ok = $true } } `
        -VerifyTargetData { return $true } `
        -CaptureRegisteredIdentity { return $goodIdC } `
        -WriteIdentityHandoff { param($reg) return (Join-Path $e2eDir "handoff.json") } `
        -InvokeDbccChild {
            param($h)
            $d = Invoke-DrillChildProcess -FilePath $psReal -Arguments @("-NoProfile", "-Command", "Write-Output 'E2E_DBCC'; exit 0") -StdoutPath (Join-Path $e2eDir "d.out") -StderrPath (Join-Path $e2eDir "d.err")
            $script:capturedDbccObj = $d
            return $d
        } `
        -ReadDbccEvidence { return $goodDbccEv } `
        -ComputeDbccEvidenceSha256 { return ("a" * 64) } `
        -VerifyPostDbccReadOnly { return $true }
    Assert-True ($capturedRestoreObj -is [System.Collections.Specialized.OrderedDictionary] -and $capturedRestoreObj -is [System.Collections.IDictionary]) "Production Invoke-DrillChildProcess returns OrderedDictionary implementing IDictionary (PRC E2E)"
    Assert-True ($capturedDbccObj -is [System.Collections.Specialized.OrderedDictionary] -and $capturedDbccObj -is [System.Collections.IDictionary]) "DBCC Invoke-DrillChildProcess returns OrderedDictionary implementing IDictionary (PRC E2E)"
    Assert-True ($e2eRes.Ok -and $e2eRes.Code -eq "SCENARIO_PASS" -and $capturedRestoreObj.ProcessExitCode -eq 0 -and $capturedDbccObj.ProcessExitCode -eq 0) "REAL Invoke-DrillChildProcess OrderedDictionary flows directly into REAL Invoke-M03RestoreAndReconcile -> SCENARIO_PASS (PRC E2E)"

    # End-to-end failure: real non-zero child exit blocks PASS and preserves actual OS exit code 17
    $e2eFailExit = Invoke-M03RestoreAndReconcile `
        -ScenarioId "E1_FULL_RESTORE" -DestDb "RF_Int_Full" -Role "FullRestore" -RunId $runIdC -TargetServerIdentity "sql-iso-01" -ExpectedResourceId "${runIdC}:FullRestore:RF_Int_Full" `
        -InvokeRestoreChild { Invoke-DrillChildProcess -FilePath $psReal -Arguments @("-NoProfile", "-Command", "exit 0") -StdoutPath (Join-Path $e2eDir "rf.out") -StderrPath (Join-Path $e2eDir "rf.err") } `
        -ReadRestoreReadyEvidence { return $goodRev } `
        -ReconcileOwnership { return @{ ok = $true } } `
        -VerifyTargetData { return $true } `
        -CaptureRegisteredIdentity { return $goodIdC } `
        -WriteIdentityHandoff { param($reg) return (Join-Path $e2eDir "handoff.json") } `
        -InvokeDbccChild { param($h) Invoke-DrillChildProcess -FilePath $psReal -Arguments @("-NoProfile", "-Command", "exit 17") -StdoutPath (Join-Path $e2eDir "df.out") -StderrPath (Join-Path $e2eDir "df.err") } `
        -ReadDbccEvidence { return $goodDbccEv } `
        -ComputeDbccEvidenceSha256 { return ("a" * 64) } `
        -VerifyPostDbccReadOnly { return $true }
    Assert-True (-not $e2eFailExit.Ok -and $e2eFailExit.ProcessExitCode -eq 17 -and $e2eFailExit.ProcessResultCode -eq "PROCESS_NONZERO_EXIT") "REAL Invoke-DrillChildProcess exit 17 flows into orchestrator, blocks PASS, preserves exit 17 (PRC E2E)"
} finally {
    Remove-Item -LiteralPath $e2eDir -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output "=== M0.3 INDEPENDENT REVIEW UNIT/BEHAVIORAL SUMMARY: Passed=$passed, Failed=$failed ==="
if ($failed -gt 0) { exit 1 }
