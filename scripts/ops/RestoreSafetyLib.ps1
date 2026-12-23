<#
.SYNOPSIS
    Shared SQL Server Restore Safety, Ownership, Capacity, Docker & Evidence Library (M0.3 Final Remediation).
    Single authoritative source for security-critical helpers reused by both
    Invoke-SqlRestoreDrill.ps1 and Test-SqlRestoreDrillIntegration.ps1.
#>
Set-StrictMode -Version Latest

# --- F-03: Authoritative Environment & Identifier Validation ---
function Test-SafeSqlIdentifier {
    param([string]$Name)
    return (-not [string]::IsNullOrWhiteSpace($Name)) -and ($Name -match '^[A-Za-z][A-Za-z0-9_]{0,127}$')
}

function Test-NonProductionEnvironment {
    param([string]$EnvName)
    if ([string]::IsNullOrWhiteSpace($EnvName)) { return $false }
    return (@("IsolatedRestore", "Staging", "LocalDev", "NonProdRestore", "DisposableIntegration") -contains $EnvName.Trim())
}

function Test-ProtectedDatabaseName {
    param([string]$DbName)
    if ([string]::IsNullOrWhiteSpace($DbName)) { return $true }
    return (@("master", "model", "msdb", "tempdb", "RetailFlowProduct", "RetailFlowProd", "Production") -contains $DbName.Trim())
}

function Test-ValidIso8601UtcTimestamp {
    param([string]$Value)
    if ([string]::IsNullOrWhiteSpace($Value)) { return $false }
    $parsed = [DateTimeOffset]::MinValue
    return [DateTimeOffset]::TryParse(
        $Value.Trim(),
        [System.Globalization.CultureInfo]::InvariantCulture,
        [System.Globalization.DateTimeStyles]::AssumeUniversal -bor [System.Globalization.DateTimeStyles]::AdjustToUniversal,
        [ref]$parsed
    )
}

function Test-ExactGitSha40 {
    param([string]$Sha)
    return (-not [string]::IsNullOrWhiteSpace($Sha)) -and ($Sha.Trim() -match '^[0-9a-fA-F]{40}$')
}

# --- F-04: Cross-Version Binary Thumbprint Handling (PS 5.1 & PS 7 compatible) ---
function Convert-ThumbprintBytesToHex {
    param($RawValue)
    if ($null -eq $RawValue -or ($RawValue -is [System.DBNull])) {
        return @{ Ok = $false; Reason = "Thumbprint value is NULL or DBNull." }
    }
    if (-not ($RawValue -is [byte[]])) {
        return @{ Ok = $false; Reason = "Thumbprint must be byte[], got '$($RawValue.GetType().FullName)'." }
    }
    if ($RawValue.Length -ne 20) {
        return @{ Ok = $false; Reason = "SQL Server certificate thumbprint must be 20 bytes (varbinary(20)), got $($RawValue.Length) byte(s)." }
    }
    $hex = [System.BitConverter]::ToString($RawValue).Replace("-", "").ToUpperInvariant()
    return @{ Ok = $true; Hex = $hex }
}

function Normalize-ThumbprintHex {
    param([string]$Value)
    if ([string]::IsNullOrWhiteSpace($Value)) { return "" }
    return ($Value.Trim() -replace '^0x', '' -replace '[\s:-]', '').ToUpperInvariant()
}

function Test-CertificateThumbprintMatch {
    param(
        [string]$BackupHeaderThumbprint,
        [string]$InstalledCertThumbprint
    )
    $b = Normalize-ThumbprintHex $BackupHeaderThumbprint
    $c = Normalize-ThumbprintHex $InstalledCertThumbprint
    if ($b -notmatch '^[0-9A-F]{40}$') {
        return @{ Ok = $false; Reason = "Backup header thumbprint is missing or not a 40-hex SHA-1 thumbprint." }
    }
    if ($c -notmatch '^[0-9A-F]{40}$') {
        return @{ Ok = $false; Reason = "Installed certificate thumbprint is missing or not a 40-hex SHA-1 thumbprint." }
    }
    if ($b -ne $c) {
        return @{ Ok = $false; Reason = "Certificate thumbprint mismatch (installed cert does not match backup EncryptorThumbprint)." }
    }
    return @{ Ok = $true; Thumbprint = $c }
}

# --- F-05 / F-17: Unified Encryption Classification (CERTIFICATE only; explicit UnsupportedEncryptor) ---
function Get-BackupEncryptionState {
    param([Parameter(Mandatory = $true)][hashtable]$Header)
    $alg = ([string]$Header.KeyAlgorithm).Trim()
    $encType = ([string]$Header.EncryptorType).Trim()
    $thumbHex = Normalize-ThumbprintHex ([string]$Header.EncryptorThumbprint)

    $algNone = ([string]::IsNullOrWhiteSpace($alg) -or $alg.Equals("NO_ENCRYPTION", [System.StringComparison]::OrdinalIgnoreCase) -or $alg.Equals("NONE", [System.StringComparison]::OrdinalIgnoreCase))
    $typeNone = ([string]::IsNullOrWhiteSpace($encType) -or $encType.Equals("NONE", [System.StringComparison]::OrdinalIgnoreCase))

    if ($algNone -and $typeNone -and [string]::IsNullOrWhiteSpace($thumbHex)) {
        return @{ State = "Unencrypted"; Ok = $true }
    }
    if ($encType.Equals("ASYMMETRIC KEY", [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ State = "UnsupportedEncryptor"; Ok = $false; Reason = "EncryptorType 'ASYMMETRIC KEY' is not supported; only CERTIFICATE encryption is supported." }
    }
    $knownAlgorithms = @("AES_128", "AES_192", "AES_256", "TRIPLE_DES_3KEY")
    if (($knownAlgorithms -contains $alg.ToUpperInvariant()) -and $encType.Equals("CERTIFICATE", [System.StringComparison]::OrdinalIgnoreCase) -and ($thumbHex -match '^[0-9A-F]{40}$')) {
        return @{ State = "Encrypted"; Algorithm = $alg.ToUpperInvariant(); EncryptorType = "CERTIFICATE"; ThumbprintHex = $thumbHex; Ok = $true }
    }
    return @{ State = "Unknown"; Ok = $false; Reason = "Ambiguous, unsupported, or incomplete encryption metadata (KeyAlgorithm='$alg', EncryptorType='$encType')." }
}

function Test-CertificatePrivateKeyState {
    param([string]$PvtKeyEncryptionType, [string]$PvtKeyEncryptionTypeDesc)
    $code = ([string]$PvtKeyEncryptionType).Trim().ToUpperInvariant()
    $desc = ([string]$PvtKeyEncryptionTypeDesc).Trim().ToUpperInvariant()
    if ([string]::IsNullOrWhiteSpace($code) -or $code -eq "NA" -or $desc -eq "NO_PRIVATE_KEY") {
        return @{ Ok = $false; Reason = "Certificate has no accessible private key (pvt_key_encryption_type='$code', desc='$desc')." }
    }
    if ($code -notin @("MK", "PW", "SK")) {
        return @{ Ok = $false; Reason = "Unsupported pvt_key_encryption_type '$code' (desc='$desc')." }
    }
    return @{ Ok = $true; Code = $code; Description = $desc }
}

# --- F-06 / F-18: Shared TLS & Control Database Preflight (NO LocalDev bypass for DisposableIntegration) ---
function Test-SqlConnectionPreflight {
    param(
        [string]$ConnectionString,
        [string]$TargetEnv,
        [bool]$AllowLocalDevInsecure = $false
    )
    if ([string]::IsNullOrWhiteSpace($ConnectionString)) { return @{ Ok = $false; Reason = "Connection string is empty." } }
    if ([string]::IsNullOrWhiteSpace($TargetEnv) -or -not (Test-NonProductionEnvironment $TargetEnv)) {
        return @{ Ok = $false; Reason = "TargetEnv '$TargetEnv' is not an approved non-production environment." }
    }
    $dbKeys = New-Object System.Collections.Generic.List[string]
    foreach ($part in ($ConnectionString -split ';')) {
        $idx = $part.IndexOf('=')
        if ($idx -le 0) { continue }
        $k = $part.Substring(0, $idx).Trim().ToLowerInvariant()
        if ($k -in @("database", "initial catalog")) { $dbKeys.Add($part.Substring($idx + 1).Trim().Trim('"').Trim("'")) }
    }
    if ($dbKeys.Count -gt 1 -and (@($dbKeys | Select-Object -Unique).Count -gt 1)) {
        return @{ Ok = $false; Reason = "Conflicting Database / Initial Catalog aliases in connection string." }
    }
    try { $b = New-Object Microsoft.Data.SqlClient.SqlConnectionStringBuilder($ConnectionString) }
    catch { return @{ Ok = $false; Reason = "Connection string failed SqlConnectionStringBuilder parsing." } }
    if ([string]::IsNullOrWhiteSpace($b.InitialCatalog) -or $b.InitialCatalog.Trim().ToLowerInvariant() -ne "master") {
        return @{ Ok = $false; Reason = "Control connection string must explicitly target Database=master." }
    }
    $localDevOverrideAllowed = ($AllowLocalDevInsecure -and $TargetEnv.Trim().Equals("LocalDev", [System.StringComparison]::OrdinalIgnoreCase))
    $enc = [string]$b.Encrypt
    if ($enc -in @("Optional", "False") -and -not $localDevOverrideAllowed) {
        return @{ Ok = $false; Reason = "TLS encryption must be Mandatory or Strict (got Encrypt=$enc)." }
    }
    if ($enc -ne "Strict" -and $b.TrustServerCertificate -and -not $localDevOverrideAllowed) {
        return @{ Ok = $false; Reason = "TrustServerCertificate=True is forbidden (including for DisposableIntegration)." }
    }
    return @{ Ok = $true; Builder = $b }
}

# --- F-10: Authoritative Scenario Registry & Final-Status Predicate ---
$script:ValidScenarioStates = @("NOT_STARTED", "RUNNING", "PASS", "FAIL", "BLOCKED", "SKIPPED")

function New-M03ScenarioRegistry {
    $defs = @(
        @{ id = "PREFLIGHT_TLS_TARGET";       name = "Target and TLS preflight";                required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "SRC_DB_CREATE_OWNERSHIP";    name = "Source DB creation and ownership";        required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "BACKUP_FULL_CREATE";         name = "FULL backup creation";                    required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E1_FULL_RESTORE";            name = "FULL restore";                            required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "BACKUP_DIFF_CREATE";         name = "Differential backup creation";            required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E2_FULL_DIFF_RESTORE";       name = "FULL + DIFF restore";                     required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "BACKUP_LOG_CREATE";          name = "LOG backup creation";                     required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E3_FULL_DIFF_LOG_RESTORE";   name = "FULL + DIFF + LOG restore";               required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E4A_MULTISET_AMBIGUOUS";     name = "Ambiguous multi-set rejection";           required = $true; expectedExit = 13; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "E4B_MULTISET_FILE2_RESTORE"; name = "Explicit FILE position restore";          required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "F8_COLLISION_SENTINEL";      name = "Database collision sentinel";             required = $true; expectedExit = 14; expectedResult = "EXPECTED_REJECTION_SENTINEL_PRESERVED" },
        @{ id = "BACKUP_ENC_CREATE";          name = "Encrypted backup creation";               required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E5_ENCRYPTED_RESTORE";       name = "Encrypted restore";                       required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "ENC_NEG_MISSING_CERT";       name = "Missing certificate negative test";       required = $true; expectedExit = 15; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "ENC_NEG_NO_PRIVATE_KEY";     name = "Missing private key negative test";       required = $true; expectedExit = 15; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "ENC_NEG_WRONG_THUMBPRINT";   name = "Wrong certificate thumbprint negative";   required = $true; expectedExit = 15; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "ENC_NEG_UNSUPP_ENCRYPTOR";   name = "Unsupported encryptor negative test";     required = $true; expectedExit = 13; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "DBCC_CHECKDB_ALL_RESTORES";  name = "DBCC CHECKDB for successful restores";    required = $true; expectedExit = 0;  expectedResult = "ZERO_ERROR_EVIDENCE" },
        @{ id = "FILE_COLLISION_SAFETY";      name = "File collision safety";                   required = $true; expectedExit = 14; expectedResult = "EXPECTED_REJECTION_FILE_PRESERVED" },
        @{ id = "CLEANUP_DATABASES";          name = "Database cleanup";                        required = $true; expectedExit = 0;  expectedResult = "ALL_OWNED_CLEANED" },
        @{ id = "CLEANUP_BACKUP_FILES";       name = "Backup file cleanup";                     required = $true; expectedExit = 0;  expectedResult = "ALL_OWNED_CLEANED" },
        @{ id = "EVIDENCE_FINAL_VERIFY";      name = "Final evidence verification";             required = $true; expectedExit = 0;  expectedResult = "PASS" }
    )
    $list = New-Object System.Collections.Generic.List[hashtable]
    foreach ($d in $defs) {
        $list.Add([ordered]@{
            id             = $d.id
            name           = $d.name
            required       = [bool]$d.required
            expectedExit   = [int]$d.expectedExit
            expectedResult = $d.expectedResult
            actualResult   = ""
            startedUtc     = ""
            completedUtc   = ""
            evidenceFile   = ""
            actualExit     = $null
            resourceRefs   = @()
            cleanupStatus  = "NOT_APPLICABLE"
            status         = "NOT_STARTED"
            reason         = ""
        })
    }
    return $list
}

function Update-M03ScenarioState {
    param(
        [Parameter(Mandatory = $true)]$Registry,
        [Parameter(Mandatory = $true)][string]$ScenarioId,
        [Parameter(Mandatory = $true)][ValidateSet("NOT_STARTED", "RUNNING", "PASS", "FAIL", "BLOCKED", "SKIPPED")][string]$Status,
        [string]$ActualResult = "",
        $ActualExit = $null,
        [string]$EvidenceFile = "",
        [string[]]$ResourceRefs = @(),
        [string]$CleanupStatus = "",
        [string]$Reason = ""
    )
    $entry = $Registry | Where-Object { $_.id -eq $ScenarioId } | Select-Object -First 1
    if ($null -eq $entry) { throw "Unknown scenario ID '$ScenarioId' in registry." }
    $now = [DateTimeOffset]::UtcNow.ToString("o")
    if ($Status -eq "RUNNING" -and [string]::IsNullOrWhiteSpace($entry.startedUtc)) { $entry.startedUtc = $now }
    if ($Status -in @("PASS", "FAIL", "BLOCKED", "SKIPPED")) {
        if ([string]::IsNullOrWhiteSpace($entry.startedUtc)) { $entry.startedUtc = $now }
        $entry.completedUtc = $now
    }
    $entry.status = $Status
    if ($ActualResult -ne "") { $entry.actualResult = $ActualResult }
    if ($null -ne $ActualExit) { $entry.actualExit = [int]$ActualExit }
    if ($EvidenceFile -ne "") { $entry.evidenceFile = $EvidenceFile }
    if ($ResourceRefs.Count -gt 0) { $entry.resourceRefs = @($ResourceRefs) }
    if ($CleanupStatus -ne "") { $entry.cleanupStatus = $CleanupStatus }
    if ($Reason -ne "") { $entry.reason = $Reason }
    return $entry
}

function Resolve-M03FinalStatus {
    param(
        [bool]$PreflightPassed = $false,
        [AllowEmptyCollection()][array]$Scenarios = @(),
        [AllowEmptyCollection()][array]$DatabaseResources = @(),
        [AllowEmptyCollection()][array]$FileResources = @(),
        [AllowEmptyCollection()][array]$OrphanedResources = @(),
        [int]$CleanupFailures = 0,
        [int]$UnexpectedFailures = 0,
        [bool]$DockerUnavailable = $false,
        [bool]$PreflightOnly = $false,
        [bool]$EvidenceValidationPassed = $false
    )
    $reasons = New-Object System.Collections.Generic.List[string]

    if ($PreflightOnly) {
        $st = if ($PreflightPassed) { "OFFLINE_PREFLIGHT" } else { "FAILED" }
        $reasons.Add("Preflight-only execution cannot produce SQL_INTEGRATION COMPLETED.")
        return @{ FinalStatus = $st; Reasons = @($reasons) }
    }
    if ($UnexpectedFailures -gt 0) { $reasons.Add("Unexpected failures recorded ($UnexpectedFailures).") }
    if ($CleanupFailures -gt 0) { $reasons.Add("Cleanup failures recorded ($CleanupFailures).") }

    $badDbStates = @("CreationFailed", "OwnershipUnknown", "RestoreFailed", "CleanupFailed", "PreservedForInvestigation")
    foreach ($db in $DatabaseResources) {
        if ($db.isSentinel -eq $true -and $db.resourceState -in @("OwnershipVerified", "PreservedForInvestigation")) { continue }
        if ($db.resourceState -in $badDbStates) {
            $reasons.Add("Database '$($db.databaseName)' is in failure/unknown state '$($db.resourceState)'.")
        }
    }
    $badFileStates = @("CreationFailed", "Partial", "OwnershipUnknown", "CleanupFailed", "PreservedForInvestigation")
    foreach ($f in $FileResources) {
        if ($f.resourceState -in $badFileStates) {
            $reasons.Add("File '$($f.relativePath)' is in failure/unknown state '$($f.resourceState)'.")
        }
    }
    $realOrphans = @($OrphanedResources | Where-Object { -not $_.intentionalSentinel })
    if ($realOrphans.Count -gt 0) {
        $reasons.Add("Unresolved orphaned resources exist ($($realOrphans.Count)).")
    }

    if ($DockerUnavailable -and $UnexpectedFailures -eq 0 -and $CleanupFailures -eq 0 -and $realOrphans.Count -eq 0) {
        $reasons.Add("Docker daemon/environment unavailable for SQL Server 2022 integration.")
        return @{ FinalStatus = "BLOCKED"; Reasons = @($reasons) }
    }

    if (-not $PreflightPassed) { $reasons.Add("Preflight did not pass.") }
    if ($null -eq $Scenarios -or $Scenarios.Count -eq 0) { $reasons.Add("No scenarios executed or registered.") }

    $required = @($Scenarios | Where-Object { $_.required -eq $true })
    if ($required.Count -eq 0) { $reasons.Add("No required scenarios present in registry.") }

    $anyFailed = $false
    $anyBlocked = $false
    foreach ($s in $required) {
        switch ([string]$s.status) {
            "PASS"    { }
            "FAIL"    { $anyFailed = $true; $reasons.Add("Required scenario '$($s.id)' FAILED.") }
            "SKIPPED" { $anyFailed = $true; $reasons.Add("Mandatory scenario '$($s.id)' was SKIPPED.") }
            "BLOCKED" { $anyBlocked = $true; $reasons.Add("Required scenario '$($s.id)' is BLOCKED.") }
            default   { $anyFailed = $true; $reasons.Add("Required scenario '$($s.id)' did not complete (status='$($s.status)').") }
        }
    }

    if (-not $EvidenceValidationPassed) { $reasons.Add("Final evidence verification did not pass.") }

    if ($reasons.Count -eq 0) {
        return @{ FinalStatus = "COMPLETED"; Reasons = @() }
    }
    if (-not $anyFailed -and $anyBlocked -and $UnexpectedFailures -eq 0 -and $CleanupFailures -eq 0 -and $realOrphans.Count -eq 0) {
        return @{ FinalStatus = "BLOCKED"; Reasons = @($reasons) }
    }
    return @{ FinalStatus = "FAILED"; Reasons = @($reasons) }
}

# --- F-11: Extended-Property Ownership Lifecycle & Reconciliation ---
function Test-SourceOwnershipMarkerAbsent {
    param([Parameter(Mandatory = $true)][hashtable]$ObservedProperties)
    $expectedKeys = @("RetailFlow.M0.RunId", "RetailFlow.M0.ResourceRole", "RetailFlow.M0.RepositorySha", "RetailFlow.M0.CreatedUtc")
    $found = @($expectedKeys | Where-Object { $ObservedProperties.ContainsKey($_) -and -not [string]::IsNullOrWhiteSpace([string]$ObservedProperties[$_]) })
    if ($found.Count -gt 0) {
        return @{ Ok = $false; Reason = "Newly created source database unexpectedly already contains ownership properties: $($found -join ', ')." }
    }
    return @{ Ok = $true }
}

function Test-InheritedOwnershipMarker {
    param(
        [Parameter(Mandatory = $true)][hashtable]$ObservedProperties,
        [Parameter(Mandatory = $true)][string]$ExpectedRunId,
        [Parameter(Mandatory = $true)][string]$ExpectedRepositorySha,
        [Parameter(Mandatory = $true)][string]$ExpectedSourceRole
    )
    $runId = [string]$ObservedProperties.RunId
    $role  = [string]$ObservedProperties.Role
    $sha   = [string]$ObservedProperties.RepositorySha
    $cUtc  = [string]$ObservedProperties.CreatedUtc

    if ([string]::IsNullOrWhiteSpace($runId) -or $runId -ne $ExpectedRunId) {
        return @{ Ok = $false; Reason = "Inherited RunId '$runId' does not match current RunId '$ExpectedRunId'." }
    }
    if ([string]::IsNullOrWhiteSpace($sha) -or -not (Test-ExactGitSha40 $sha) -or -not [string]::Equals($sha, $ExpectedRepositorySha, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Inherited RepositorySha '$sha' does not match expected '$ExpectedRepositorySha'." }
    }
    if ([string]::IsNullOrWhiteSpace($role) -or $role -ne $ExpectedSourceRole) {
        return @{ Ok = $false; Reason = "Inherited ResourceRole '$role' does not match expected source role '$ExpectedSourceRole'." }
    }
    if (-not (Test-ValidIso8601UtcTimestamp $cUtc)) {
        return @{ Ok = $false; Reason = "Inherited CreatedUtc '$cUtc' is missing or malformed." }
    }
    return @{ Ok = $true; ProvenanceCreatedUtc = $cUtc }
}

# --- F-01 / F-11: Strict Ownership-Verified Database Cleanup Gate (NO 'Created' allowed) ---
function Test-DatabaseOwnershipForCleanup {
    param(
        [Parameter(Mandatory = $true)][string]$DatabaseName,
        [Parameter(Mandatory = $true)][string]$AllowedPrefix,
        [Parameter(Mandatory = $true)][string]$ExpectedRunId,
        [Parameter(Mandatory = $true)][string]$ExpectedRole,
        [string]$ExpectedRepositorySha = "",
        [string]$ExpectedDatabaseName = "",
        [string]$ExpectedTargetServer = "",
        [string]$ObservedRunId = "",
        [string]$ObservedRole = "",
        [string]$ObservedRepositorySha = "",
        [string]$ObservedCreatedUtc = "",
        [string]$ObservedTargetServer = "",
        [string]$ManifestState = "",
        [bool]$IsSentinel = $false
    )
    if ($IsSentinel) { return @{ Ok = $false; Reason = "Refusing to drop collision sentinel '$DatabaseName'." } }
    if (-not $DatabaseName.StartsWith($AllowedPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Database '$DatabaseName' does not match policy prefix '$AllowedPrefix'." }
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedDatabaseName) -and -not [string]::Equals($DatabaseName, $ExpectedDatabaseName, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Database '$DatabaseName' does not match exact generated name '$ExpectedDatabaseName'." }
    }
    if ($ManifestState -ne "OwnershipVerified") {
        return @{ Ok = $false; Reason = "Manifest state '$ManifestState' does not authorize cleanup; only 'OwnershipVerified' is allowed for '$DatabaseName'." }
    }
    if ([string]::IsNullOrWhiteSpace($ObservedRunId) -or $ObservedRunId -ne $ExpectedRunId) {
        return @{ Ok = $false; Reason = "Database ownership marker RunId '$ObservedRunId' does not match expected '$ExpectedRunId'." }
    }
    if ([string]::IsNullOrWhiteSpace($ObservedRole) -or $ObservedRole -ne $ExpectedRole) {
        return @{ Ok = $false; Reason = "Database ownership marker Role '$ObservedRole' does not match expected '$ExpectedRole'." }
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedRepositorySha)) {
        if ([string]::IsNullOrWhiteSpace($ObservedRepositorySha) -or -not [string]::Equals($ObservedRepositorySha, $ExpectedRepositorySha, [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Reason = "Database ownership marker RepositorySha '$ObservedRepositorySha' does not match expected '$ExpectedRepositorySha'." }
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($ObservedCreatedUtc) -and -not (Test-ValidIso8601UtcTimestamp $ObservedCreatedUtc)) {
        return @{ Ok = $false; Reason = "Database ownership marker CreatedUtc '$ObservedCreatedUtc' is malformed." }
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedTargetServer) -and -not [string]::Equals($ObservedTargetServer, $ExpectedTargetServer, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Target SQL Server identity '$ObservedTargetServer' does not match approved '$ExpectedTargetServer'." }
    }
    return @{ Ok = $true }
}

# --- F-12: Database Resource Manifest State Machine ---
$script:ValidDbTerminalFailureStates = @("OwnershipUnknown", "PreservedForInvestigation")

function New-DatabaseResourceEntry {
    param(
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][string]$DatabaseName,
        [Parameter(Mandatory = $true)][string]$ResourceRole,
        [Parameter(Mandatory = $true)][string]$ExpectedPrefix,
        [Parameter(Mandatory = $true)][string]$RepositorySha,
        [Parameter(Mandatory = $true)][string]$TargetServerIdentity,
        [string]$CreationOperation = "CREATE DATABASE",
        [bool]$IsSentinel = $false
    )
    return [ordered]@{
        runId                   = $RunId
        databaseName            = $DatabaseName
        resourceRole            = $ResourceRole
        expectedPrefix          = $ExpectedPrefix
        repositorySha           = $RepositorySha
        createdUtc              = ""
        restoreCreatedUtc       = ""
        resourceState           = "Planned"
        creationOperation       = $CreationOperation
        ownershipMarkerStatus   = "NOT_SET"
        ownershipVerifiedUtc    = ""
        cleanupAttemptUtc       = ""
        cleanupStatus           = "NOT_ATTEMPTED"
        cleanupError            = ""
        targetServerIdentity    = $TargetServerIdentity
        isSentinel              = $IsSentinel
    }
}

function Update-DatabaseResourceManifest {
    param(
        [Parameter(Mandatory = $true)]$Entry,
        [Parameter(Mandatory = $true)][ValidateSet("Planned", "CreationStarted", "Created", "OwnershipVerified", "CleanupStarted", "Cleaned", "CreationFailed", "OwnershipUnknown", "RestoreFailed", "CleanupFailed", "PreservedForInvestigation")][string]$NewState,
        [string]$CreatedUtc = "",
        [string]$RestoreCreatedUtc = "",
        [string]$OwnershipMarkerStatus = "",
        [string]$CleanupStatus = "",
        [string]$CleanupError = ""
    )
    $prev = [string]$Entry.resourceState
    if ($prev -eq "OwnershipUnknown" -and $NewState -in @("OwnershipVerified", "Cleaned")) {
        throw "Invalid transition: cannot move '$($Entry.databaseName)' from 'OwnershipUnknown' to '$NewState'."
    }
    $now = [DateTimeOffset]::UtcNow.ToString("o")
    $Entry.resourceState = $NewState
    if ($CreatedUtc -ne "") { $Entry.createdUtc = $CreatedUtc }
    elseif ($NewState -eq "Created" -and [string]::IsNullOrWhiteSpace($Entry.createdUtc)) { $Entry.createdUtc = $now }
    if ($RestoreCreatedUtc -ne "") { $Entry.restoreCreatedUtc = $RestoreCreatedUtc }
    if ($OwnershipMarkerStatus -ne "") { $Entry.ownershipMarkerStatus = $OwnershipMarkerStatus }
    if ($NewState -eq "OwnershipVerified") { $Entry.ownershipVerifiedUtc = $now }
    if ($NewState -eq "CleanupStarted") { $Entry.cleanupAttemptUtc = $now }
    if ($CleanupStatus -ne "") { $Entry.cleanupStatus = $CleanupStatus }
    if ($CleanupError -ne "") { $Entry.cleanupError = $CleanupError }
    return @{ PreviousState = $prev; NewState = $NewState; Entry = $Entry }
}

# --- F-13: Backup File Lifecycle & Safe Path Validation ---
function Test-SafeBackupPath {
    param(
        [Parameter(Mandatory = $true)][string]$ApprovedRoot,
        [Parameter(Mandatory = $true)][string]$CandidatePath,
        [bool]$IsLinuxPath = $false
    )
    if ([string]::IsNullOrWhiteSpace($ApprovedRoot) -or [string]::IsNullOrWhiteSpace($CandidatePath)) {
        return @{ Ok = $false; Reason = "ApprovedRoot or CandidatePath is empty." }
    }
    if ($CandidatePath -match '(^|[\\/])\.\.([\\/]|$)') {
        return @{ Ok = $false; Reason = "Path traversal segment '..' rejected in '$CandidatePath'." }
    }
    if ($IsLinuxPath) {
        $normRoot = $ApprovedRoot.Replace('\', '/').TrimEnd('/') + "/"
        $normCand = $CandidatePath.Replace('\', '/')
        if (-not $normCand.StartsWith($normRoot, [System.StringComparison]::Ordinal)) {
            return @{ Ok = $false; Reason = "Linux path '$normCand' escapes approved root '$normRoot'." }
        }
        return @{ Ok = $true; CanonicalPath = $normCand }
    }
    try {
        $fullRoot = [System.IO.Path]::GetFullPath($ApprovedRoot).TrimEnd('\', '/') + "\"
        $fullCand = [System.IO.Path]::GetFullPath($CandidatePath)
    } catch {
        return @{ Ok = $false; Reason = "Failed to canonicalize path '$CandidatePath'." }
    }
    if (-not $fullCand.StartsWith($fullRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Windows path '$fullCand' escapes approved root '$fullRoot'." }
    }
    if (Test-Path -LiteralPath $fullCand) {
        $item = Get-Item -LiteralPath $fullCand -Force
        if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
            return @{ Ok = $false; Reason = "Path '$fullCand' is a symlink/reparse point and is rejected." }
        }
    }
    return @{ Ok = $true; CanonicalPath = $fullCand }
}

function New-BackupFileResourceEntry {
    param(
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][string]$RelativePath,
        [Parameter(Mandatory = $true)][string]$CanonicalPath,
        [Parameter(Mandatory = $true)][string]$FileRole,
        [Parameter(Mandatory = $true)][string]$ExpectedSqlOperation
    )
    return [ordered]@{
        runId                = $RunId
        relativePath         = $RelativePath
        canonicalPath        = $CanonicalPath
        fileRole             = $FileRole
        expectedSqlOperation = $ExpectedSqlOperation
        createdUtc           = ""
        sizeBytes            = $null
        sha256               = ""
        backupSetMetadata    = $null
        ownershipVerified    = $false
        cleanupStatus        = "NOT_ATTEMPTED"
        cleanupError         = ""
        resourceState        = "Planned"
    }
}

function Update-BackupFileResourceManifest {
    param(
        [Parameter(Mandatory = $true)]$Entry,
        [Parameter(Mandatory = $true)][ValidateSet("Planned", "CreationStarted", "Created", "Verified", "CleanupStarted", "Cleaned", "CreationFailed", "Partial", "OwnershipUnknown", "CleanupFailed", "PreservedForInvestigation")][string]$NewState,
        $SizeBytes = $null,
        [string]$Sha256 = "",
        $BackupSetMetadata = $null,
        [bool]$SetOwnershipVerified = $false,
        [string]$CleanupStatus = "",
        [string]$CleanupError = ""
    )
    $prev = [string]$Entry.resourceState
    if ($prev -eq "OwnershipUnknown" -and $NewState -in @("Verified", "Cleaned")) {
        throw "Invalid transition: cannot move file '$($Entry.relativePath)' from 'OwnershipUnknown' to '$NewState'."
    }
    $Entry.resourceState = $NewState
    if ($NewState -in @("Created", "Partial") -and [string]::IsNullOrWhiteSpace($Entry.createdUtc)) {
        $Entry.createdUtc = [DateTimeOffset]::UtcNow.ToString("o")
    }
    if ($null -ne $SizeBytes) { $Entry.sizeBytes = [long]$SizeBytes }
    if ($Sha256 -ne "") { $Entry.sha256 = $Sha256.ToLowerInvariant() }
    if ($null -ne $BackupSetMetadata) { $Entry.backupSetMetadata = $BackupSetMetadata }
    if ($SetOwnershipVerified) { $Entry.ownershipVerified = $true }
    if ($CleanupStatus -ne "") { $Entry.cleanupStatus = $CleanupStatus }
    if ($CleanupError -ne "") { $Entry.cleanupError = $CleanupError }
    return @{ PreviousState = $prev; NewState = $NewState; Entry = $Entry }
}

# --- F-14: Physical Volume Capacity Aggregation ---
function Aggregate-CapacityByPhysicalVolume {
    param(
        [Parameter(Mandatory = $true)][array]$FileMoves,
        [Parameter(Mandatory = $true)][hashtable]$ResolvedVolumesByDir,
        [double]$SafetyMargin = 1.15
    )
    if ($SafetyMargin -lt 1.0) { return @{ Ok = $false; Reason = "CapacitySafetyMargin must be >= 1.0." } }
    if ($null -eq $FileMoves -or $FileMoves.Count -eq 0) { return @{ Ok = $false; Reason = "FileMoves list is empty." } }

    $volumes = @{}
    foreach ($m in $FileMoves) {
        $dir = ([string]$m.DestinationDir).Trim().TrimEnd('\', '/')
        if (-not $ResolvedVolumesByDir.ContainsKey($dir)) {
            return @{ Ok = $false; Reason = "Physical volume identity could not be resolved for destination directory '$dir'." }
        }
        $vInfo = $ResolvedVolumesByDir[$dir]
        if ($null -eq $vInfo -or [string]::IsNullOrWhiteSpace([string]$vInfo.VolumeId)) {
            return @{ Ok = $false; Reason = "Resolved volume identity is missing for '$dir'." }
        }
        if ($null -eq $vInfo.AvailableBytes -or [long]$vInfo.AvailableBytes -lt 0) {
            return @{ Ok = $false; Reason = "Available bytes is negative or missing for volume '$($vInfo.VolumeId)'." }
        }
        $volId = [string]$vInfo.VolumeId
        $reqBytes = [long][Math]::Ceiling([long]$m.Size * $SafetyMargin)
        if (-not $volumes.ContainsKey($volId)) {
            $volumes[$volId] = [ordered]@{
                volumeId       = $volId
                mountPoint     = [string]$vInfo.MountPoint
                availableBytes = [long]$vInfo.AvailableBytes
                requiredBytes  = [long]0
                safetyMargin   = $SafetyMargin
                files          = @()
                decision       = "PENDING"
            }
        } elseif ([long]$volumes[$volId].availableBytes -ne [long]$vInfo.AvailableBytes) {
            return @{ Ok = $false; Reason = "Conflicting availableBytes reported for volume '$volId'." }
        }
        $volumes[$volId].requiredBytes += $reqBytes
        $volumes[$volId].files += [string]$m.PhysicalDest
    }

    foreach ($k in $volumes.Keys) {
        $v = $volumes[$k]
        if ([long]$v.availableBytes -lt [long]$v.requiredBytes) {
            $v.decision = "INSUFFICIENT"
            return @{
                Ok      = $false
                Volumes = $volumes
                Reason  = "Insufficient aggregate capacity on volume '$($v.volumeId)' (mount='$($v.mountPoint)'): required=$($v.requiredBytes), available=$($v.availableBytes)."
            }
        }
        $v.decision = "PASS"
    }
    return @{ Ok = $true; Volumes = $volumes }
}

function Parse-LinuxDfAvailableBytes {
    param([AllowEmptyCollection()][string[]]$DfLines = @())
    if ($null -eq $DfLines -or $DfLines.Count -lt 2) { return @{ Ok = $false; Reason = "df -PB1 output did not contain header + data line." } }
    $tokens = @($DfLines[1].Trim() -split '\s+')
    if ($tokens.Count -lt 6 -or ($tokens[3] -notmatch '^\d+$')) { return @{ Ok = $false; Reason = "Unexpected df -PB1 output format: '$($DfLines[1])'." } }
    $avail = [long]$tokens[3]
    if ($avail -lt 0) { return @{ Ok = $false; Reason = "Negative available bytes from df -PB1." } }
    return @{ Ok = $true; Filesystem = $tokens[0]; AvailableBytes = $avail; MountPoint = $tokens[5] }
}

# --- F-15: Docker Image Authenticity, Context & Container Binding ---
function Test-DockerContextLocal {
    param(
        [Parameter(Mandatory = $true)][string]$ContextName,
        [Parameter(Mandatory = $true)][string]$DockerEndpoint,
        [string]$ApprovedContextName = ""
    )
    if ([string]::IsNullOrWhiteSpace($ContextName) -or [string]::IsNullOrWhiteSpace($DockerEndpoint)) {
        return @{ Ok = $false; Reason = "Docker context name or endpoint is empty." }
    }
    if (-not [string]::IsNullOrWhiteSpace($ApprovedContextName) -and -not [string]::Equals($ContextName.Trim(), $ApprovedContextName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Active Docker context '$ContextName' does not match approved context '$ApprovedContextName'." }
    }
    $ep = $DockerEndpoint.Trim().ToLowerInvariant()
    if (-not ($ep.StartsWith("npipe://") -or $ep.StartsWith("unix://"))) {
        return @{ Ok = $false; Reason = "Docker endpoint '$DockerEndpoint' is not a local pipe/socket daemon; remote daemons are rejected." }
    }
    return @{ Ok = $true; ContextName = $ContextName.Trim(); Endpoint = $DockerEndpoint.Trim() }
}

function Test-DockerContainerIdentity {
    param(
        [Parameter(Mandatory = $true)]$InspectObj,
        [Parameter(Mandatory = $true)][string]$ExpectedSqlMachineName,
        [AllowEmptyCollection()][string[]]$ApprovedImageDigests = @(),
        $ImageInspectObj = $null,
        [int]$ExpectedHostPort = 0,
        [string]$ExpectedArchitecture = ""
    )
    if ($null -eq $InspectObj) { return @{ Ok = $false; Reason = "Docker inspect result is null." } }
    if (-not $InspectObj.State -or $InspectObj.State.Running -ne $true) {
        return @{ Ok = $false; Reason = "Docker container is not running." }
    }
    $id = ([string]$InspectObj.Id).Trim()
    if ($id -notmatch '^[0-9a-fA-F]{64}$') {
        return @{ Ok = $false; Reason = "Docker container ID is missing or not immutable 64-hex ID." }
    }
    $img = ([string]$InspectObj.Config.Image).Trim()
    if ($img -notmatch '^mcr\.microsoft\.com/mssql/server(:|@|$)') {
        return @{ Ok = $false; Reason = "Docker image '$img' is not from official repository 'mcr.microsoft.com/mssql/server'." }
    }
    $cHost = ([string]$InspectObj.Config.Hostname).Trim()
    if ([string]::IsNullOrWhiteSpace($cHost) -or -not [string]::Equals($cHost, $ExpectedSqlMachineName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Container hostname '$cHost' does not match SQL Server MachineName '$ExpectedSqlMachineName'." }
    }

    $matchedDigest = ""
    $repoDigests = @()
    if ($null -ne $ImageInspectObj -and $ImageInspectObj.PSObject.Properties.Name -contains "RepoDigests" -and $null -ne $ImageInspectObj.RepoDigests) {
        $repoDigests = @($ImageInspectObj.RepoDigests)
    } elseif ($InspectObj.PSObject.Properties.Name -contains "RepoDigests" -and $null -ne $InspectObj.RepoDigests) {
        $repoDigests = @($InspectObj.RepoDigests)
    }

    if ($ApprovedImageDigests.Count -gt 0) {
        if ($repoDigests.Count -eq 0) {
            return @{ Ok = $false; Reason = "Image RepoDigests metadata is missing; immutable digest cannot be verified." }
        }
        $normApproved = @($ApprovedImageDigests | ForEach-Object { ([string]$_).Trim().ToLowerInvariant() })
        foreach ($rd in $repoDigests) {
            $rdNorm = ([string]$rd).Trim().ToLowerInvariant()
            if ($rdNorm -notmatch '^mcr\.microsoft\.com/mssql/server@(sha256:[0-9a-f]{64})$') { continue }
            $dig = $Matches[1]
            if (($normApproved -contains $rdNorm) -or ($normApproved -contains $dig)) {
                $matchedDigest = $rdNorm
                break
            }
        }
        if ([string]::IsNullOrWhiteSpace($matchedDigest)) {
            return @{ Ok = $false; Reason = "Image RepoDigests do not match any approved immutable digest for mcr.microsoft.com/mssql/server." }
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($ExpectedArchitecture) -and $null -ne $ImageInspectObj -and $ImageInspectObj.PSObject.Properties.Name -contains "Architecture") {
        $obsArch = ([string]$ImageInspectObj.Architecture).Trim()
        if (-not [string]::Equals($obsArch, $ExpectedArchitecture.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Reason = "Image architecture '$obsArch' does not match expected '$ExpectedArchitecture'." }
        }
    }

    if ($ExpectedHostPort -gt 0) {
        $portsProp = $null
        if ($InspectObj.PSObject.Properties.Name -contains "NetworkSettings" -and $null -ne $InspectObj.NetworkSettings -and $InspectObj.NetworkSettings.PSObject.Properties.Name -contains "Ports") {
            $portsProp = $InspectObj.NetworkSettings.Ports
        }
        if ($null -eq $portsProp -or -not ($portsProp.PSObject.Properties.Name -contains "1433/tcp") -or $null -eq $portsProp."1433/tcp") {
            return @{ Ok = $false; Reason = "Container port 1433/tcp is not mapped." }
        }
        $boundMatch = @($portsProp."1433/tcp" | Where-Object { ([string]$_.HostPort).Trim() -eq "$ExpectedHostPort" })
        if ($boundMatch.Count -eq 0) {
            return @{ Ok = $false; Reason = "Container port 1433/tcp is not bound to expected host port $ExpectedHostPort." }
        }
    }

    return @{ Ok = $true; ContainerId = $id; Image = $img; Hostname = $cHost; MatchedRepoDigest = $matchedDigest }
}

function Test-SqlServer2022Version {
    param([string]$ProductVersion)
    if ([string]::IsNullOrWhiteSpace($ProductVersion)) { return @{ Ok = $false; Reason = "ProductVersion is empty." } }
    $parts = $ProductVersion.Trim().Split('.')
    if ($parts.Count -lt 1 -or ($parts[0] -notmatch '^\d+$') -or ([int]$parts[0] -ne 16)) {
        return @{ Ok = $false; Reason = "Expected SQL Server 2022 (major version 16), observed '$ProductVersion'." }
    }
    return @{ Ok = $true; MajorVersion = 16; ProductVersion = $ProductVersion.Trim() }
}

# --- F-16: Evidence Journal & Atomic Non-Overwriting Publication ---
function Write-JournalEvent {
    param(
        [Parameter(Mandatory = $true)][string]$JournalPath,
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][string]$ResourceType,
        [Parameter(Mandatory = $true)][string]$ResourceId,
        [Parameter(Mandatory = $true)][string]$PreviousState,
        [Parameter(Mandatory = $true)][string]$NewState,
        [Parameter(Mandatory = $true)][string]$Operation,
        [Parameter(Mandatory = $true)][string]$Result,
        [hashtable]$Details = @{}
    )
    $parent = Split-Path -Parent $JournalPath
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
    $evt = [ordered]@{
        runId         = $RunId
        eventId       = [Guid]::NewGuid().ToString("N")
        timestampUtc  = [DateTimeOffset]::UtcNow.ToString("o")
        resourceType  = $ResourceType
        resourceId    = $ResourceId
        previousState = $PreviousState
        newState      = $NewState
        operation     = $Operation
        result        = $Result
        details       = $Details
    }
    $line = ($evt | ConvertTo-Json -Compress -Depth 8) + [Environment]::NewLine
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($line)
    $fs = [System.IO.File]::Open($JournalPath, [System.IO.FileMode]::Append, [System.IO.FileAccess]::Write, [System.IO.FileShare]::Read)
    try {
        $fs.Write($bytes, 0, $bytes.Length)
        $fs.Flush($true)
    } finally {
        $fs.Dispose()
    }
    return $evt
}

function Publish-EvidenceAtomicNoOverwrite {
    param(
        [Parameter(Mandatory = $true)][string]$DestinationPath,
        [Parameter(Mandatory = $true)]$EvidenceObject,
        [Parameter(Mandatory = $true)][string]$RunId,
        [switch]$AllowSameRunReplace
    )
    $parent = Split-Path -Parent $DestinationPath
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }

    $tmp = "$DestinationPath.tmp.$RunId.$([Guid]::NewGuid().ToString('N').Substring(0,8))"
    $json = $EvidenceObject | ConvertTo-Json -Depth 12
    [void]($json | ConvertFrom-Json)
    [System.IO.File]::WriteAllText($tmp, $json, [System.Text.Encoding]::UTF8)

    if (Test-Path -LiteralPath $DestinationPath) {
        if (-not $AllowSameRunReplace) {
            return @{ Ok = $false; TempPath = $tmp; Reason = "Evidence destination '$DestinationPath' already exists; refusing to overwrite." }
        }
        try {
            $existing = Get-Content -LiteralPath $DestinationPath -Raw | ConvertFrom-Json
            if ([string]$existing.runId -ne $RunId) {
                return @{ Ok = $false; TempPath = $tmp; Reason = "Existing evidence file belongs to a different RunId; refusing to overwrite." }
            }
        } catch {
            return @{ Ok = $false; TempPath = $tmp; Reason = "Existing evidence file is unreadable/invalid; refusing to overwrite." }
        }
        # Only same-run atomic replacement is permitted; temp file preserved on failure.
        $backup = "$DestinationPath.prev.$RunId"
        if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction Stop }
        [System.IO.File]::Move($DestinationPath, $backup)
        try {
            [System.IO.File]::Move($tmp, $DestinationPath)
            Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue
        } catch {
            if (-not (Test-Path -LiteralPath $DestinationPath) -and (Test-Path -LiteralPath $backup)) {
                [System.IO.File]::Move($backup, $DestinationPath)
            }
            return @{ Ok = $false; TempPath = $tmp; Reason = "Atomic same-run replacement failed: $($_.Exception.Message)" }
        }
        return @{ Ok = $true; Path = $DestinationPath; ReplacedSameRun = $true }
    }

    [System.IO.File]::Move($tmp, $DestinationPath)
    return @{ Ok = $true; Path = $DestinationPath; ReplacedSameRun = $false }
}
