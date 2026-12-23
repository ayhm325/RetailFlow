<#
.SYNOPSIS
    Shared SQL Server Restore Safety, Ownership, Capacity, Docker & Evidence Library
    (M0.3 Independent Review Remediation — Windows PowerShell 5.1 / .NET Framework 4.8 compatible).
    Single authoritative source for security-critical helpers reused by both
    Invoke-SqlRestoreDrill.ps1 and Test-SqlRestoreDrillIntegration.ps1.
#>
Set-StrictMode -Version Latest

# --- F-03: Authoritative Environment & Identifier Validation ---
function Test-SafeSqlIdentifier {
    param([string]$Name)
    return (-not [string]::IsNullOrWhiteSpace($Name)) -and ($Name -match '^[A-Za-z][A-Za-z0-9_]{0,127}$')
}

function ConvertTo-SqlQuotedIdentifier {
    param([Parameter(Mandatory = $true)][string]$Name)
    if ([string]::IsNullOrWhiteSpace($Name) -or $Name.Length -gt 128) {
        return @{ Ok = $false; Reason = "SQL identifier is empty or exceeds 128 characters." }
    }
    if (-not (Test-SafeSqlIdentifier $Name)) {
        return @{ Ok = $false; Reason = "SQL identifier '$Name' contains disallowed characters." }
    }
    return @{ Ok = $true; Quoted = "[" + $Name.Replace("]", "]]") + "]" }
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

function Get-FileSha256Hex {
    param([Parameter(Mandatory = $true)][string]$FilePath)
    if (-not (Test-Path -LiteralPath $FilePath -PathType Leaf)) {
        return @{ Ok = $false; Reason = "File '$FilePath' does not exist." }
    }
    $h = (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash.ToLowerInvariant()
    return @{ Ok = $true; Sha256 = $h }
}

function Get-StringSha256Hex {
    param([Parameter(Mandatory = $true)][string]$Text)
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hashBytes = $sha.ComputeHash($bytes)
        return [System.BitConverter]::ToString($hashBytes).Replace("-", "").ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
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

# --- F-05 / F-17: SQL Server Backup Encryption Classification ---
# Per Microsoft Learn (backup-encryption): SQL Server supports BOTH CERTIFICATE and ASYMMETRIC KEY.
# This validator distinguishes:
#   - Unencrypted
#   - Encrypted (EncryptorType = CERTIFICATE — automated by this validator)
#   - EncryptedAsymmetricKey (valid SQL Server encryptor, not yet automated by certificate-only validator)
#   - UnsupportedEncryptor (genuinely invalid/unrecognized encryptor type)
#   - Unknown (incomplete/malformed encryption metadata)
function Get-BackupEncryptionState {
    param([Parameter(Mandatory = $true)][hashtable]$Header)
    $alg = ([string]$Header.KeyAlgorithm).Trim()
    $encType = ([string]$Header.EncryptorType).Trim()
    $thumbHex = Normalize-ThumbprintHex ([string]$Header.EncryptorThumbprint)

    $algNone = ([string]::IsNullOrWhiteSpace($alg) -or $alg.Equals("NO_ENCRYPTION", [System.StringComparison]::OrdinalIgnoreCase) -or $alg.Equals("NONE", [System.StringComparison]::OrdinalIgnoreCase))
    $typeNone = ([string]::IsNullOrWhiteSpace($encType) -or $encType.Equals("NONE", [System.StringComparison]::OrdinalIgnoreCase))

    if ($algNone -and $typeNone -and [string]::IsNullOrWhiteSpace($thumbHex)) {
        return @{ State = "Unencrypted"; Ok = $true; SqlServerSupported = $true }
    }
    $knownAlgorithms = @("AES_128", "AES_192", "AES_256", "TRIPLE_DES_3KEY")
    $algUpper = $alg.ToUpperInvariant()
    $encUpper = $encType.ToUpperInvariant()

    if ($encUpper -eq "CERTIFICATE") {
        if (($knownAlgorithms -contains $algUpper) -and ($thumbHex -match '^[0-9A-F]{40}$')) {
            return @{ State = "Encrypted"; Algorithm = $algUpper; EncryptorType = "CERTIFICATE"; ThumbprintHex = $thumbHex; Ok = $true; SqlServerSupported = $true }
        }
        return @{ State = "Unknown"; Ok = $false; SqlServerSupported = $true; Reason = "Incomplete or malformed CERTIFICATE encryption metadata (KeyAlgorithm='$alg', ThumbprintLen=$($thumbHex.Length))." }
    }
    if ($encUpper -eq "ASYMMETRIC KEY") {
        if ($Header.ContainsKey("IsEkmProviderBacked") -and $Header.IsEkmProviderBacked -eq $true -and ($knownAlgorithms -contains $algUpper) -and ($thumbHex -match '^[0-9A-F]{40}$')) {
            return @{ State = "EncryptedEkmAsymmetricKey"; Algorithm = $algUpper; EncryptorType = "EKM_ASYMMETRIC_KEY"; ThumbprintHex = $thumbHex; Ok = $false; SqlServerSupported = $true; Reason = "EKM_ASYMMETRIC_KEY is a valid SQL Server backup encryptor, but automated restore validation in this harness currently supports CERTIFICATE only." }
        }
        return @{ State = "UnsupportedNonEkmAsymmetricKey"; Ok = $false; SqlServerSupported = $false; Reason = "SQL Server Backup Encryption supports asymmetric keys only when backed by an Extensible Key Management (EKM) provider." }
    }
    if (-not $typeNone) {
        return @{ State = "UnsupportedEncryptor"; Ok = $false; SqlServerSupported = $false; Reason = "EncryptorType '$encType' is not a supported SQL Server backup encryptor (expected CERTIFICATE or EKM_ASYMMETRIC_KEY)." }
    }
    return @{ State = "Unknown"; Ok = $false; SqlServerSupported = $false; Reason = "Ambiguous, unsupported, or incomplete encryption metadata (KeyAlgorithm='$alg', EncryptorType='$encType')." }
}

function Test-EncryptorTypeContract {
    param([string]$EncryptorType)
    if ([string]::IsNullOrWhiteSpace($EncryptorType)) {
        return @{ Ok = $false; Reason = "EncryptorType is empty." }
    }
    $norm = $EncryptorType.Trim().ToUpperInvariant()
    if ($norm -in @("CERTIFICATE", "EKM_ASYMMETRIC_KEY")) {
        return @{ Ok = $true; EncryptorType = $norm; AutomatedByCertificateValidator = ($norm -eq "CERTIFICATE") }
    }
    if ($norm -eq "ASYMMETRIC KEY") {
        return @{ Ok = $false; Reason = "Non-EKM ASYMMETRIC KEY is not supported for SQL Server Backup Encryption; use EKM_ASYMMETRIC_KEY with an approved EKM provider." }
    }
    return @{ Ok = $false; Reason = "Unsupported or invalid EncryptorType '$EncryptorType'." }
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

function Test-CertificatePolicyMatch {
    param(
        [Parameter(Mandatory = $true)][string]$PolicyCertName,
        [Parameter(Mandatory = $true)][string]$RequestedCertName,
        [string]$ExpectedThumbprint = "",
        [string]$ObservedThumbprint = ""
    )
    if (-not (Test-SafeSqlIdentifier $PolicyCertName)) {
        return @{ Ok = $false; Reason = "Policy approvedEncryptionCertName '$PolicyCertName' is not a safe SQL identifier." }
    }
    if (-not [string]::Equals($PolicyCertName.Trim(), $RequestedCertName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Requested EncryptionCertName '$RequestedCertName' does not match policy approvedEncryptionCertName '$PolicyCertName'." }
    }
    if ([string]::IsNullOrWhiteSpace($ExpectedThumbprint) -or [string]::IsNullOrWhiteSpace($ObservedThumbprint)) {
        return @{ Ok = $false; Reason = "Both ExpectedThumbprint (policy) and ObservedThumbprint (SQL Server metadata) are mandatory for certificate verification." }
    }
    return (Test-CertificateThumbprintMatch -BackupHeaderThumbprint $ExpectedThumbprint -InstalledCertThumbprint $ObservedThumbprint)
}

# --- F-06 / F-18: Shared TLS & Control Database Preflight ---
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
    $encKeys = New-Object System.Collections.Generic.List[string]
    foreach ($part in ($ConnectionString -split ';')) {
        $idx = $part.IndexOf('=')
        if ($idx -le 0) { continue }
        $k = $part.Substring(0, $idx).Trim().ToLowerInvariant()
        $v = $part.Substring($idx + 1).Trim().Trim('"').Trim("'")
        if ($k -in @("database", "initial catalog")) { $dbKeys.Add($v) }
        if ($k -eq "encrypt") { $encKeys.Add($v.ToLowerInvariant()) }
    }
    if ($dbKeys.Count -gt 1 -and (@($dbKeys | Select-Object -Unique).Count -gt 1)) {
        return @{ Ok = $false; Reason = "Conflicting Database / Initial Catalog aliases in connection string." }
    }
    if ($encKeys.Count -gt 1 -and (@($encKeys | Select-Object -Unique).Count -gt 1)) {
        return @{ Ok = $false; Reason = "Conflicting Encrypt options in connection string." }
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

# --- F-10: Authoritative Scenario State Machine & Final-Status Resolver ---
$script:ValidScenarioStates = @("NOT_RUN", "RUNNING", "PASS", "FAILED", "BLOCKED", "SKIPPED")
$script:TerminalScenarioStates = @("PASS", "FAILED", "BLOCKED", "SKIPPED")
$script:AllowedScenarioTransitions = @{
    "NOT_RUN" = @("RUNNING", "BLOCKED", "SKIPPED")
    "RUNNING" = @("PASS", "FAILED", "BLOCKED", "SKIPPED")
    "PASS"    = @()
    "FAILED"  = @()
    "BLOCKED" = @()
    "SKIPPED" = @()
}

$script:RequiredM03ScenarioIds = @(
    "PREFLIGHT_TLS_TARGET",
    "SRC_DB_CREATE_OWNERSHIP",
    "BACKUP_FULL_CREATE",
    "E1_FULL_RESTORE",
    "BACKUP_DIFF_CREATE",
    "E2_FULL_DIFF_RESTORE",
    "BACKUP_LOG_CREATE",
    "E3_FULL_DIFF_LOG_RESTORE",
    "E4A_MULTISET_AMBIGUOUS",
    "E4B_MULTISET_FILE2_RESTORE",
    "F8_COLLISION_SENTINEL",
    "BACKUP_ENC_CREATE",
    "E5_ENCRYPTED_RESTORE",
    "ENC_NEG_MISSING_CERT",
    "ENC_NEG_NO_PRIVATE_KEY",
    "ENC_NEG_WRONG_THUMBPRINT",
    "ENC_NEG_UNSUPP_ENCRYPTOR",
    "DBCC_CHECKDB_ALL_RESTORES",
    "FILE_COLLISION_SAFETY",
    "CLEANUP_DATABASES",
    "CLEANUP_BACKUP_FILES",
    "EVIDENCE_FINAL_VERIFY"
)

function New-M03ScenarioRegistry {
    $defs = @(
        @{ id = "PREFLIGHT_TLS_TARGET";       name = "Target and TLS preflight";                owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "SRC_DB_CREATE_OWNERSHIP";    name = "Source DB creation and ownership";        owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "BACKUP_FULL_CREATE";         name = "FULL backup creation";                    owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E1_FULL_RESTORE";            name = "FULL restore";                            owner = "RestoreDrill"; required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "BACKUP_DIFF_CREATE";         name = "Differential backup creation";            owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E2_FULL_DIFF_RESTORE";       name = "FULL + DIFF restore";                     owner = "RestoreDrill"; required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "BACKUP_LOG_CREATE";          name = "LOG backup creation";                     owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E3_FULL_DIFF_LOG_RESTORE";   name = "FULL + DIFF + LOG restore";               owner = "RestoreDrill"; required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E4A_MULTISET_AMBIGUOUS";     name = "Ambiguous multi-set rejection";           owner = "RestoreDrill"; required = $true; expectedExit = 13; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "E4B_MULTISET_FILE2_RESTORE"; name = "Explicit FILE position restore";          owner = "RestoreDrill"; required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "F8_COLLISION_SENTINEL";      name = "Database collision sentinel";             owner = "RestoreDrill"; required = $true; expectedExit = 14; expectedResult = "EXPECTED_REJECTION_SENTINEL_PRESERVED" },
        @{ id = "BACKUP_ENC_CREATE";          name = "Encrypted backup creation";               owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "E5_ENCRYPTED_RESTORE";       name = "Encrypted restore";                       owner = "RestoreDrill"; required = $true; expectedExit = 0;  expectedResult = "PASS" },
        @{ id = "ENC_NEG_MISSING_CERT";       name = "Missing certificate negative test";       owner = "RestoreDrill"; required = $true; expectedExit = 15; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "ENC_NEG_NO_PRIVATE_KEY";     name = "Missing private key negative test";       owner = "RestoreDrill"; required = $true; expectedExit = 15; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "ENC_NEG_WRONG_THUMBPRINT";   name = "Wrong certificate thumbprint negative";   owner = "RestoreDrill"; required = $true; expectedExit = 15; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "ENC_NEG_UNSUPP_ENCRYPTOR";   name = "Unsupported encryptor negative test";     owner = "SafetyLib";    required = $true; expectedExit = 13; expectedResult = "EXPECTED_REJECTION" },
        @{ id = "DBCC_CHECKDB_ALL_RESTORES";  name = "DBCC CHECKDB for successful restores";    owner = "RestoreDrill"; required = $true; expectedExit = 0;  expectedResult = "ZERO_ERROR_EVIDENCE" },
        @{ id = "FILE_COLLISION_SAFETY";      name = "File collision safety";                   owner = "RestoreDrill"; required = $true; expectedExit = 14; expectedResult = "EXPECTED_REJECTION_FILE_PRESERVED" },
        @{ id = "CLEANUP_DATABASES";          name = "Database cleanup";                        owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "ALL_OWNED_CLEANED" },
        @{ id = "CLEANUP_BACKUP_FILES";       name = "Backup file cleanup";                     owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "ALL_OWNED_CLEANED" },
        @{ id = "EVIDENCE_FINAL_VERIFY";      name = "Final evidence verification";             owner = "Harness";      required = $true; expectedExit = 0;  expectedResult = "PASS" }
    )
    $seen = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    $list = New-Object System.Collections.Generic.List[hashtable]
    foreach ($d in $defs) {
        if (-not $seen.Add($d.id)) { throw "Duplicate scenario ID '$($d.id)' in registry definition." }
        $list.Add([ordered]@{
            id             = $d.id
            name           = $d.name
            executionOwner = $d.owner
            required       = [bool]$d.required
            expectedExit   = [int]$d.expectedExit
            expectedResult = $d.expectedResult
            actualResult   = ""
            startedUtc     = ""
            completedUtc   = ""
            attemptCount   = 0
            evidenceFile   = ""
            actualExit     = $null
            resourceRefs   = @()
            cleanupStatus  = "NOT_APPLICABLE"
            initialState   = "NOT_RUN"
            status         = "NOT_RUN"
            reason         = ""
        })
    }
    return $list
}

function Update-M03ScenarioState {
    param(
        [Parameter(Mandatory = $true)]$Registry,
        [Parameter(Mandatory = $true)][string]$ScenarioId,
        [Parameter(Mandatory = $true)][ValidateSet("NOT_RUN", "RUNNING", "PASS", "FAILED", "BLOCKED", "SKIPPED")][string]$Status,
        [string]$ActualResult = "",
        $ActualExit = $null,
        [string]$EvidenceFile = "",
        [string[]]$ResourceRefs = @(),
        [string]$CleanupStatus = "",
        [string]$Reason = ""
    )
    $matches = @($Registry | Where-Object { $_.id -eq $ScenarioId })
    if ($matches.Count -ne 1) { throw "Scenario ID '$ScenarioId' missing or duplicated in registry (found $($matches.Count))." }
    $entry = $matches[0]
    $prev = [string]$entry.status
    if ($prev -eq $Status) { return $entry }

    $allowed = $script:AllowedScenarioTransitions[$prev]
    if ($null -eq $allowed -or $allowed -notcontains $Status) {
        throw "Invalid scenario state transition for '$ScenarioId': '$prev' -> '$Status'."
    }
    $now = [DateTimeOffset]::UtcNow.ToString("o")
    if ($Status -eq "RUNNING") {
        $entry.attemptCount = [int]$entry.attemptCount + 1
        if ([string]::IsNullOrWhiteSpace($entry.startedUtc)) { $entry.startedUtc = $now }
    }
    if ($script:TerminalScenarioStates -contains $Status) {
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
        [bool]$MutationsStarted = $false,
        [bool]$PreflightOnly = $false,
        [bool]$EvidenceValidationPassed = $false,
        [bool]$SqlIntegrationExecuted = $false,
        [bool]$CompletionReceiptVerified = $false,
        [bool]$RequireDockerIdentity = $false,
        [bool]$DockerIdentityVerified = $false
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

    if ($DockerUnavailable -and -not $MutationsStarted -and $UnexpectedFailures -eq 0 -and $CleanupFailures -eq 0 -and $realOrphans.Count -eq 0) {
        $reasons.Add("Docker daemon/environment unavailable before any mutation began.")
        return @{ FinalStatus = "BLOCKED"; Reasons = @($reasons) }
    }

    if (-not $PreflightPassed) { $reasons.Add("Preflight did not pass.") }
    if (-not $SqlIntegrationExecuted) { $reasons.Add("Real SQL integration execution flag is false.") }
    if ($RequireDockerIdentity -and -not $DockerIdentityVerified) { $reasons.Add("Docker container identity verification did not succeed.") }
    if (-not $EvidenceValidationPassed) { $reasons.Add("Final evidence validation did not pass.") }
    if (-not $CompletionReceiptVerified) { $reasons.Add("Immutable completion receipt was not published and verified.") }

    if ($null -eq $Scenarios -or $Scenarios.Count -eq 0) {
        $reasons.Add("No scenarios executed or registered.")
        return @{ FinalStatus = "FAILED"; Reasons = @($reasons) }
    }

    # Verify duplicate & missing required scenario IDs
    $seenIds = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    foreach ($s in $Scenarios) {
        if (-not $seenIds.Add([string]$s.id)) { $reasons.Add("Duplicate scenario ID '$($s.id)' detected.") }
        if ($script:ValidScenarioStates -notcontains [string]$s.status) {
            $reasons.Add("Scenario '$($s.id)' has undefined state '$($s.status)'.")
        }
    }
    foreach ($reqId in $script:RequiredM03ScenarioIds) {
        if (-not $seenIds.Contains($reqId)) {
            $reasons.Add("Required scenario '$reqId' is missing from registry.")
        }
    }

    $anyFailed = $false
    $anyBlocked = $false
    $required = @($Scenarios | Where-Object { $_.required -eq $true })
    foreach ($s in $required) {
        switch ([string]$s.status) {
            "PASS"    { }
            "FAILED"  { $anyFailed = $true; $reasons.Add("Required scenario '$($s.id)' FAILED.") }
            "SKIPPED" { $anyFailed = $true; $reasons.Add("Mandatory scenario '$($s.id)' was SKIPPED.") }
            "RUNNING" { $anyFailed = $true; $reasons.Add("Required scenario '$($s.id)' remained RUNNING.") }
            "NOT_RUN" { $anyFailed = $true; $reasons.Add("Required scenario '$($s.id)' was NOT_RUN.") }
            "BLOCKED" { $anyBlocked = $true; $reasons.Add("Required scenario '$($s.id)' is BLOCKED.") }
            default   { $anyFailed = $true; $reasons.Add("Required scenario '$($s.id)' has invalid status '$($s.status)'.") }
        }
    }

    if ($reasons.Count -eq 0) {
        return @{ FinalStatus = "COMPLETED"; Reasons = @() }
    }
    if (-not $anyFailed -and $anyBlocked -and -not $MutationsStarted -and $UnexpectedFailures -eq 0 -and $CleanupFailures -eq 0 -and $realOrphans.Count -eq 0) {
        return @{ FinalStatus = "BLOCKED"; Reasons = @($reasons) }
    }
    return @{ FinalStatus = "FAILED"; Reasons = @($reasons) }
}

# --- F-11: Extended-Property Ownership Lifecycle & Reconciliation ---
function Test-SourceOwnershipMarkerAbsent {
    param([Parameter(Mandatory = $true)][hashtable]$ObservedProperties)
    $expectedKeys = @("RetailFlow.M0.RunId", "RetailFlow.M0.ResourceRole", "RetailFlow.M0.RepositorySha", "RetailFlow.M0.CreatedUtc", "RetailFlow.M0.RestoreCreatedUtc")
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
    $rcUtc = if ($ObservedProperties.ContainsKey("RestoreCreatedUtc")) { [string]$ObservedProperties.RestoreCreatedUtc } else { "" }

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
    if (-not [string]::IsNullOrWhiteSpace($rcUtc)) {
        return @{ Ok = $false; Reason = "Restored database unexpectedly already contains RestoreCreatedUtc='$rcUtc'." }
    }
    return @{ Ok = $true; ProvenanceCreatedUtc = $cUtc }
}

# --- F-12: Strict Ownership-Verified Database Cleanup Gate ---
function Test-DatabaseOwnershipForCleanup {
    param(
        [Parameter(Mandatory = $true)][string]$DatabaseName,
        [Parameter(Mandatory = $true)][string]$AllowedPrefix,
        [Parameter(Mandatory = $true)][string]$ExpectedRunId,
        [Parameter(Mandatory = $true)][string]$ExpectedRole,
        [Parameter(Mandatory = $true)][string]$ExpectedRepositorySha,
        [Parameter(Mandatory = $true)][string]$ExpectedDatabaseName,
        [Parameter(Mandatory = $true)][string]$ExpectedTargetServer,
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
    if (-not [string]::Equals($DatabaseName, $ExpectedDatabaseName, [System.StringComparison]::OrdinalIgnoreCase)) {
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
    if ([string]::IsNullOrWhiteSpace($ObservedRepositorySha) -or -not [string]::Equals($ObservedRepositorySha, $ExpectedRepositorySha, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Database ownership marker RepositorySha '$ObservedRepositorySha' does not match expected '$ExpectedRepositorySha'." }
    }
    if (-not (Test-ValidIso8601UtcTimestamp $ObservedCreatedUtc)) {
        return @{ Ok = $false; Reason = "Database ownership marker CreatedUtc '$ObservedCreatedUtc' is missing or malformed." }
    }
    if ([string]::IsNullOrWhiteSpace($ObservedTargetServer) -or -not [string]::Equals($ObservedTargetServer, $ExpectedTargetServer, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Target SQL Server identity '$ObservedTargetServer' does not match approved '$ExpectedTargetServer'." }
    }
    return @{ Ok = $true }
}

# --- F-12: Database Resource Manifest State Machine (Strict Transition Graph) ---
$script:AllowedDbTransitions = @{
    "Planned"                   = @("CreationStarted", "CreationFailed", "PreservedForInvestigation")
    "CreationStarted"           = @("Created", "CreationFailed", "RestoreFailed", "OwnershipUnknown", "PreservedForInvestigation")
    "Created"                   = @("OwnershipVerified", "OwnershipUnknown", "RestoreFailed", "PreservedForInvestigation")
    "OwnershipVerified"         = @("CleanupStarted", "PreservedForInvestigation")
    "CleanupStarted"            = @("Cleaned", "CleanupFailed", "PreservedForInvestigation")
    "Cleaned"                   = @()
    "CreationFailed"            = @("PreservedForInvestigation")
    "OwnershipUnknown"          = @("PreservedForInvestigation")
    "RestoreFailed"             = @("PreservedForInvestigation")
    "CleanupFailed"             = @("PreservedForInvestigation")
    "PreservedForInvestigation" = @()
}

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
        runId                 = $RunId
        databaseName          = $DatabaseName
        resourceRole          = $ResourceRole
        expectedPrefix        = $ExpectedPrefix
        repositorySha         = $RepositorySha
        createdUtc            = ""
        restoreCreatedUtc     = ""
        resourceState         = "Planned"
        creationOperation     = $CreationOperation
        ownershipMarkerStatus = "NOT_SET"
        ownershipVerifiedUtc  = ""
        cleanupAttemptUtc     = ""
        cleanupStatus         = "NOT_ATTEMPTED"
        cleanupError          = ""
        targetServerIdentity  = $TargetServerIdentity
        isSentinel            = $IsSentinel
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
    if ($prev -eq $NewState) { return @{ PreviousState = $prev; NewState = $NewState; Entry = $Entry } }
    $allowed = $script:AllowedDbTransitions[$prev]
    if ($null -eq $allowed -or $allowed -notcontains $NewState) {
        throw "Invalid DB state transition for '$($Entry.databaseName)': '$prev' -> '$NewState'."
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

# --- F-13: Backup Path Safety (Parent-Chain Reparse Check) & File Lifecycle ---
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
        if (-not $ApprovedRoot.StartsWith("/") -or -not $CandidatePath.StartsWith("/")) {
            return @{ Ok = $false; Reason = "Linux paths must be absolute (start with '/')." }
        }
        $normRoot = $ApprovedRoot.Replace('\', '/').TrimEnd('/') + "/"
        $normCand = $CandidatePath.Replace('\', '/')
        if (-not $normCand.StartsWith($normRoot, [System.StringComparison]::Ordinal)) {
            return @{ Ok = $false; Reason = "Linux path '$normCand' escapes approved root '$normRoot'." }
        }
        return @{ Ok = $true; CanonicalPath = $normCand }
    }
    # Windows PS 5.1 / .NET Framework 4.8 safe parent-chain reparse-point check
    if ($CandidatePath.StartsWith("\\?\") -or $CandidatePath.StartsWith("\\.\")) {
        return @{ Ok = $false; Reason = "Device/extended-length path prefix rejected in '$CandidatePath'." }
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
    # Walk EVERY existing component from fullCand up to fullRoot to detect symlinks/junctions/reparse points
    $cur = $fullCand.TrimEnd('\', '/')
    $rootCmp = $fullRoot.TrimEnd('\', '/')
    while (-not [string]::IsNullOrWhiteSpace($cur)) {
        if (Test-Path -LiteralPath $cur) {
            $item = Get-Item -LiteralPath $cur -Force
            if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
                return @{ Ok = $false; Reason = "Path component '$cur' is a symlink/junction/reparse point and is rejected." }
            }
        }
        if ([string]::Equals($cur, $rootCmp, [System.StringComparison]::OrdinalIgnoreCase)) { break }
        $parent = Split-Path -Parent $cur
        if ([string]::IsNullOrWhiteSpace($parent) -or $parent -eq $cur) { break }
        $cur = $parent.TrimEnd('\', '/')
    }
    return @{ Ok = $true; CanonicalPath = $fullCand }
}

$script:AllowedFileTransitions = @{
    "Planned"                   = @("CreationStarted", "CreationFailed", "PreservedForInvestigation")
    "CreationStarted"           = @("Created", "Verified", "Partial", "CreationFailed", "OwnershipUnknown", "PreservedForInvestigation")
    "Created"                   = @("Verified", "OwnershipUnknown", "Partial", "PreservedForInvestigation")
    "Verified"                  = @("CleanupStarted", "PreservedForInvestigation")
    "CleanupStarted"            = @("Cleaned", "CleanupFailed", "PreservedForInvestigation")
    "Cleaned"                   = @()
    "CreationFailed"            = @("PreservedForInvestigation")
    "Partial"                   = @("PreservedForInvestigation")
    "OwnershipUnknown"          = @("PreservedForInvestigation")
    "CleanupFailed"             = @("PreservedForInvestigation")
    "PreservedForInvestigation" = @()
}

function New-BackupFileResourceEntry {
    param(
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][string]$RelativePath,
        [Parameter(Mandatory = $true)][string]$CanonicalPath,
        [Parameter(Mandatory = $true)][string]$FileRole,
        [Parameter(Mandatory = $true)][string]$ExpectedSqlOperation,
        [string]$TargetIdentity = ""
    )
    return [ordered]@{
        runId                = $RunId
        relativePath         = $RelativePath
        canonicalPath        = $CanonicalPath
        fileRole             = $FileRole
        expectedSqlOperation = $ExpectedSqlOperation
        targetIdentity       = $TargetIdentity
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
    if ($prev -eq $NewState) { return @{ PreviousState = $prev; NewState = $NewState; Entry = $Entry } }
    $allowed = $script:AllowedFileTransitions[$prev]
    if ($null -eq $allowed -or $allowed -notcontains $NewState) {
        throw "Invalid file state transition for '$($Entry.relativePath)': '$prev' -> '$NewState'."
    }
    $Entry.resourceState = $NewState
    if ($NewState -in @("Created", "Verified", "Partial") -and [string]::IsNullOrWhiteSpace($Entry.createdUtc)) {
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

# --- F-14: Physical Volume Capacity Aggregation (Device/Volume Identity, NOT Mount Point String) ---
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
        }
        elseif ([long]$volumes[$volId].availableBytes -ne [long]$vInfo.AvailableBytes) {
            return @{ Ok = $false; Reason = "Conflicting availableBytes reported for physical volume '$volId'." }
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
    # Backing device identity is Filesystem ($tokens[0]); never combine with MountPoint so two mounts on one device aggregate!
    return @{ Ok = $true; Filesystem = $tokens[0]; DeviceId = $tokens[0]; AvailableBytes = $avail; MountPoint = $tokens[5] }
}

# --- F-15: Mandatory External Policy Validation, Docker Context & Container Binding ---
function Test-DisposableIntegrationPolicy {
    param([Parameter(Mandatory = $true)]$TargetEntry)
    $requiredStrings = @(
        "serverName", "machineName", "instanceName", "environment", "allowedPurpose",
        "allowedDestinationDbPrefix", "approvedDockerContext", "approvedDockerEndpointClass",
        "approvedImageRepository", "expectedArchitecture", "expectedOs",
        "expectedTlsMode", "containerIdentityMode", "expectedEncryptorType",
        "expectedEncryptionAlgorithm", "sqlDatabaseIsolation", "approvedStorageMountPolicy"
    )
    foreach ($field in $requiredStrings) {
        if (-not ($TargetEntry.PSObject.Properties.Name -contains $field) -or [string]::IsNullOrWhiteSpace([string]$TargetEntry.$field)) {
            return @{ Ok = $false; Reason = "Policy target entry missing mandatory field '$field'." }
        }
    }
    if (-not ($TargetEntry.PSObject.Properties.Name -contains "expectedSqlMajorVersion") -or [int]$TargetEntry.expectedSqlMajorVersion -ne 16) {
        return @{ Ok = $false; Reason = "Policy expectedSqlMajorVersion must be 16 (SQL Server 2022)." }
    }
    if (-not ($TargetEntry.PSObject.Properties.Name -contains "approvedImageDigests") -or $null -eq $TargetEntry.approvedImageDigests -or @($TargetEntry.approvedImageDigests).Count -eq 0) {
        return @{ Ok = $false; Reason = "Policy target entry missing mandatory non-empty 'approvedImageDigests'." }
    }
    foreach ($d in @($TargetEntry.approvedImageDigests)) {
        if (([string]$d).Trim() -notmatch '^(mcr\.microsoft\.com/mssql/server@)?sha256:[0-9a-fA-F]{64}$') {
            return @{ Ok = $false; Reason = "Policy approvedImageDigests entry '$d' is not a valid immutable SHA-256 digest." }
        }
    }
    if ([string]$TargetEntry.approvedImageRepository -ne "mcr.microsoft.com/mssql/server") {
        return @{ Ok = $false; Reason = "Policy approvedImageRepository must be 'mcr.microsoft.com/mssql/server'." }
    }
    if (-not ($TargetEntry.PSObject.Properties.Name -contains "expectedHostPort") -or [int]$TargetEntry.expectedHostPort -le 0) {
        return @{ Ok = $false; Reason = "Policy target entry missing mandatory positive 'expectedHostPort'." }
    }
    if ([string]$TargetEntry.approvedDockerEndpointClass -notin @("LocalNamedPipe", "LocalUnixSocket")) {
        return @{ Ok = $false; Reason = "Policy approvedDockerEndpointClass must be 'LocalNamedPipe' or 'LocalUnixSocket'." }
    }
    $cMode = [string]$TargetEntry.containerIdentityMode
    if ($cMode -notin @("PreProvisioned", "HarnessEnrolled")) {
        return @{ Ok = $false; Reason = "Policy containerIdentityMode must be 'PreProvisioned' or 'HarnessEnrolled'." }
    }
    if ($cMode -eq "PreProvisioned") {
        if (-not ($TargetEntry.PSObject.Properties.Name -contains "expectedContainerId") -or ([string]$TargetEntry.expectedContainerId).Trim() -notmatch '^[0-9a-fA-F]{64}$') {
            return @{ Ok = $false; Reason = "PreProvisioned container mode requires a valid 64-hex expectedContainerId." }
        }
    }
    $encChk = Test-EncryptorTypeContract -EncryptorType ([string]$TargetEntry.expectedEncryptorType)
    if (-not $encChk.Ok) { return $encChk }
    $allowedAlgs = @("AES_128", "AES_192", "AES_256", "TRIPLE_DES_3KEY")
    if ($allowedAlgs -notcontains ([string]$TargetEntry.expectedEncryptionAlgorithm).Trim().ToUpperInvariant()) {
        return @{ Ok = $false; Reason = "Policy expectedEncryptionAlgorithm '$($TargetEntry.expectedEncryptionAlgorithm)' is not in allowlist." }
    }
    if ($encChk.EncryptorType -eq "CERTIFICATE") {
        if (-not ($TargetEntry.PSObject.Properties.Name -contains "approvedEncryptionCertName") -or -not (Test-SafeSqlIdentifier ([string]$TargetEntry.approvedEncryptionCertName))) {
            return @{ Ok = $false; Reason = "CERTIFICATE mode requires a valid SQL identifier 'approvedEncryptionCertName'." }
        }
        if (-not ($TargetEntry.PSObject.Properties.Name -contains "expectedCertificateThumbprint") -or (Normalize-ThumbprintHex ([string]$TargetEntry.expectedCertificateThumbprint)) -notmatch '^[0-9A-F]{40}$') {
            return @{ Ok = $false; Reason = "CERTIFICATE mode requires a valid 40-hex 'expectedCertificateThumbprint'." }
        }
    }
    return @{ Ok = $true }
}

function Test-DockerContextLocal {
    param(
        [Parameter(Mandatory = $true)][string]$ContextName,
        [Parameter(Mandatory = $true)][string]$DockerEndpoint,
        [Parameter(Mandatory = $true)][string]$ApprovedContextName,
        [string]$DockerHostEnv = $env:DOCKER_HOST,
        [string]$DockerContextEnv = $env:DOCKER_CONTEXT
    )
    if (-not [string]::IsNullOrWhiteSpace($DockerHostEnv)) {
        return @{ Ok = $false; Reason = "DOCKER_HOST environment override is forbidden ('$DockerHostEnv')." }
    }
    if (-not [string]::IsNullOrWhiteSpace($DockerContextEnv) -and -not [string]::Equals($DockerContextEnv.Trim(), $ApprovedContextName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "DOCKER_CONTEXT override '$DockerContextEnv' does not match approved context '$ApprovedContextName'." }
    }
    if ([string]::IsNullOrWhiteSpace($ContextName) -or [string]::IsNullOrWhiteSpace($DockerEndpoint)) {
        return @{ Ok = $false; Reason = "Docker context name or endpoint is empty." }
    }
    if (-not [string]::Equals($ContextName.Trim(), $ApprovedContextName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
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
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][string[]]$ApprovedImageDigests,
        [Parameter(Mandatory = $true)]$ImageInspectObj,
        [int]$ExpectedHostPort = 0,
        [string]$ExpectedArchitecture = "",
        [string]$ExpectedOs = "linux",
        [string]$ExpectedContainerId = ""
    )
    if ($null -eq $InspectObj) { return @{ Ok = $false; Reason = "Docker inspect result is null." } }
    if ($null -eq $ImageInspectObj) { return @{ Ok = $false; Reason = "Docker image inspect result is null." } }
    if ($null -eq $ApprovedImageDigests -or $ApprovedImageDigests.Count -eq 0) {
        return @{ Ok = $false; Reason = "ApprovedImageDigests list is empty; immutable digest verification is mandatory." }
    }
    if (-not $InspectObj.State -or $InspectObj.State.Running -ne $true) {
        return @{ Ok = $false; Reason = "Docker container is not running." }
    }
    $id = ([string]$InspectObj.Id).Trim()
    if ($id -notmatch '^[0-9a-fA-F]{64}$') {
        return @{ Ok = $false; Reason = "Docker container ID is missing or not immutable 64-hex ID." }
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedContainerId) -and -not [string]::Equals($id, $ExpectedContainerId.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Container ID changed during run (expected '$ExpectedContainerId', observed '$id')." }
    }
    $img = ([string]$InspectObj.Config.Image).Trim()
    if ($img -notmatch '^mcr\.microsoft\.com/mssql/server(:|@|$)') {
        return @{ Ok = $false; Reason = "Docker image '$img' is not from official repository 'mcr.microsoft.com/mssql/server'." }
    }
    $cHost = ([string]$InspectObj.Config.Hostname).Trim()
    if ([string]::IsNullOrWhiteSpace($cHost) -or -not [string]::Equals($cHost, $ExpectedSqlMachineName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Container hostname '$cHost' does not match SQL Server MachineName '$ExpectedSqlMachineName'." }
    }

    $repoDigests = @()
    if ($ImageInspectObj.PSObject.Properties.Name -contains "RepoDigests" -and $null -ne $ImageInspectObj.RepoDigests) {
        $repoDigests = @($ImageInspectObj.RepoDigests)
    }
    if ($repoDigests.Count -eq 0) {
        return @{ Ok = $false; Reason = "Image RepoDigests metadata is missing; immutable digest cannot be verified." }
    }
    $matchedDigest = ""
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

    if (-not [string]::IsNullOrWhiteSpace($ExpectedArchitecture)) {
        if (-not ($ImageInspectObj.PSObject.Properties.Name -contains "Architecture")) {
            return @{ Ok = $false; Reason = "Image inspect missing Architecture field." }
        }
        $obsArch = ([string]$ImageInspectObj.Architecture).Trim()
        if (-not [string]::Equals($obsArch, $ExpectedArchitecture.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Reason = "Image architecture '$obsArch' does not match expected '$ExpectedArchitecture'." }
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedOs)) {
        if (-not ($ImageInspectObj.PSObject.Properties.Name -contains "Os")) {
            return @{ Ok = $false; Reason = "Image inspect missing Os field." }
        }
        $obsOs = ([string]$ImageInspectObj.Os).Trim()
        if (-not [string]::Equals($obsOs, $ExpectedOs.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Reason = "Image OS '$obsOs' does not match expected '$ExpectedOs'." }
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

# --- F-16: Durable Sequenced Journal, Integrity Validator & Immutable Completion Receipt ---
function Write-JournalEvent {
    param(
        [Parameter(Mandatory = $true)][string]$JournalPath,
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][int]$SequenceNumber,
        [string]$ScenarioId = "",
        [string]$EventType = "STATE_TRANSITION",
        [Parameter(Mandatory = $true)][string]$ResourceType,
        [Parameter(Mandatory = $true)][string]$ResourceId,
        [Parameter(Mandatory = $true)][string]$PreviousState,
        [Parameter(Mandatory = $true)][string]$NewState,
        [Parameter(Mandatory = $true)][string]$Operation,
        [Parameter(Mandatory = $true)][string]$Result,
        [string]$EvidenceRef = "",
        [hashtable]$Details = @{}
    )
    $parent = Split-Path -Parent $JournalPath
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
    $evt = [ordered]@{
        eventId        = [Guid]::NewGuid().ToString("N")
        runId          = $RunId
        sequenceNumber = $SequenceNumber
        timestampUtc   = [DateTimeOffset]::UtcNow.ToString("o")
        scenarioId     = $ScenarioId
        eventType      = $EventType
        resourceType   = $ResourceType
        resourceId     = $ResourceId
        previousState  = $PreviousState
        newState       = $NewState
        operation      = $Operation
        result         = $Result
        evidenceRef    = $EvidenceRef
        details        = $Details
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

function Test-JournalIntegrity {
    param(
        [Parameter(Mandatory = $true)][string]$JournalPath,
        [Parameter(Mandatory = $true)][string]$ExpectedRunId,
        [switch]$ValidateEvidenceFiles
    )
    if (-not (Test-Path -LiteralPath $JournalPath -PathType Leaf)) {
        return @{ Ok = $false; Reason = "Journal file '$JournalPath' does not exist." }
    }
    $lines = @(Get-Content -LiteralPath $JournalPath -Encoding UTF8)
    if ($lines.Count -eq 0) {
        return @{ Ok = $false; Reason = "Journal file '$JournalPath' is empty." }
    }
    $seenIds = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    $expectedSeq = 1
    $lineNo = 0
    foreach ($line in $lines) {
        $lineNo++
        if ([string]::IsNullOrWhiteSpace($line)) {
            return @{ Ok = $false; Reason = "Blank or truncated line at journal line $lineNo." }
        }
        try { $obj = $line | ConvertFrom-Json }
        catch { return @{ Ok = $false; Reason = "Invalid JSON at journal line $lineNo." } }
        if ([string]$obj.runId -ne $ExpectedRunId) {
            return @{ Ok = $false; Reason = "Mismatched runId '$($obj.runId)' at journal line $lineNo." }
        }
        if ([string]::IsNullOrWhiteSpace([string]$obj.eventId) -or -not $seenIds.Add([string]$obj.eventId)) {
            return @{ Ok = $false; Reason = "Missing or duplicate eventId at journal line $lineNo." }
        }
        if ([int]$obj.sequenceNumber -ne $expectedSeq) {
            return @{ Ok = $false; Reason = "Out-of-order or missing sequenceNumber at journal line $lineNo (expected $expectedSeq, got $($obj.sequenceNumber))." }
        }
        if (-not (Test-ValidIso8601UtcTimestamp ([string]$obj.timestampUtc))) {
            return @{ Ok = $false; Reason = "Invalid timestampUtc '$($obj.timestampUtc)' at journal line $lineNo." }
        }
        if ([string]::IsNullOrWhiteSpace([string]$obj.resourceType) -or [string]::IsNullOrWhiteSpace([string]$obj.resourceId) -or [string]::IsNullOrWhiteSpace([string]$obj.operation) -or [string]::IsNullOrWhiteSpace([string]$obj.result)) {
            return @{ Ok = $false; Reason = "Missing required event metadata at journal line $lineNo." }
        }
        $prevSt = [string]$obj.previousState
        $newSt = [string]$obj.newState
        if ($prevSt -ne $newSt) {
            if ($obj.resourceType -eq "Database" -and $script:AllowedDbTransitions.ContainsKey($prevSt)) {
                if ($script:AllowedDbTransitions[$prevSt] -notcontains $newSt) {
                    return @{ Ok = $false; Reason = "Illegal Database transition '$prevSt' -> '$newSt' at journal line $lineNo." }
                }
            }
            if ($obj.resourceType -eq "BackupFile" -and $script:AllowedFileTransitions.ContainsKey($prevSt)) {
                if ($script:AllowedFileTransitions[$prevSt] -notcontains $newSt) {
                    return @{ Ok = $false; Reason = "Illegal BackupFile transition '$prevSt' -> '$newSt' at journal line $lineNo." }
                }
            }
        }
        if ($ValidateEvidenceFiles -and -not [string]::IsNullOrWhiteSpace([string]$obj.evidenceRef)) {
            if (-not (Test-Path -LiteralPath ([string]$obj.evidenceRef) -PathType Leaf)) {
                return @{ Ok = $false; Reason = "Referenced evidence file '$($obj.evidenceRef)' at journal line $lineNo does not exist." }
            }
        }
        $expectedSeq++
    }
    return @{ Ok = $true; EventCount = $lines.Count }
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
        # NOTE: Two-step replace is NOT crash-atomic on Windows; use immutable versioned paths for final receipts.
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
            return @{ Ok = $false; TempPath = $tmp; Reason = "Same-run replacement failed: $($_.Exception.Message)" }
        }
        $rbHash = Get-FileSha256Hex -FilePath $DestinationPath
        return @{ Ok = $true; Path = $DestinationPath; Sha256 = $rbHash.Sha256; ReplacedSameRun = $true }
    }

    [System.IO.File]::Move($tmp, $DestinationPath)
    $readBack = Get-Content -LiteralPath $DestinationPath -Raw -Encoding UTF8
    [void]($readBack | ConvertFrom-Json)
    $rbHash = Get-FileSha256Hex -FilePath $DestinationPath
    return @{ Ok = $true; Path = $DestinationPath; Sha256 = $rbHash.Sha256; ReplacedSameRun = $false }
}

function Publish-CompletionReceipt {
    param(
        [Parameter(Mandatory = $true)][string]$ReceiptPath,
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][string]$CandidateManifestPath,
        [Parameter(Mandatory = $true)][string]$JournalPath,
        [Parameter(Mandatory = $true)][string]$FinalStatus,
        [string]$RepositorySha = "",
        [string]$ScenarioRegistryHash = "",
        [int]$RequiredScenarioCount = 0,
        [int]$PassedScenarioCount = 0,
        [string]$ResourceVerificationResult = "UNKNOWN",
        [string]$CleanupVerificationResult = "UNKNOWN",
        [string]$DockerIdentityResult = "UNKNOWN",
        [string]$SqlIntegrationResult = "UNKNOWN"
    )
    $mHash = Get-FileSha256Hex -FilePath $CandidateManifestPath
    if (-not $mHash.Ok) { return @{ Ok = $false; Reason = "Candidate manifest missing or unreadable: $($mHash.Reason)" } }
    $jHash = Get-FileSha256Hex -FilePath $JournalPath
    if (-not $jHash.Ok) { return @{ Ok = $false; Reason = "Journal missing or unreadable: $($jHash.Reason)" } }

    $receipt = [ordered]@{
        schemaVersion              = "2.0"
        runId                      = $RunId
        repositorySha              = $RepositorySha
        scenarioRegistryHash       = $ScenarioRegistryHash
        eventJournalHash           = $jHash.Sha256
        journalPath                = $JournalPath
        candidateManifestPath      = $CandidateManifestPath
        candidateManifestSha256    = $mHash.Sha256
        requiredScenarioCount      = $RequiredScenarioCount
        passedScenarioCount        = $PassedScenarioCount
        resourceVerificationResult = $ResourceVerificationResult
        cleanupVerificationResult  = $CleanupVerificationResult
        dockerIdentityResult       = $DockerIdentityResult
        sqlIntegrationResult       = $SqlIntegrationResult
        finalStatus                = $FinalStatus
        createdUtc                 = [DateTimeOffset]::UtcNow.ToString("o")
    }
    $pub = Publish-EvidenceAtomicNoOverwrite -DestinationPath $ReceiptPath -EvidenceObject $receipt -RunId $RunId
    if (-not $pub.Ok) { return $pub }

    $verify = Test-CompletionReceipt -ReceiptPath $ReceiptPath -ExpectedRunId $RunId
    if (-not $verify.Ok) { return $verify }
    return @{ Ok = $true; Path = $ReceiptPath; Sha256 = $pub.Sha256; Receipt = $verify.Receipt }
}

function Test-CompletionReceipt {
    param(
        [Parameter(Mandatory = $true)][string]$ReceiptPath,
        [Parameter(Mandatory = $true)][string]$ExpectedRunId
    )
    if (-not (Test-Path -LiteralPath $ReceiptPath -PathType Leaf)) {
        return @{ Ok = $false; Reason = "Completion receipt '$ReceiptPath' does not exist." }
    }
    try { $r = Get-Content -LiteralPath $ReceiptPath -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { return @{ Ok = $false; Reason = "Completion receipt JSON is unreadable or invalid." } }

    if ([string]$r.runId -ne $ExpectedRunId) {
        return @{ Ok = $false; Reason = "Completion receipt RunId '$($r.runId)' does not match expected '$ExpectedRunId'." }
    }
    $mHash = Get-FileSha256Hex -FilePath ([string]$r.candidateManifestPath)
    if (-not $mHash.Ok -or $mHash.Sha256 -ne [string]$r.candidateManifestSha256) {
        return @{ Ok = $false; Reason = "Candidate manifest hash mismatch against completion receipt." }
    }
    $jHash = Get-FileSha256Hex -FilePath ([string]$r.journalPath)
    if (-not $jHash.Ok -or $jHash.Sha256 -ne [string]$r.eventJournalHash) {
        return @{ Ok = $false; Reason = "Event journal hash mismatch against completion receipt." }
    }
    $jInt = Test-JournalIntegrity -JournalPath ([string]$r.journalPath) -ExpectedRunId $ExpectedRunId
    if (-not $jInt.Ok) { return @{ Ok = $false; Reason = "Journal failed integrity check: $($jInt.Reason)" } }
    return @{ Ok = $true; Receipt = $r }
}
