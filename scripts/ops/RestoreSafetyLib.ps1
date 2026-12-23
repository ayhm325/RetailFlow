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

function Get-RequiredObjectProperty {
    param(
        [Parameter(Mandatory = $true)][object]$InputObject,
        [Parameter(Mandatory = $true)][ValidateNotNullOrEmpty()][string]$Name
    )
    if ($null -eq $InputObject) { throw "InputObject is null." }
    if ($InputObject -is [System.Collections.IDictionary]) {
        if (-not $InputObject.Contains($Name)) { throw "Required property '$Name' is missing." }
        $value = $InputObject[$Name]
    } else {
        $prop = $InputObject.PSObject.Properties[$Name]
        if ($null -eq $prop) { throw "Required property '$Name' is missing." }
        $value = $prop.Value
    }
    if ($null -eq $value) { throw "Required property '$Name' is null." }
    if ($value -is [System.Array]) { return ,$value }
    return $value
}

function Get-TimestampStringProperty {
    param(
        [Parameter(Mandatory = $true)][object]$InputObject,
        [Parameter(Mandatory = $true)][string]$Name
    )
    $val = Get-RequiredObjectProperty -InputObject $InputObject -Name $Name
    if ($val -is [DateTimeOffset]) { return $val.ToUniversalTime().ToString("o") }
    if ($val -is [DateTime]) {
        $dto = New-Object DateTimeOffset($val.ToUniversalTime(), [TimeSpan]::Zero)
        return $dto.ToString("o")
    }
    if ($val -is [string] -and -not [string]::IsNullOrWhiteSpace($val)) { return $val }
    throw "Property '$Name' must be a non-empty ISO-8601 UTC timestamp."
}

function Get-RequiredTypedProperty {
    param(
        [Parameter(Mandatory = $true)][object]$InputObject,
        [Parameter(Mandatory = $true)][ValidateNotNullOrEmpty()][string]$Name,
        [Parameter(Mandatory = $true)][ValidateSet("Boolean", "Integer", "NonEmptyString", "Array")][string]$ExpectedType
    )
    $val = Get-RequiredObjectProperty -InputObject $InputObject -Name $Name
    switch ($ExpectedType) {
        "Boolean" {
            if ($val -isnot [bool]) { throw "Property '$Name' must be a JSON Boolean (got $($val.GetType().Name))." }
            return $val
        }
        "Integer" {
            if ($val -isnot [int] -and $val -isnot [long]) { throw "Property '$Name' must be a JSON Integer (got $($val.GetType().Name))." }
            return [int]$val
        }
        "NonEmptyString" {
            if ($val -isnot [string] -or [string]::IsNullOrWhiteSpace($val)) { throw "Property '$Name' must be a non-empty JSON String." }
            return $val
        }
        "Array" {
            if ($val -is [string] -or $val -isnot [System.Collections.IEnumerable]) { throw "Property '$Name' must be a JSON Array." }
            return @($val | ForEach-Object { $_ })
        }
    }
}

function Get-VerifiedSha256 {
    param(
        [Parameter(Mandatory = $true)][ValidateNotNullOrEmpty()][string]$LiteralPath,
        [Parameter(Mandatory = $true)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedSha256
    )
    if (-not (Test-Path -LiteralPath $LiteralPath -PathType Leaf)) {
        throw "Evidence file does not exist: $LiteralPath"
    }
    $actual = (Get-FileHash -LiteralPath $LiteralPath -Algorithm SHA256 -ErrorAction Stop).Hash.ToUpperInvariant()
    $expected = $ExpectedSha256.ToUpperInvariant()
    if ($actual -cne $expected) {
        throw "SHA256 mismatch for '$LiteralPath' (expected $expected, actual $actual)."
    }
    return $actual.ToLowerInvariant()
}

function Write-Utf8NoBomFile {
    param(
        [Parameter(Mandatory = $true)][string]$LiteralPath,
        [Parameter(Mandatory = $true)][AllowEmptyString()][string]$Content
    )
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($LiteralPath, $Content, $utf8NoBom)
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
        # RESTORE HEADERONLY does NOT include an EKM flag; EKM MUST be verified from master.sys.asymmetric_keys + sys.cryptographic_providers!
        if (($knownAlgorithms -contains $algUpper) -and ($thumbHex -match '^[0-9A-F]{40}$')) {
            return @{ State = "AsymmetricKeyCatalogLookupRequired"; Algorithm = $algUpper; EncryptorType = "ASYMMETRIC KEY"; ThumbprintHex = $thumbHex; Ok = $false; SqlServerSupported = $null; Reason = "RESTORE HEADERONLY cannot prove EKM backing; query master.sys.asymmetric_keys and sys.cryptographic_providers by EncryptorThumbprint." }
        }
        return @{ State = "Unknown"; Ok = $false; SqlServerSupported = $false; Reason = "Incomplete or malformed ASYMMETRIC KEY encryption metadata (KeyAlgorithm='$alg')." }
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

function Test-AsymmetricKeyEkmCatalogMetadata {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][array]$CatalogRows,
        [Parameter(Mandatory = $true)][string]$ExpectedProviderGuid,
        [Parameter(Mandatory = $true)][string]$ExpectedThumbprint
    )
    if ($null -eq $CatalogRows -or $CatalogRows.Count -eq 0) {
        return @{ Ok = $false; Code = "ENCRYPTOR_NOT_FOUND"; Reason = "No visible row in master.sys.asymmetric_keys for backup EncryptorThumbprint (verify VIEW DEFINITION permissions as well)." }
    }
    if ($CatalogRows.Count -gt 1) {
        return @{ Ok = $false; Code = "ENCRYPTOR_AMBIGUOUS"; Reason = "Multiple matching rows ($($CatalogRows.Count)) in master.sys.asymmetric_keys for backup EncryptorThumbprint." }
    }
    $row = $CatalogRows[0]
    $tpMatch = Test-CertificateThumbprintMatch -BackupHeaderThumbprint $ExpectedThumbprint -InstalledCertThumbprint ([string]$row.ThumbprintHex)
    if (-not $tpMatch.Ok) {
        return @{ Ok = $false; Code = "ENCRYPTOR_THUMBPRINT_MISMATCH"; Reason = "Asymmetric key thumbprint does not match backup header EncryptorThumbprint: $($tpMatch.Reason)" }
    }
    $provType = ([string]$row.provider_type).Trim()
    if ([string]::IsNullOrWhiteSpace($provType) -or $provType -cne "CRYPTOGRAPHIC PROVIDER") {
        return @{ Ok = $false; Code = "NON_EKM_ASYMMETRIC_KEY_REJECTED"; Reason = "Asymmetric key provider_type is '$provType'; SQL Server Backup Encryption requires 'CRYPTOGRAPHIC PROVIDER' (EKM)." }
    }
    if ([string]::IsNullOrWhiteSpace([string]$row.ProviderGuid) -or [string]::IsNullOrWhiteSpace([string]$row.ProviderName)) {
        return @{ Ok = $false; Code = "METADATA_UNAVAILABLE"; Reason = "EKM cryptographic provider metadata is missing from sys.cryptographic_providers." }
    }
    if (-not [string]::Equals(([string]$row.ProviderGuid).Trim(), $ExpectedProviderGuid.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Code = "EKM_PROVIDER_MISMATCH"; Reason = "EKM provider GUID '$($row.ProviderGuid)' does not match approved '$ExpectedProviderGuid'." }
    }
    if ($row.ProviderIsEnabled -ne $true) {
        return @{ Ok = $false; Code = "EKM_PROVIDER_DISABLED"; Reason = "EKM cryptographic provider '$($row.ProviderName)' is disabled." }
    }
    return @{ Ok = $true; Code = "EKM_ASYMMETRIC_KEY_VERIFIED"; ProviderName = [string]$row.ProviderName; ProviderGuid = [string]$row.ProviderGuid; Reason = "EKM asymmetric key verified from SQL Server catalog views (NOTE: live SQL EKM execution remains NOT_IMPLEMENTED / BLOCKED)." }
}

function Test-StrictIntegralValue {
    param(
        $Value,
        [switch]$RequirePositive
    )
    if ($null -eq $Value -or ($Value -is [System.DBNull])) { return @{ Ok = $false; Reason = "Value is null." } }
    $allowedTypes = @(
        [byte], [sbyte], [int16], [uint16], [int32], [uint32], [int64], [uint64]
    )
    if ($allowedTypes -notcontains $Value.GetType()) {
        return @{ Ok = $false; Reason = "Expected an integral numeric type (got $($Value.GetType().Name))." }
    }
    try { $num = [int64]$Value } catch { return @{ Ok = $false; Reason = "Integral value overflowed Int64 range." } }
    if ($RequirePositive -and $num -le 0) { return @{ Ok = $false; Reason = "Value must be positive (got $num)." } }
    if (-not $RequirePositive -and $num -lt 0) { return @{ Ok = $false; Reason = "Value must be non-negative (got $num)." } }
    if ($num -gt [int32]::MaxValue) { return @{ Ok = $false; Reason = "Integral value exceeds Int32 range ($num)." } }
    return @{ Ok = $true; Value = [int32]$num }
}

function Get-OptionalObjectProperty {
    param([object]$InputObject, [string]$Name)
    if ($null -eq $InputObject) { return @{ Present = $false; Value = $null } }
    if ($InputObject -is [System.Collections.IDictionary]) {
        if ($InputObject.Contains($Name)) { return @{ Present = $true; Value = $InputObject[$Name] } }
        return @{ Present = $false; Value = $null }
    }
    $prop = $InputObject.PSObject.Properties[$Name]
    if ($null -ne $prop) { return @{ Present = $true; Value = $prop.Value } }
    return @{ Present = $false; Value = $null }
}

function Test-DatabaseIdentityContract {
    param(
        [Parameter(Mandatory = $true)][object]$Identity,
        [Parameter(Mandatory = $true)][string]$ExpectedDatabaseName,
        [Parameter(Mandatory = $true)][string]$ExpectedTargetServerIdentity,
        [string]$ExpectedRunId = "",
        [switch]$RequireRunId,
        [object]$CompareTo = $null,
        [string]$Label = "Identity",
        [string]$CompareLabel = "CompareIdentity"
    )
    if ($null -eq $Identity) {
        return @{ Ok = $false; Code = "DBCC_IDENTITY_INVALID"; Reason = "$Label is null." }
    }
    $fields = @("DatabaseId", "DatabaseGuid", "FamilyGuid", "RecoveryForkGuid", "DatabaseName", "DatabaseState", "TargetServerIdentity")
    $vals = @{}
    foreach ($f in $fields) {
        $p = Get-OptionalObjectProperty -InputObject $Identity -Name $f
        if (-not $p.Present -or $null -eq $p.Value) {
            return @{ Ok = $false; Code = "DBCC_IDENTITY_INVALID"; Reason = "$Label missing required field '$f'." }
        }
        $vals[$f] = $p.Value
    }
    $dbIdChk = Test-StrictIntegralValue -Value $vals["DatabaseId"] -RequirePositive
    if (-not $dbIdChk.Ok) {
        return @{ Ok = $false; Code = "DBCC_IDENTITY_INVALID"; Reason = "$Label DatabaseId invalid: $($dbIdChk.Reason)" }
    }
    $norm = [ordered]@{ DatabaseId = $dbIdChk.Value }
    foreach ($gf in @("DatabaseGuid", "FamilyGuid", "RecoveryForkGuid")) {
        if ($vals[$gf] -isnot [string] -or [string]::IsNullOrWhiteSpace($vals[$gf])) {
            return @{ Ok = $false; Code = "DBCC_IDENTITY_INVALID"; Reason = "$Label $gf must be a non-empty GUID string." }
        }
        $gp = [Guid]::Empty
        if (-not [Guid]::TryParse($vals[$gf].Trim(), [ref]$gp) -or $gp -eq [Guid]::Empty) {
            return @{ Ok = $false; Code = "DBCC_IDENTITY_INVALID"; Reason = "$Label $gf is malformed or Guid.Empty." }
        }
        $norm[$gf] = $gp.ToString("D")
    }
    if ($vals["DatabaseName"] -isnot [string] -or [string]::IsNullOrWhiteSpace($vals["DatabaseName"])) {
        return @{ Ok = $false; Code = "DBCC_DATABASE_NAME_MISMATCH"; Reason = "$Label DatabaseName must be a non-empty string." }
    }
    if ($vals["DatabaseName"] -cne $ExpectedDatabaseName) {
        return @{ Ok = $false; Code = "DBCC_DATABASE_NAME_MISMATCH"; Reason = "$Label DatabaseName '$($vals["DatabaseName"])' != '$ExpectedDatabaseName'." }
    }
    $norm["DatabaseName"] = $vals["DatabaseName"]

    if ($vals["DatabaseState"] -isnot [string] -or $vals["DatabaseState"] -cne "ONLINE") {
        return @{ Ok = $false; Code = "DBCC_DATABASE_NOT_ONLINE"; Reason = "$Label DatabaseState must be ONLINE (got '$($vals["DatabaseState"])')." }
    }
    $norm["DatabaseState"] = "ONLINE"

    if ($vals["TargetServerIdentity"] -isnot [string] -or [string]::IsNullOrWhiteSpace($vals["TargetServerIdentity"])) {
        return @{ Ok = $false; Code = "DBCC_SERVER_IDENTITY_MISMATCH"; Reason = "$Label TargetServerIdentity must be a non-empty string." }
    }
    if ($vals["TargetServerIdentity"] -cne $ExpectedTargetServerIdentity) {
        return @{ Ok = $false; Code = "DBCC_SERVER_IDENTITY_MISMATCH"; Reason = "$Label TargetServerIdentity '$($vals["TargetServerIdentity"])' != '$ExpectedTargetServerIdentity'." }
    }
    $norm["TargetServerIdentity"] = $vals["TargetServerIdentity"]

    $runProp = Get-OptionalObjectProperty -InputObject $Identity -Name "RunId"
    if ($RequireRunId -or -not [string]::IsNullOrWhiteSpace($ExpectedRunId)) {
        if (-not $runProp.Present -or $runProp.Value -isnot [string] -or [string]::IsNullOrWhiteSpace($runProp.Value)) {
            return @{ Ok = $false; Code = "DBCC_RUNID_MISMATCH"; Reason = "$Label missing required RunId." }
        }
        if (-not [string]::IsNullOrWhiteSpace($ExpectedRunId) -and $runProp.Value -cne $ExpectedRunId) {
            return @{ Ok = $false; Code = "DBCC_RUNID_MISMATCH"; Reason = "$Label RunId '$($runProp.Value)' != expected '$ExpectedRunId'." }
        }
        $norm["RunId"] = $runProp.Value
    } elseif ($runProp.Present -and $null -ne $runProp.Value -and $runProp.Value -is [string] -and -not [string]::IsNullOrWhiteSpace($runProp.Value)) {
        $norm["RunId"] = $runProp.Value
    }

    if ($null -ne $CompareTo) {
        $cmpCheck = Test-DatabaseIdentityContract -Identity $CompareTo -ExpectedDatabaseName $ExpectedDatabaseName -ExpectedTargetServerIdentity $ExpectedTargetServerIdentity -ExpectedRunId $ExpectedRunId -RequireRunId:$RequireRunId -Label $CompareLabel
        if (-not $cmpCheck.Ok) { return $cmpCheck }
        $other = $cmpCheck.Normalized
        foreach ($cf in @("DatabaseId", "DatabaseGuid", "FamilyGuid", "RecoveryForkGuid", "DatabaseName", "DatabaseState", "TargetServerIdentity")) {
            if ($norm[$cf] -cne $other[$cf] -and -not ($cf -eq "DatabaseId" -and $norm[$cf] -eq $other[$cf])) {
                return @{ Ok = $false; Code = "DBCC_IDENTITY_MISMATCH"; Reason = "$Label.$cf ('$($norm[$cf])') != $CompareLabel.$cf ('$($other[$cf])')." }
            }
        }
        if ($RequireRunId -or -not [string]::IsNullOrWhiteSpace($ExpectedRunId)) {
            if ($norm["RunId"] -cne $other["RunId"]) {
                return @{ Ok = $false; Code = "DBCC_RUNID_MISMATCH"; Reason = "$Label.RunId ('$($norm["RunId"])') != $CompareLabel.RunId ('$($other["RunId"])')." }
            }
        }
    }
    return @{ Ok = $true; Code = "IDENTITY_VALID"; Normalized = $norm }
}

function Test-RestoreReadyEvidence {
    param(
        [Parameter(Mandatory = $true)][object]$EvidenceObject,
        [Parameter(Mandatory = $true)][string]$ExpectedDestinationDb,
        [Parameter(Mandatory = $true)][string]$ExpectedTargetServerIdentity,
        [string]$ExpectedRunId = "",
        [int]$ObservedProcessExitCode = 0
    )
    if ($ObservedProcessExitCode -ne 0) {
        return @{ Ok = $false; Code = "RESTORE_PHASE_FAILED"; Reason = "Parent-observed Restore Child OS exit code is $ObservedProcessExitCode (expected 0)." }
    }
    if ($null -eq $EvidenceObject -or $EvidenceObject -is [string] -or $EvidenceObject -is [System.Array] -or $EvidenceObject -is [ValueType]) {
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "Restore-ready evidence JSON root must be an object." }
    }
    try {
        $exitProp = Get-RequiredObjectProperty $EvidenceObject "exitCode"
        $exitChk = Test-StrictIntegralValue -Value $exitProp
        if (-not $exitChk.Ok -or $exitChk.Value -ne 0) {
            return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "Restore-ready exitCode must be integral 0 (consistency check)." }
        }
        $cat = Get-RequiredTypedProperty $EvidenceObject "evidenceCategory" "NonEmptyString"
        $out = Get-RequiredTypedProperty $EvidenceObject "outcome" "NonEmptyString"
        $dst = Get-RequiredTypedProperty $EvidenceObject "destinationDb" "NonEmptyString"
        $stUtc = Get-TimestampStringProperty $EvidenceObject "startedUtc"
        $cpUtc = Get-TimestampStringProperty $EvidenceObject "completedUtc"
        $details = Get-RequiredObjectProperty $EvidenceObject "details"
    } catch {
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = $_.Exception.Message }
    }
    if ($cat -cne "LIVE_RESTORE_EXECUTION") { return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "evidenceCategory must be LIVE_RESTORE_EXECUTION (got '$cat')." } }
    if ($out -cne "RESTORE_READY") { return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "outcome must be RESTORE_READY (got '$out')." } }
    if ($dst -cne $ExpectedDestinationDb) { return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "destinationDb '$dst' != expected '$ExpectedDestinationDb'." } }
    if (-not (Test-ValidIso8601UtcTimestamp $stUtc) -or -not (Test-ValidIso8601UtcTimestamp $cpUtc)) {
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "startedUtc or completedUtc is not a valid ISO-8601 UTC timestamp." }
    }
    if ([DateTimeOffset]::Parse($cpUtc) -lt [DateTimeOffset]::Parse($stUtc)) {
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "completedUtc precedes startedUtc." }
    }
    try {
        $obsSrv = Get-RequiredTypedProperty $details "observedServer" "NonEmptyString"
        $ctrlDb = Get-RequiredTypedProperty $details "controlDatabase" "NonEmptyString"
        $polId  = Get-RequiredTypedProperty $details "policyId" "NonEmptyString"
        $polSha = Get-RequiredTypedProperty $details "policySha256" "NonEmptyString"
        $baseSha = Get-RequiredTypedProperty $details "expectedBaselineSha" "NonEmptyString"
        $rStart = Get-TimestampStringProperty $details "restoreStartUtc"
        $rEnd   = Get-TimestampStringProperty $details "restoreCompleteUtc"
    } catch {
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "Restore-ready details invalid: $($_.Exception.Message)" }
    }
    if ($obsSrv -cne $ExpectedTargetServerIdentity) { return @{ Ok = $false; Code = "TARGET_SERVER_IDENTITY_MISMATCH"; Reason = "observedServer '$obsSrv' != '$ExpectedTargetServerIdentity'." } }
    if ($ctrlDb.Trim().ToLowerInvariant() -ne "master") { return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "controlDatabase must be 'master' (got '$ctrlDb')." } }
    if ($polSha -notmatch '^[0-9a-fA-F]{64}$') { return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "policySha256 must be 64-hex." } }
    if (-not (Test-ExactGitSha40 $baseSha)) { return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "expectedBaselineSha must be 40-hex." } }
    if (-not (Test-ValidIso8601UtcTimestamp $rStart) -or -not (Test-ValidIso8601UtcTimestamp $rEnd)) {
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "restoreStartUtc or restoreCompleteUtc is missing or invalid UTC." }
    }
    if ([DateTimeOffset]::Parse($rEnd) -lt [DateTimeOffset]::Parse($rStart)) {
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "restoreCompleteUtc precedes restoreStartUtc." }
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedRunId)) {
        $rp = Get-OptionalObjectProperty -InputObject $details -Name "runId"
        if (-not $rp.Present -or $rp.Value -isnot [string] -or $rp.Value -cne $ExpectedRunId) {
            return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = "Restore-ready details.runId missing or does not match expected RunId '$ExpectedRunId'." }
        }
    }
    return @{
        Ok                 = $true
        Code               = "RESTORE_READY_VALID"
        RestoreStartUtc    = $rStart
        RestoreCompleteUtc = $rEnd
        PolicyId           = $polId
        PolicySha256       = $polSha.ToLowerInvariant()
        ObservedServer     = $obsSrv
    }
}

# --- Defect 1: Canonical Child Phase Outcome Contract ---
function Resolve-DrillPhaseOutcome {
    param(
        [Parameter(Mandatory = $true)][int]$ExitCode,
        [switch]$OfflinePreflightOnly,
        [switch]$RestoreOnly,
        [switch]$DbccOnly
    )
    if ($ExitCode -ne 0) { return "FAILED" }
    if ($OfflinePreflightOnly) { return "OFFLINE_PREFLIGHT_PASS" }
    if ($RestoreOnly) { return "RESTORE_READY" }
    if ($DbccOnly) { return "DBCC_CHECK_PASS" }
    return "LIVE_RESTORE_PASS"
}

# --- Defect 2: Canonical Shared DBCC Parser & Raw InfoMessage Validator ---
function Test-DbccCheckDbOutput {
    param([AllowEmptyCollection()][string[]]$Messages = @(), [Parameter(Mandatory = $true)][string]$ExpectedDatabase)
    if ($null -eq $Messages -or $Messages.Count -eq 0) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_MISSING"; SummaryPresent = $false; SummaryParsed = $false; Reason = "DBCC CHECKDB produced no messages; zero-error integrity cannot be proven." }
    }
    $matchesCol = [regex]::Matches(($Messages -join "`n"), "CHECKDB found\s+(\d+)\s+allocation errors and\s+(\d+)\s+consistency errors in database '([^']+)'\.")
    if ($matchesCol.Count -eq 0) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_MISSING"; SummaryPresent = $false; SummaryParsed = $false; Reason = "Expected 1 DBCC summary line, found 0." }
    }
    if ($matchesCol.Count -ne 1) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_AMBIGUOUS"; SummaryPresent = $true; SummaryParsed = $false; Reason = "Expected 1 DBCC summary line, found $($matchesCol.Count)." }
    }
    $alloc = [int]$matchesCol[0].Groups[1].Value
    $cons = [int]$matchesCol[0].Groups[2].Value
    $db = $matchesCol[0].Groups[3].Value
    if (-not [string]::Equals($db, $ExpectedDatabase, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_DATABASE_MISMATCH"; SummaryPresent = $true; SummaryParsed = $true; AllocationErrors = $alloc; ConsistencyErrors = $cons; CheckedDatabase = $db; Reason = "DBCC checked '$db', expected '$ExpectedDatabase'." }
    }
    if ($alloc -ne 0 -or $cons -ne 0) {
        return @{ Ok = $false; Code = "DBCC_REPORTED_ERRORS"; SummaryPresent = $true; SummaryParsed = $true; AllocationErrors = $alloc; ConsistencyErrors = $cons; CheckedDatabase = $db; Reason = "DBCC reported $alloc allocation and $cons consistency errors." }
    }
    return @{ Ok = $true; Code = "DBCC_SUMMARY_VALID"; SummaryPresent = $true; SummaryParsed = $true; AllocationErrors = $alloc; ConsistencyErrors = $cons; CheckedDatabase = $db }
}

function Test-SqlInfoMessageRecords {
    param([Parameter(Mandatory = $true)][AllowNull()][AllowEmptyCollection()][object[]]$Messages)
    if ($null -eq $Messages -or $Messages.Count -eq 0) {
        return @{ Ok = $false; Code = "DBCC_INFO_MESSAGES_EMPTY"; Reason = "sqlInfoMessages must be non-empty for successful DBCC verification." }
    }
    $texts = New-Object System.Collections.Generic.List[string]
    $lastSeq = 0
    $idx = 0
    foreach ($rec in $Messages) {
        $idx++
        if ($null -eq $rec -or $rec -is [string] -or $rec -is [System.Array] -or $rec -is [ValueType]) {
            return @{ Ok = $false; Code = "DBCC_INFO_MESSAGE_INVALID"; Reason = "InfoMessage record #$idx must be a structured object." }
        }
        $msgProp = Get-OptionalObjectProperty -InputObject $rec -Name "Message"
        if (-not $msgProp.Present -or $msgProp.Value -isnot [string] -or [string]::IsNullOrWhiteSpace($msgProp.Value)) {
            return @{ Ok = $false; Code = "DBCC_INFO_MESSAGE_INVALID"; Reason = "InfoMessage record #$idx missing non-empty Message string." }
        }
        foreach ($intField in @("Number", "Class", "State", "LineNumber")) {
            $fp = Get-OptionalObjectProperty -InputObject $rec -Name $intField
            if (-not $fp.Present) {
                return @{ Ok = $false; Code = "DBCC_INFO_MESSAGE_INVALID"; Reason = "InfoMessage record #$idx missing required field '$intField'." }
            }
            $ic = Test-StrictIntegralValue -Value $fp.Value
            if (-not $ic.Ok) {
                return @{ Ok = $false; Code = "DBCC_INFO_MESSAGE_INVALID"; Reason = "InfoMessage record #$idx field '$intField' invalid: $($ic.Reason)" }
            }
        }
        $procProp = Get-OptionalObjectProperty -InputObject $rec -Name "Procedure"
        if (-not $procProp.Present -or $null -eq $procProp.Value -or $procProp.Value -isnot [string]) {
            return @{ Ok = $false; Code = "DBCC_INFO_MESSAGE_INVALID"; Reason = "InfoMessage record #$idx missing string field 'Procedure'." }
        }
        $seqProp = Get-OptionalObjectProperty -InputObject $rec -Name "Sequence"
        if (-not $seqProp.Present) {
            return @{ Ok = $false; Code = "DBCC_INFO_MESSAGE_INVALID"; Reason = "InfoMessage record #$idx missing required field 'Sequence'." }
        }
        $sc = Test-StrictIntegralValue -Value $seqProp.Value -RequirePositive
        if (-not $sc.Ok -or $sc.Value -le $lastSeq) {
            return @{ Ok = $false; Code = "DBCC_INFO_MESSAGE_SEQUENCE_INVALID"; Reason = "InfoMessage record #$idx Sequence must be strictly increasing positive integer (prev=$lastSeq)." }
        }
        $lastSeq = $sc.Value
        $texts.Add($msgProp.Value)
    }
    return @{ Ok = $true; MessageTexts = @($texts); RecordCount = $texts.Count }
}

function Test-DbccChildEvidenceContract {
    param(
        [Parameter(Mandatory = $true)][object]$EvidenceObject,
        [Parameter(Mandatory = $true)][string]$ExpectedDatabaseName,
        [Parameter(Mandatory = $true)][string]$ExpectedTargetServerIdentity,
        [Parameter(Mandatory = $true)][object]$RegisteredRestoreIdentity,
        [string]$ExpectedRunId = "",
        [int]$ObservedProcessExitCode = 0
    )
    if ($ObservedProcessExitCode -ne 0) {
        return @{ Ok = $false; Code = "DBCC_EXECUTION_FAILED"; Reason = "Parent-observed DBCC Child OS exit code is $ObservedProcessExitCode (expected 0)." }
    }
    if ($null -eq $EvidenceObject -or $EvidenceObject -is [string] -or $EvidenceObject -is [System.Array] -or $EvidenceObject -is [ValueType]) {
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "DBCC evidence JSON root must be an object." }
    }
    try {
        $exitProp = Get-RequiredObjectProperty $EvidenceObject "exitCode"
        $exitChk = Test-StrictIntegralValue -Value $exitProp
        if (-not $exitChk.Ok -or $exitChk.Value -ne 0) {
            return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "DBCC evidence exitCode must be integral 0." }
        }
        $cat = Get-RequiredTypedProperty $EvidenceObject "evidenceCategory" "NonEmptyString"
        $out = Get-RequiredTypedProperty $EvidenceObject "outcome" "NonEmptyString"
        $dst = Get-RequiredTypedProperty $EvidenceObject "destinationDb" "NonEmptyString"
        $d   = Get-RequiredObjectProperty $EvidenceObject "details"
    } catch {
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = $_.Exception.Message }
    }
    if ($cat -cne "LIVE_RESTORE_EXECUTION") { return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "evidenceCategory must be LIVE_RESTORE_EXECUTION." } }
    if ($out -cne "DBCC_CHECK_PASS") { return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "outcome must be DBCC_CHECK_PASS (got '$out')." } }
    if ($dst -cne $ExpectedDatabaseName) { return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "destinationDb '$dst' != '$ExpectedDatabaseName'." } }

    try {
        $cmdAttempted = Get-RequiredTypedProperty $d "sqlCommandAttempted" "Boolean"
        $cmdCompleted = Get-RequiredTypedProperty $d "sqlCommandCompleted" "Boolean"
        $sqlExcOcc    = Get-RequiredTypedProperty $d "sqlExceptionOccurred" "Boolean"
        $sqlInfoMsgs  = @(Get-RequiredTypedProperty $d "sqlInfoMessages" "Array")
        $sumPresent   = Get-RequiredTypedProperty $d "dbccSummaryPresent" "Boolean"
        $sumParsed    = Get-RequiredTypedProperty $d "dbccSummaryParsed" "Boolean"
        $sumDbName    = Get-RequiredTypedProperty $d "dbccDatabaseName" "NonEmptyString"
        $allocRaw     = Get-RequiredObjectProperty $d "dbccAllocationErrors"
        $consRaw      = Get-RequiredObjectProperty $d "dbccConsistencyErrors"
        $dbccSucc     = Get-RequiredTypedProperty $d "dbccSucceeded" "Boolean"
        $sessLang     = Get-RequiredTypedProperty $d "sessionLanguage" "NonEmptyString"
        $dbccStart    = Get-TimestampStringProperty $d "dbccStartUtc"
        $dbccEnd      = Get-TimestampStringProperty $d "dbccCompleteUtc"
        $preId        = Get-RequiredObjectProperty $d "preDbccIdentity"
        $postId       = Get-RequiredObjectProperty $d "postDbccIdentity"
    } catch {
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "DBCC details contract violation: $($_.Exception.Message)" }
    }
    if (-not [string]::IsNullOrWhiteSpace($ExpectedRunId)) {
        $rp = Get-OptionalObjectProperty -InputObject $d -Name "runId"
        if (-not $rp.Present -or $rp.Value -isnot [string] -or $rp.Value -cne $ExpectedRunId) {
            return @{ Ok = $false; Code = "DBCC_RUNID_MISMATCH"; Reason = "DBCC details.runId missing or does not match expected RunId '$ExpectedRunId'." }
        }
    }
    $srvProp = Get-OptionalObjectProperty -InputObject $d -Name "targetServerIdentity"
    if (-not $srvProp.Present -or $srvProp.Value -isnot [string] -or $srvProp.Value -cne $ExpectedTargetServerIdentity) {
        return @{ Ok = $false; Code = "TARGET_SERVER_IDENTITY_MISMATCH"; Reason = "DBCC details.targetServerIdentity missing or mismatch." }
    }
    $allocChk = Test-StrictIntegralValue -Value $allocRaw
    $consChk  = Test-StrictIntegralValue -Value $consRaw
    if (-not $allocChk.Ok) { return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "dbccAllocationErrors invalid: $($allocChk.Reason)" } }
    if (-not $consChk.Ok) { return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "dbccConsistencyErrors invalid: $($consChk.Reason)" } }
    if (-not $cmdAttempted -or -not $cmdCompleted) { return @{ Ok = $false; Code = "DBCC_EXECUTION_FAILED"; Reason = "SQL DBCC command was not attempted and completed." } }
    if ($sqlExcOcc) { return @{ Ok = $false; Code = "DBCC_SQL_EXCEPTION"; Reason = "sqlExceptionOccurred is true." } }
    if (-not $sumPresent) { return @{ Ok = $false; Code = "DBCC_SUMMARY_MISSING"; Reason = "dbccSummaryPresent is false." } }
    if (-not $sumParsed) { return @{ Ok = $false; Code = "DBCC_SUMMARY_INVALID"; Reason = "dbccSummaryParsed is false." } }
    if ($sumDbName -cne $ExpectedDatabaseName) { return @{ Ok = $false; Code = "DBCC_SUMMARY_INVALID"; Reason = "dbccDatabaseName '$sumDbName' != '$ExpectedDatabaseName'." } }
    if ($allocChk.Value -ne 0 -or $consChk.Value -ne 0) { return @{ Ok = $false; Code = "DBCC_REPORTED_ERRORS"; Reason = "DBCC reported allocation=$($allocChk.Value), consistency=$($consChk.Value)." } }
    if (-not $dbccSucc) { return @{ Ok = $false; Code = "DBCC_EXECUTION_FAILED"; Reason = "dbccSucceeded is false." } }
    if ($sessLang -cne "us_english") { return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "sessionLanguage must be 'us_english' (got '$sessLang')." } }
    if (-not (Test-ValidIso8601UtcTimestamp $dbccStart) -or -not (Test-ValidIso8601UtcTimestamp $dbccEnd) -or [DateTimeOffset]::Parse($dbccEnd) -lt [DateTimeOffset]::Parse($dbccStart)) {
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "dbccStartUtc/dbccCompleteUtc invalid or out of order." }
    }
    # Defect 2: Independently validate every raw InfoMessage record and RE-PARSE with canonical Test-DbccCheckDbOutput
    $infoVal = Test-SqlInfoMessageRecords -Messages $sqlInfoMsgs
    if (-not $infoVal.Ok) { return @{ Ok = $false; Code = $infoVal.Code; Reason = $infoVal.Reason } }
    $reparse = Test-DbccCheckDbOutput -Messages $infoVal.MessageTexts -ExpectedDatabase $ExpectedDatabaseName
    if (-not $reparse.Ok) { return @{ Ok = $false; Code = $reparse.Code; Reason = "Parent InfoMessage reparse failed: $($reparse.Reason)" } }
    if ([bool]$reparse.SummaryPresent -ne $sumPresent -or [bool]$reparse.SummaryParsed -ne $sumParsed) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_DISAGREEMENT"; Reason = "Child summary flags disagree with Parent reparsed InfoMessages." }
    }
    if ([string]$reparse.CheckedDatabase -cne $sumDbName) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_DISAGREEMENT"; Reason = "Child dbccDatabaseName ('$sumDbName') != Parent reparsed ('$($reparse.CheckedDatabase)')." }
    }
    if ([int]$reparse.AllocationErrors -ne $allocChk.Value -or [int]$reparse.ConsistencyErrors -ne $consChk.Value) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_DISAGREEMENT"; Reason = "Child error counts ($($allocChk.Value)/$($consChk.Value)) != Parent reparsed ($($reparse.AllocationErrors)/$($reparse.ConsistencyErrors))." }
    }
    $reqRun = -not [string]::IsNullOrWhiteSpace($ExpectedRunId)
    $regPre = Test-DatabaseIdentityContract -Identity $RegisteredRestoreIdentity -CompareTo $preId -ExpectedDatabaseName $ExpectedDatabaseName -ExpectedTargetServerIdentity $ExpectedTargetServerIdentity -ExpectedRunId $ExpectedRunId -RequireRunId:$reqRun -Label "Registered" -CompareLabel "Pre"
    if (-not $regPre.Ok) { return @{ Ok = $false; Code = "DBCC_PRE_IDENTITY_MISMATCH"; Reason = $regPre.Reason } }
    $prePost = Test-DatabaseIdentityContract -Identity $preId -CompareTo $postId -ExpectedDatabaseName $ExpectedDatabaseName -ExpectedTargetServerIdentity $ExpectedTargetServerIdentity -ExpectedRunId $ExpectedRunId -RequireRunId:$reqRun -Label "Pre" -CompareLabel "Post"
    if (-not $prePost.Ok) { return @{ Ok = $false; Code = "DBCC_POST_IDENTITY_MISMATCH"; Reason = $prePost.Reason } }

    return @{
        Ok                = $true
        Code              = "DBCC_CHILD_EVIDENCE_VALID"
        PreDbccIdentity   = $preId
        PostDbccIdentity  = $postId
        AllocationErrors  = $allocChk.Value
        ConsistencyErrors = $consChk.Value
        CheckedDatabase   = $sumDbName
        SqlInfoMessages   = $sqlInfoMsgs
        DbccStartUtc      = $dbccStart
        DbccCompleteUtc   = $dbccEnd
    }
}

function ConvertTo-WindowsProcessArgument {
    param([Parameter(Mandatory = $true)][AllowEmptyString()][string]$Value)
    if ($Value.Length -eq 0) { return '""' }
    if ($Value -notmatch '[\s"]') { return $Value }
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    $backslashes = 0
    foreach ($ch in $Value.ToCharArray()) {
        if ($ch -eq '\') {
            $backslashes++
        } elseif ($ch -eq '"') {
            [void]$sb.Append('\', ($backslashes * 2) + 1)
            [void]$sb.Append('"')
            $backslashes = 0
        } else {
            if ($backslashes -gt 0) { [void]$sb.Append('\', $backslashes); $backslashes = 0 }
            [void]$sb.Append($ch)
        }
    }
    if ($backslashes -gt 0) { [void]$sb.Append('\', $backslashes * 2) }
    [void]$sb.Append('"')
    return $sb.ToString()
}

function Invoke-DrillChildProcess {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$StdoutPath,
        [Parameter(Mandatory = $true)][string]$StderrPath,
        [string]$WorkingDirectory = "",
        [scriptblock]$ProcessStarter = $null,
        [scriptblock]$StdOutReader = $null,
        [scriptblock]$StdErrReader = $null,
        [scriptblock]$FileWriter = $null
    )
    $res = [ordered]@{
        StartAttempted             = $true
        ProcessStarted             = $false
        ProcessStartException      = ""
        ProcessTerminated          = $false
        ProcessExitCode            = $null
        StdOutCaptureSucceeded     = $false
        StdErrCaptureSucceeded     = $false
        StdOutCaptureError         = ""
        StdErrCaptureError         = ""
        EvidenceWriteSucceeded     = $false
        EvidenceWriteError         = ""
        OverallInvocationSucceeded = $false
        Ok                         = $false
        StartFailed                = $false
        ExitCode                   = $null
        StdoutPath                 = $StdoutPath
        StderrPath                 = $StderrPath
        Reason                     = ""
    }

    $parentOut = Split-Path -Parent $StdoutPath
    $parentErr = Split-Path -Parent $StderrPath
    try {
        if ($parentOut -and -not (Test-Path -LiteralPath $parentOut)) { New-Item -ItemType Directory -Path $parentOut -Force | Out-Null }
        if ($parentErr -and -not (Test-Path -LiteralPath $parentErr)) { New-Item -ItemType Directory -Path $parentErr -Force | Out-Null }
    } catch {
        $res.EvidenceWriteError = "Failed creating output directory: $($_.Exception.Message)"
        $res.Reason = $res.EvidenceWriteError
        return $res
    }

    $quotedArgs = @($Arguments | ForEach-Object { ConvertTo-WindowsProcessArgument ([string]$_) }) -join ' '
    $proc = $null
    $stdoutTask = $null
    $stderrTask = $null
    try {
        if ($null -ne $ProcessStarter) {
            $proc = & $ProcessStarter $FilePath $quotedArgs $WorkingDirectory
            if ($null -eq $proc) {
                $res.ProcessStartException = "ProcessStarter returned null."
                $res.StartFailed = $true
                $res.Reason = $res.ProcessStartException
                return $res
            }
        } else {
            $psi = New-Object System.Diagnostics.ProcessStartInfo
            $psi.FileName = $FilePath
            $psi.Arguments = $quotedArgs
            $psi.UseShellExecute = $false
            $psi.CreateNoWindow = $true
            $psi.RedirectStandardOutput = $true
            $psi.RedirectStandardError = $true
            if (-not [string]::IsNullOrWhiteSpace($WorkingDirectory)) { $psi.WorkingDirectory = $WorkingDirectory }
            $proc = New-Object System.Diagnostics.Process
            $proc.StartInfo = $psi
            if (-not $proc.Start()) {
                $res.ProcessStartException = "Process.Start() returned false."
                $res.StartFailed = $true
                $res.Reason = $res.ProcessStartException
                return $res
            }
        }
        $res.ProcessStarted = $true
    } catch {
        $res.ProcessStartException = $_.Exception.Message
        $res.StartFailed = $true
        $res.Reason = "Process failed to start: $($_.Exception.Message)"
        if ($null -ne $proc -and $proc -is [System.IDisposable]) { $proc.Dispose() }
        return $res
    }

    $stdoutText = ""
    $stderrText = ""
    try {
        if ($null -eq $StdOutReader) { $stdoutTask = $proc.StandardOutput.ReadToEndAsync() }
        if ($null -eq $StdErrReader) { $stderrTask = $proc.StandardError.ReadToEndAsync() }
        $proc.WaitForExit()
        $res.ProcessTerminated = $true
        $res.ProcessExitCode = [int]$proc.ExitCode
        $res.ExitCode = [int]$proc.ExitCode

        try {
            $stdoutText = if ($null -ne $StdOutReader) { [string](& $StdOutReader $proc) } else { [string]$stdoutTask.GetAwaiter().GetResult() }
            $res.StdOutCaptureSucceeded = $true
        } catch {
            $res.StdOutCaptureError = $_.Exception.Message
        }

        try {
            $stderrText = if ($null -ne $StdErrReader) { [string](& $StdErrReader $proc) } else { [string]$stderrTask.GetAwaiter().GetResult() }
            $res.StdErrCaptureSucceeded = $true
        } catch {
            $res.StdErrCaptureError = $_.Exception.Message
        }

        $outWriteOk = $false; $errWriteOk = $false
        $writeErrors = New-Object System.Collections.Generic.List[string]
        try {
            if ($null -ne $FileWriter) { & $FileWriter $StdoutPath $stdoutText } else { Write-Utf8NoBomFile -LiteralPath $StdoutPath -Content $stdoutText }
            $outWriteOk = $true
        } catch { $writeErrors.Add("stdout: $($_.Exception.Message)") }
        try {
            if ($null -ne $FileWriter) { & $FileWriter $StderrPath $stderrText } else { Write-Utf8NoBomFile -LiteralPath $StderrPath -Content $stderrText }
            $errWriteOk = $true
        } catch { $writeErrors.Add("stderr: $($_.Exception.Message)") }
        if ($outWriteOk -and $errWriteOk) {
            $res.EvidenceWriteSucceeded = $true
        } else {
            $res.EvidenceWriteError = ($writeErrors -join "; ")
        }

        $res.OverallInvocationSucceeded = ($res.ProcessStarted -and $res.ProcessTerminated -and $res.StdOutCaptureSucceeded -and $res.StdErrCaptureSucceeded -and $res.EvidenceWriteSucceeded)
        $res.Ok = $res.OverallInvocationSucceeded
        if (-not $res.Ok) {
            $reasons = New-Object System.Collections.Generic.List[string]
            if (-not $res.StdOutCaptureSucceeded) { $reasons.Add("StdOutCaptureFailed: $($res.StdOutCaptureError)") }
            if (-not $res.StdErrCaptureSucceeded) { $reasons.Add("StdErrCaptureFailed: $($res.StdErrCaptureError)") }
            if (-not $res.EvidenceWriteSucceeded) { $reasons.Add("EvidenceWriteFailed: $($res.EvidenceWriteError)") }
            $res.Reason = ($reasons -join "; ")
        }
        return $res
    } finally {
        if ($null -ne $proc -and $proc -is [System.IDisposable]) { $proc.Dispose() }
    }
}

# --- Process Result Contract Validator (IDictionary-safe: supports OrderedDictionary & Hashtable via .Contains()) ---
function Test-ProcessResultContract {
    param(
        [Parameter(Mandatory = $false)]$Result,
        [string]$Label = "ChildProcess"
    )
    if ($null -eq $Result) {
        return @{ Ok = $false; Code = "PROCESS_RESULT_NULL"; ProcessExitCode = $null; Reason = "$Label result object is null." }
    }
    if (-not ($Result -is [System.Collections.IDictionary])) {
        return @{ Ok = $false; Code = "PROCESS_RESULT_INVALID_TYPE"; ProcessExitCode = $null; Reason = "$Label result must implement System.Collections.IDictionary (got $($Result.GetType().FullName))." }
    }
    $boolKeys = @("StartAttempted", "ProcessStarted", "ProcessTerminated", "StdOutCaptureSucceeded", "StdErrCaptureSucceeded", "EvidenceWriteSucceeded", "OverallInvocationSucceeded")
    $vals = @{}
    foreach ($k in $boolKeys) {
        if (-not $Result.Contains($k)) {
            return @{ Ok = $false; Code = "PROCESS_RESULT_MISSING_FIELD"; ProcessExitCode = $null; Reason = "$Label result missing mandatory key '$k'." }
        }
        $v = $Result[$k]
        if ($v -isnot [bool]) {
            return @{ Ok = $false; Code = "PROCESS_RESULT_INVALID_FIELD_TYPE"; ProcessExitCode = $null; Reason = "$Label key '$k' must be Boolean (got $(if ($null -eq $v) { 'null' } else { $v.GetType().Name }))." }
        }
        $vals[$k] = $v
    }
    if (-not $Result.Contains("ProcessExitCode")) {
        return @{ Ok = $false; Code = "PROCESS_RESULT_MISSING_FIELD"; ProcessExitCode = $null; Reason = "$Label result missing mandatory key 'ProcessExitCode'." }
    }
    $rawExit = $Result["ProcessExitCode"]
    $parsedExit = $null
    if ($vals["ProcessTerminated"]) {
        $exitChk = Test-StrictIntegralValue -Value $rawExit
        if (-not $exitChk.Ok) {
            return @{ Ok = $false; Code = "PROCESS_RESULT_INVALID_EXIT_CODE"; ProcessExitCode = $null; Reason = "$Label ProcessExitCode invalid after termination: $($exitChk.Reason)" }
        }
        $parsedExit = $exitChk.Value
    } elseif ($null -ne $rawExit) {
        return @{ Ok = $false; Code = "PROCESS_RESULT_INVALID_EXIT_CODE"; ProcessExitCode = $null; Reason = "$Label ProcessExitCode must be null when ProcessTerminated is false." }
    }

    if (-not $vals["StartAttempted"] -or -not $vals["ProcessStarted"]) {
        return @{ Ok = $false; Code = "PROCESS_START_FAILED"; ProcessExitCode = $parsedExit; Reason = "$Label process did not start." }
    }
    if (-not $vals["ProcessTerminated"]) {
        return @{ Ok = $false; Code = "PROCESS_NOT_TERMINATED"; ProcessExitCode = $null; Reason = "$Label process did not terminate." }
    }
    if ($parsedExit -ne 0) {
        return @{ Ok = $false; Code = "PROCESS_NONZERO_EXIT"; ProcessExitCode = $parsedExit; Reason = "$Label exited with non-zero OS exit code $parsedExit." }
    }
    if (-not $vals["StdOutCaptureSucceeded"]) {
        return @{ Ok = $false; Code = "PROCESS_STDOUT_CAPTURE_FAILED"; ProcessExitCode = $parsedExit; Reason = "$Label stdout capture failed." }
    }
    if (-not $vals["StdErrCaptureSucceeded"]) {
        return @{ Ok = $false; Code = "PROCESS_STDERR_CAPTURE_FAILED"; ProcessExitCode = $parsedExit; Reason = "$Label stderr capture failed." }
    }
    if (-not $vals["EvidenceWriteSucceeded"]) {
        return @{ Ok = $false; Code = "PROCESS_EVIDENCE_WRITE_FAILED"; ProcessExitCode = $parsedExit; Reason = "$Label evidence persistence failed." }
    }
    if (-not $vals["OverallInvocationSucceeded"]) {
        return @{ Ok = $false; Code = "PROCESS_OVERALL_FAILED"; ProcessExitCode = $parsedExit; Reason = "$Label OverallInvocationSucceeded is false." }
    }
    return @{ Ok = $true; Code = "PROCESS_RESULT_VALID"; ProcessExitCode = $parsedExit; Reason = "$Label completed with exit 0 and verified capture/persistence." }
}

# --- Defect 3: Reusable Restore/Ownership/Registration/DBCC Orchestration Gate ---
function Invoke-M03RestoreAndReconcile {
    param(
        [Parameter(Mandatory = $true)][string]$ScenarioId,
        [Parameter(Mandatory = $true)][string]$DestDb,
        [Parameter(Mandatory = $true)][string]$Role,
        [Parameter(Mandatory = $true)][string]$RunId,
        [Parameter(Mandatory = $true)][string]$TargetServerIdentity,
        [Parameter(Mandatory = $true)][string]$ExpectedResourceId,
        [Parameter(Mandatory = $true)][scriptblock]$InvokeRestoreChild,
        [Parameter(Mandatory = $true)][scriptblock]$ReadRestoreReadyEvidence,
        [Parameter(Mandatory = $true)][scriptblock]$ReconcileOwnership,
        [Parameter(Mandatory = $true)][scriptblock]$VerifyTargetData,
        [Parameter(Mandatory = $true)][scriptblock]$CaptureRegisteredIdentity,
        [Parameter(Mandatory = $true)][scriptblock]$WriteIdentityHandoff,
        [Parameter(Mandatory = $true)][scriptblock]$InvokeDbccChild,
        [Parameter(Mandatory = $true)][scriptblock]$ReadDbccEvidence,
        [Parameter(Mandatory = $true)][scriptblock]$ComputeDbccEvidenceSha256,
        [Parameter(Mandatory = $true)][scriptblock]$VerifyPostDbccReadOnly,
        [scriptblock]$OnScenarioPass = $null,
        [scriptblock]$OnScenarioFail = $null
    )
    # Phase 1: Restore-only Child
    $rProc = & $InvokeRestoreChild
    $rProcChk = Test-ProcessResultContract -Result $rProc -Label "RestoreChild"
    if (-not $rProcChk.Ok) {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "RESTORE_PHASE_FAILED" $rProcChk.Reason }
        return @{ Ok = $false; Code = "RESTORE_PHASE_FAILED"; ProcessResultCode = $rProcChk.Code; ProcessExitCode = $rProcChk.ProcessExitCode; Reason = $rProcChk.Reason }
    }
    $rExit = $rProcChk.ProcessExitCode
    try { $revObj = & $ReadRestoreReadyEvidence }
    catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "RESTORE_READY_EVIDENCE_INVALID" $_.Exception.Message }
        return @{ Ok = $false; Code = "RESTORE_READY_EVIDENCE_INVALID"; Reason = $_.Exception.Message }
    }
    $revChk = Test-RestoreReadyEvidence -EvidenceObject $revObj -ExpectedDestinationDb $DestDb -ExpectedTargetServerIdentity $TargetServerIdentity -ExpectedRunId $RunId -ObservedProcessExitCode $rExit
    if (-not $revChk.Ok) {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail $revChk.Code $revChk.Reason }
        return $revChk
    }

    # Phase 2: Ownership reconciliation (mutates markers) & target-data checks BEFORE registration & DBCC
    try { $ownRes = & $ReconcileOwnership }
    catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "RESTORE_OWNERSHIP_VERIFICATION_FAILED" $_.Exception.Message }
        return @{ Ok = $false; Code = "RESTORE_OWNERSHIP_VERIFICATION_FAILED"; Reason = $_.Exception.Message }
    }
    try { $dataOk = & $VerifyTargetData }
    catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "DATA_MISMATCH" $_.Exception.Message }
        return @{ Ok = $false; Code = "DATA_MISMATCH"; Reason = $_.Exception.Message }
    }
    if (-not $dataOk) {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "DATA_MISMATCH" "Target data verification failed." }
        return @{ Ok = $false; Code = "DATA_MISMATCH"; Reason = "Target data verification failed." }
    }

    # Phase 3: Parent registers identity & writes per-run handoff BEFORE DBCC launches
    try {
        $regId = & $CaptureRegisteredIdentity
        $regChk = Test-DatabaseIdentityContract -Identity $regId -ExpectedDatabaseName $DestDb -ExpectedTargetServerIdentity $TargetServerIdentity -ExpectedRunId $RunId -RequireRunId -Label "RegisteredRestoreIdentity"
        if (-not $regChk.Ok) { throw $regChk.Reason }
    } catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "REGISTERED_IDENTITY_INVALID" $_.Exception.Message }
        return @{ Ok = $false; Code = "REGISTERED_IDENTITY_INVALID"; Reason = $_.Exception.Message }
    }
    try { $handoffPath = & $WriteIdentityHandoff $regId }
    catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "IDENTITY_HANDOFF_FAILED" $_.Exception.Message }
        return @{ Ok = $false; Code = "IDENTITY_HANDOFF_FAILED"; Reason = $_.Exception.Message }
    }

    # Phase 4: DBCC-only Child
    $dProc = & $InvokeDbccChild $handoffPath
    $dProcChk = Test-ProcessResultContract -Result $dProc -Label "DbccChild"
    if (-not $dProcChk.Ok) {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "DBCC_EXECUTION_FAILED" $dProcChk.Reason }
        return @{ Ok = $false; Code = "DBCC_EXECUTION_FAILED"; ProcessResultCode = $dProcChk.Code; ProcessExitCode = $dProcChk.ProcessExitCode; Reason = $dProcChk.Reason }
    }
    $dExit = $dProcChk.ProcessExitCode

    # Phase 5: Parent validates complete typed DBCC evidence + reparses raw InfoMessages + checks SHA-256
    try { $dbccEvObj = & $ReadDbccEvidence }
    catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "DBCC_EVIDENCE_INVALID" $_.Exception.Message }
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = $_.Exception.Message }
    }
    $childVal = Test-DbccChildEvidenceContract -EvidenceObject $dbccEvObj -ExpectedDatabaseName $DestDb -ExpectedTargetServerIdentity $TargetServerIdentity -RegisteredRestoreIdentity $regId -ExpectedRunId $RunId -ObservedProcessExitCode $dExit
    if (-not $childVal.Ok) {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail $childVal.Code $childVal.Reason }
        return $childVal
    }
    try { $sha256 = [string](& $ComputeDbccEvidenceSha256) }
    catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "DBCC_EVIDENCE_HASH_FAILURE" $_.Exception.Message }
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_HASH_FAILURE"; Reason = $_.Exception.Message }
    }
    if ($sha256 -notmatch '^[0-9a-fA-F]{64}$') {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "DBCC_EVIDENCE_HASH_FAILURE" "Invalid SHA-256 digest." }
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_HASH_FAILURE"; Reason = "Invalid SHA-256 digest." }
    }
    $execRec = @{
        ProcessExitCode           = $dExit
        SqlCommandSucceeded       = $true
        SqlExceptionOccurred      = $false
        ResourceId                = $ExpectedResourceId
        DatabaseName              = $DestDb
        TargetServerIdentity      = $TargetServerIdentity
        Summary                   = @{ AllocationErrors = $childVal.AllocationErrors; ConsistencyErrors = $childVal.ConsistencyErrors; DatabaseName = $childVal.CheckedDatabase }
        RegisteredRestoreIdentity = $regId
        PreDbccIdentity           = $childVal.PreDbccIdentity
        PostDbccIdentity          = $childVal.PostDbccIdentity
        EvidenceVerified          = $true
        EvidenceSha256            = $sha256.ToLowerInvariant()
    }
    $dbccVal = Test-DbccExecutionResult -Result $execRec -ExpectedResourceId $ExpectedResourceId -ExpectedDatabaseName $DestDb -ExpectedTargetServerIdentity $TargetServerIdentity -ExpectedRunId $RunId
    if (-not $dbccVal.Ok) {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail $dbccVal.Code $dbccVal.Reason }
        return $dbccVal
    }

    # Phase 6: Post-DBCC read-only verification (ZERO mutations after DBCC)
    try { $postOk = & $VerifyPostDbccReadOnly }
    catch {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "POST_DBCC_READONLY_FAILED" $_.Exception.Message }
        return @{ Ok = $false; Code = "POST_DBCC_READONLY_FAILED"; Reason = $_.Exception.Message }
    }
    if (-not $postOk) {
        if ($null -ne $OnScenarioFail) { & $OnScenarioFail "POST_DBCC_READONLY_FAILED" "Post-DBCC read-only verification failed." }
        return @{ Ok = $false; Code = "POST_DBCC_READONLY_FAILED"; Reason = "Post-DBCC read-only verification failed." }
    }

    if ($null -ne $OnScenarioPass) { & $OnScenarioPass $childVal $sha256.ToLowerInvariant() }
    return @{
        Ok                   = $true
        Code                 = "SCENARIO_PASS"
        RegisteredIdentity   = $regId
        DbccValidation       = $childVal
        EvidenceSha256       = $sha256.ToLowerInvariant()
        RestoreStartUtc      = $revChk.RestoreStartUtc
        RestoreCompleteUtc   = $revChk.RestoreCompleteUtc
        OwnershipResult      = $ownRes
    }
}

function Test-DbccExecutionResult {
    param(
        [Parameter(Mandatory = $true)][hashtable]$Result,
        [Parameter(Mandatory = $true)][string]$ExpectedResourceId,
        [Parameter(Mandatory = $true)][string]$ExpectedDatabaseName,
        [Parameter(Mandatory = $true)][string]$ExpectedTargetServerIdentity,
        [string]$ExpectedRunId = ""
    )
    $exitChk = Test-StrictIntegralValue -Value $Result.ProcessExitCode
    if (-not $exitChk.Ok -or $exitChk.Value -ne 0) {
        return @{ Ok = $false; Code = "DBCC_PROCESS_FAILED"; Reason = "Child process exit code is non-zero or missing." }
    }
    if ($Result.SqlCommandSucceeded -isnot [bool] -or $Result.SqlCommandSucceeded -ne $true) {
        return @{ Ok = $false; Code = "DBCC_SQL_EXECUTION_FAILED"; Reason = "SQL DBCC command did not succeed (requires explicit Boolean true)." }
    }
    if ($Result.SqlExceptionOccurred -isnot [bool] -or $Result.SqlExceptionOccurred -eq $true) {
        return @{ Ok = $false; Code = "DBCC_SQL_EXCEPTION"; Reason = "SQL exception occurred or flag invalid during DBCC execution." }
    }
    if ([string]$Result.ResourceId -cne $ExpectedResourceId) {
        return @{ Ok = $false; Code = "DBCC_RESOURCE_ID_MISMATCH"; Reason = "DBCC ResourceId mismatch." }
    }
    if ([string]$Result.DatabaseName -cne $ExpectedDatabaseName) {
        return @{ Ok = $false; Code = "DBCC_DATABASE_NAME_MISMATCH"; Reason = "DBCC DatabaseName mismatch." }
    }
    if ([string]$Result.TargetServerIdentity -cne $ExpectedTargetServerIdentity) {
        return @{ Ok = $false; Code = "DBCC_SERVER_IDENTITY_MISMATCH"; Reason = "DBCC TargetServerIdentity mismatch." }
    }
    if ($null -eq $Result.Summary) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_MISSING"; Reason = "DBCC CHECKDB summary is missing." }
    }
    $allocChk = Test-StrictIntegralValue -Value $Result.Summary.AllocationErrors
    if (-not $allocChk.Ok) {
        return @{ Ok = $false; Code = "DBCC_ALLOCATION_COUNT_INVALID"; Reason = "AllocationErrors invalid: $($allocChk.Reason)" }
    }
    $consChk = Test-StrictIntegralValue -Value $Result.Summary.ConsistencyErrors
    if (-not $consChk.Ok) {
        return @{ Ok = $false; Code = "DBCC_CONSISTENCY_COUNT_INVALID"; Reason = "ConsistencyErrors invalid: $($consChk.Reason)" }
    }
    if ($allocChk.Value -ne 0) {
        return @{ Ok = $false; Code = "DBCC_ALLOCATION_ERRORS"; Reason = "DBCC reported $($allocChk.Value) allocation errors." }
    }
    if ($consChk.Value -ne 0) {
        return @{ Ok = $false; Code = "DBCC_CONSISTENCY_ERRORS"; Reason = "DBCC reported $($consChk.Value) consistency errors." }
    }
    if ($Result.Summary.DatabaseName -cne $ExpectedDatabaseName) {
        return @{ Ok = $false; Code = "DBCC_SUMMARY_DATABASE_MISMATCH"; Reason = "DBCC summary database name does not match expected database." }
    }
    if (-not $Result.ContainsKey("RegisteredRestoreIdentity") -or $null -eq $Result.RegisteredRestoreIdentity) {
        return @{ Ok = $false; Code = "REGISTERED_IDENTITY_MISSING"; Reason = "Parent RegisteredRestoreIdentity is mandatory for DBCC acceptance." }
    }
    if ($null -eq $Result.PreDbccIdentity -or $null -eq $Result.PostDbccIdentity) {
        return @{ Ok = $false; Code = "DBCC_IDENTITY_SNAPSHOT_MISSING"; Reason = "Pre/Post DBCC identity snapshots are mandatory." }
    }
    $reqRun = -not [string]::IsNullOrWhiteSpace($ExpectedRunId)
    $regPre = Test-DatabaseIdentityContract -Identity $Result.RegisteredRestoreIdentity -CompareTo $Result.PreDbccIdentity -ExpectedDatabaseName $ExpectedDatabaseName -ExpectedTargetServerIdentity $ExpectedTargetServerIdentity -ExpectedRunId $ExpectedRunId -RequireRunId:$reqRun -Label "Registered" -CompareLabel "Pre"
    if (-not $regPre.Ok) {
        $code = if ($regPre.Code -eq "DBCC_IDENTITY_MISMATCH") { "DBCC_REGISTERED_IDENTITY_MISMATCH" } else { $regPre.Code }
        return @{ Ok = $false; Code = $code; Reason = $regPre.Reason }
    }
    $prePost = Test-DatabaseIdentityContract -Identity $Result.PreDbccIdentity -CompareTo $Result.PostDbccIdentity -ExpectedDatabaseName $ExpectedDatabaseName -ExpectedTargetServerIdentity $ExpectedTargetServerIdentity -ExpectedRunId $ExpectedRunId -RequireRunId:$reqRun -Label "Pre" -CompareLabel "Post"
    if (-not $prePost.Ok) {
        $code = if ($prePost.Code -eq "DBCC_IDENTITY_MISMATCH") { "DBCC_DATABASE_IDENTITY_CHANGED" } else { $prePost.Code }
        return @{ Ok = $false; Code = $code; Reason = $prePost.Reason }
    }
    if ($Result.EvidenceVerified -isnot [bool] -or $Result.EvidenceVerified -ne $true -or ([string]$Result.EvidenceSha256) -notmatch '^[0-9a-fA-F]{64}$') {
        return @{ Ok = $false; Code = "DBCC_EVIDENCE_INVALID"; Reason = "DBCC evidence is not verified or missing a valid 64-hex SHA-256." }
    }
    return @{ Ok = $true; Code = "DBCC_VERIFIED"; Reason = "DBCC execution, zero-error summary, Registered/Pre/Post identity contract, and evidence digest recorded (digest does not imply cryptographic authenticity without an external trust anchor)." }
}

function Test-DbccDatabaseIdentitySet {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][array]$ExpectedDatabases,
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][array]$DbccResults
    )
    if ($null -eq $ExpectedDatabases -or $ExpectedDatabases.Count -eq 0) {
        return @{ Ok = $false; Code = "DBCC_EXPECTED_SET_EMPTY"; Reason = "Expected restored database set must not be empty." }
    }
    $seenExpected = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    $expectedById = @{}
    foreach ($ed in $ExpectedDatabases) {
        $rid = [string]$ed.ResourceId
        if ([string]::IsNullOrWhiteSpace($rid) -or -not $seenExpected.Add($rid)) {
            return @{ Ok = $false; Code = "DBCC_EXPECTED_DUPLICATE_ID"; Reason = "Duplicate or empty expected ResourceId '$rid'." }
        }
        if ([string]::IsNullOrWhiteSpace([string]$ed.DatabaseName) -or [string]::IsNullOrWhiteSpace([string]$ed.TargetServerIdentity) -or [string]::IsNullOrWhiteSpace([string]$ed.DatabaseGuid) -or [string]::IsNullOrWhiteSpace([string]$ed.FamilyGuid) -or $null -eq $ed.DatabaseId -or [int]$ed.DatabaseId -le 0) {
            return @{ Ok = $false; Code = "DBCC_EXPECTED_IDENTITY_INCOMPLETE"; Reason = "Expected database '$rid' is missing DatabaseName, TargetServerIdentity, DatabaseId, DatabaseGuid, or FamilyGuid." }
        }
        $expectedById[$rid] = $ed
    }
    $seenVerified = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    foreach ($dr in $DbccResults) {
        $rid = [string]$dr.ResourceId
        if ([string]::IsNullOrWhiteSpace($rid) -or -not $seenVerified.Add($rid)) {
            return @{ Ok = $false; Code = "DBCC_RESULT_DUPLICATE_ID"; Reason = "Duplicate or empty DBCC result ResourceId '$rid'." }
        }
        if ([string]::IsNullOrWhiteSpace([string]$dr.DatabaseName) -or [string]::IsNullOrWhiteSpace([string]$dr.TargetServerIdentity)) {
            return @{ Ok = $false; Code = "DBCC_RESULT_IDENTITY_INCOMPLETE"; Reason = "DBCC result '$rid' has empty DatabaseName or TargetServerIdentity." }
        }
        if ([string]$dr.Status -cne "PASS") {
            return @{ Ok = $false; Code = "DBCC_RESULT_NOT_PASS"; Reason = "DBCC result for '$rid' has status '$($dr.Status)'." }
        }
        if (-not $expectedById.ContainsKey($rid)) {
            return @{ Ok = $false; Code = "DBCC_UNEXPECTED_DATABASE"; Reason = "Unexpected DBCC result ResourceId '$rid' not in expected restored database set." }
        }
        $exp = $expectedById[$rid]
        if (-not [string]::Equals([string]$dr.DatabaseName, [string]$exp.DatabaseName, [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Code = "DBCC_DATABASE_NAME_MISMATCH"; Reason = "DBCC record '$rid' references '$($dr.DatabaseName)', expected '$($exp.DatabaseName)'." }
        }
        if (-not [string]::Equals([string]$dr.TargetServerIdentity, [string]$exp.TargetServerIdentity, [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Code = "DBCC_SERVER_IDENTITY_MISMATCH"; Reason = "DBCC record '$rid' target server '$($dr.TargetServerIdentity)' != '$($exp.TargetServerIdentity)'." }
        }
        if ([int]$dr.DatabaseId -ne [int]$exp.DatabaseId) {
            return @{ Ok = $false; Code = "DBCC_DATABASE_ID_MISMATCH"; Reason = "DBCC record '$rid' database_id '$($dr.DatabaseId)' != '$($exp.DatabaseId)'." }
        }
        if (-not [string]::Equals([string]$dr.DatabaseGuid, [string]$exp.DatabaseGuid, [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Code = "DBCC_DATABASE_GUID_MISMATCH"; Reason = "DBCC record '$rid' database_guid '$($dr.DatabaseGuid)' != '$($exp.DatabaseGuid)'." }
        }
        if (-not [string]::Equals([string]$dr.FamilyGuid, [string]$exp.FamilyGuid, [System.StringComparison]::OrdinalIgnoreCase)) {
            return @{ Ok = $false; Code = "DBCC_FAMILY_GUID_MISMATCH"; Reason = "DBCC record '$rid' family_guid '$($dr.FamilyGuid)' != '$($exp.FamilyGuid)'." }
        }
    }
    $missing = @($seenExpected | Where-Object { -not $seenVerified.Contains($_) })
    if ($missing.Count -gt 0) {
        return @{ Ok = $false; Code = "DBCC_MISSING_DATABASE"; Reason = "Missing DBCC verification for expected restored database(s): $($missing -join ', ')." }
    }
    return @{ Ok = $true; Code = "DBCC_SET_VERIFIED"; VerifiedCount = $seenVerified.Count }
}

function Test-CertificatePolicyMatch {
    param(
        [Parameter(Mandatory = $true)][string]$PolicyCertName,
        [Parameter(Mandatory = $true)][string]$RequestedCertName,
        [string]$ExpectedThumbprint = "",
        [string]$ObservedThumbprint = ""
    )
    if (-not (Test-SafeSqlIdentifier $PolicyCertName)) {
        return @{ Ok = $false; Code = "CERTIFICATE_NAME_INVALID"; Reason = "Policy approvedEncryptionCertName '$PolicyCertName' is not a safe SQL identifier." }
    }
    if (-not [string]::Equals($PolicyCertName.Trim(), $RequestedCertName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Code = "CERTIFICATE_NAME_MISMATCH"; Reason = "Requested EncryptionCertName '$RequestedCertName' does not match policy approvedEncryptionCertName '$PolicyCertName'." }
    }
    if ([string]::IsNullOrWhiteSpace($ExpectedThumbprint) -or [string]::IsNullOrWhiteSpace($ObservedThumbprint)) {
        return @{ Ok = $false; Code = "CERTIFICATE_THUMBPRINT_MISSING"; Reason = "Both ExpectedThumbprint (policy) and ObservedThumbprint (SQL Server metadata) are mandatory for certificate verification." }
    }
    $tm = Test-CertificateThumbprintMatch -BackupHeaderThumbprint $ExpectedThumbprint -InstalledCertThumbprint $ObservedThumbprint
    if (-not $tm.Ok) {
        return @{ Ok = $false; Code = "CERTIFICATE_THUMBPRINT_MISMATCH"; Reason = $tm.Reason }
    }
    return @{ Ok = $true; Code = "CERTIFICATE_POLICY_MATCH"; Thumbprint = $tm.Thumbprint; Reason = "Certificate identity and thumbprint match." }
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
        resourceId            = "${RunId}:${ResourceRole}:${DatabaseName}"
        runId                 = $RunId
        databaseName          = $DatabaseName
        resourceRole          = $ResourceRole
        expectedPrefix        = $ExpectedPrefix
        repositorySha         = $RepositorySha
        databaseId            = $null
        databaseGuid          = ""
        familyGuid            = ""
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

function Assert-ExactStringSet {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][string[]]$Expected,
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][string[]]$Actual,
        [Parameter(Mandatory = $true)][string]$SetName
    )
    if ($Expected.Count -eq 0) { throw "$SetName expected set cannot be empty." }
    if ($Actual.Count -eq 0) { throw "$SetName actual set cannot be empty." }
    if (@($Expected | Where-Object { [string]::IsNullOrWhiteSpace($_) }).Count -gt 0) { throw "$SetName expected set contains an empty identity." }
    if (@($Actual | Where-Object { [string]::IsNullOrWhiteSpace($_) }).Count -gt 0) { throw "$SetName actual set contains an empty identity." }
    if (@($Expected | Group-Object | Where-Object { $_.Count -gt 1 }).Count -gt 0) { throw "$SetName expected set contains duplicate identities." }
    if (@($Actual | Group-Object | Where-Object { $_.Count -gt 1 }).Count -gt 0) { throw "$SetName actual set contains duplicate identities." }
    $es = @($Expected | Sort-Object)
    $as = @($Actual | Sort-Object)
    if ($es.Count -ne $as.Count) { throw "$SetName identity counts differ (expected=$($es.Count), actual=$($as.Count))." }
    for ($i = 0; $i -lt $es.Count; $i++) {
        if ($es[$i] -cne $as[$i]) { throw "$SetName identity sets differ." }
    }
    return $true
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
        resourceId           = "${RunId}:${FileRole}:${RelativePath}"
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

$script:AllowedJournalResourceTypes = @("Database", "BackupFile", "TemporaryFile", "Container", "CertificateFixture", "EvidenceArtifact", "Scenario", "System")
$script:MandatoryEvidenceEventTypes = @(
    "DATABASE_OWNERSHIP_VERIFIED",
    "BACKUP_CREATED",
    "BACKUP_VERIFIED",
    "RESTORE_EXECUTED",
    "RESTORE_DATA_VERIFIED",
    "DBCC_EXECUTED",
    "DBCC_VERIFIED",
    "RESOURCE_CLEANUP_STARTED",
    "RESOURCE_CLEANED",
    "SCENARIO_PASSED",
    "COMPLETION_CANDIDATE_FROZEN"
)
$script:AllowedJournalInitialStates = @{
    "Database"           = @("Planned", "CreationStarted")
    "BackupFile"         = @("Planned", "CreationStarted")
    "TemporaryFile"      = @("Planned", "CreationStarted")
    "Scenario"           = @("NOT_RUN", "RUNNING")
    "Container"          = @("Planned", "CreationStarted", "Verified")
    "CertificateFixture" = @("Planned", "CreationStarted", "Verified")
    "EvidenceArtifact"   = @("Planned", "CreationStarted", "Verified")
    "System"             = @("NOT_RUN", "Planned", "RUNNING", "Verified")
}
$script:AllowedGenericTransitions = @{
    "NOT_RUN" = @("RUNNING", "PASS", "FAILED", "BLOCKED", "SKIPPED")
    "Planned" = @("CreationStarted", "Verified", "Failed", "PreservedForInvestigation")
    "CreationStarted" = @("Created", "Verified", "Failed", "PreservedForInvestigation")
    "Created" = @("Verified", "CleanupStarted", "Failed", "PreservedForInvestigation")
    "RUNNING" = @("PASS", "FAILED", "BLOCKED", "SKIPPED")
    "Verified" = @("CleanupStarted", "Verified", "PreservedForInvestigation")
    "CleanupStarted" = @("Cleaned", "CleanupFailed", "PreservedForInvestigation")
    "PASS" = @()
    "FAILED" = @()
    "BLOCKED" = @()
    "SKIPPED" = @()
    "Cleaned" = @()
    "CleanupFailed" = @()
    "PreservedForInvestigation" = @()
}

function Test-CandidateManifest {
    param(
        [Parameter(Mandatory = $true)][string]$CandidateManifestPath,
        [Parameter(Mandatory = $true)][string]$TrustedRunId,
        [Parameter(Mandatory = $true)][string]$TrustedRepositorySha,
        [Parameter(Mandatory = $true)][string]$TrustedPolicySha256,
        [string[]]$ExpectedRequiredScenarioIds = @(),
        [array]$ExpectedScenarioRegistry = @(),
        [string[]]$ExpectedDatabaseResourceIds = @(),
        [string[]]$ExpectedFileResourceIds = @()
    )
    if (-not (Test-Path -LiteralPath $CandidateManifestPath -PathType Leaf)) {
        return @{ Ok = $false; Code = "CANDIDATE_MISSING"; Reason = "Candidate manifest '$CandidateManifestPath' does not exist." }
    }
    try { $m = Get-Content -LiteralPath $CandidateManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { return @{ Ok = $false; Code = "CANDIDATE_INVALID_JSON"; Reason = "Candidate manifest JSON is invalid." } }

    try {
        $rId     = Get-RequiredTypedProperty $m "runId" "NonEmptyString"
        $repoSha = Get-RequiredTypedProperty $m "expectedBaselineSha" "NonEmptyString"
        $polSha  = Get-RequiredTypedProperty $m "policySha256" "NonEmptyString"
        $fSt     = Get-RequiredTypedProperty $m "finalStatus" "NonEmptyString"
        $scArr   = @(Get-RequiredTypedProperty $m "scenarios" "Array")
        $dbArr   = @(Get-RequiredTypedProperty $m "databases" "Array")
        $fileArr = @(Get-RequiredTypedProperty $m "files" "Array")
    } catch {
        return @{ Ok = $false; Code = "CANDIDATE_SCHEMA_INVALID"; Reason = $_.Exception.Message }
    }

    if ($rId -cne $TrustedRunId) { return @{ Ok = $false; Code = "CANDIDATE_RUNID_MISMATCH"; Reason = "Candidate runId mismatch." } }
    if ($repoSha -cne $TrustedRepositorySha) { return @{ Ok = $false; Code = "CANDIDATE_REPO_SHA_MISMATCH"; Reason = "Candidate expectedBaselineSha mismatch." } }
    if ($polSha.ToLowerInvariant() -cne $TrustedPolicySha256.ToLowerInvariant()) { return @{ Ok = $false; Code = "CANDIDATE_POLICY_SHA_MISMATCH"; Reason = "Candidate policySha256 mismatch." } }
    if ($fSt -cne "OPERATIONAL_CHECKS_PASSED_PENDING_COMPLETION_RECEIPT") {
        return @{ Ok = $false; Code = "CANDIDATE_STATUS_INVALID"; Reason = "Candidate finalStatus must be OPERATIONAL_CHECKS_PASSED_PENDING_COMPLETION_RECEIPT (got '$fSt')." }
    }
    if ($scArr.Count -eq 0 -or $dbArr.Count -eq 0 -or $fileArr.Count -eq 0) {
        return @{ Ok = $false; Code = "CANDIDATE_EMPTY_RESOURCES"; Reason = "Candidate manifest must contain non-empty scenarios, databases, and files arrays." }
    }

    # Validate every scenario inside Candidate Manifest (no duplicates, valid states, required == PASS, exact match vs frozen registry)
    $seenSc = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    $candScById = @{}
    foreach ($sc in $scArr) {
        try {
            $sid = Get-RequiredTypedProperty $sc "id" "NonEmptyString"
            $sst = Get-RequiredTypedProperty $sc "status" "NonEmptyString"
            $sreq = Get-RequiredTypedProperty $sc "required" "Boolean"
        } catch {
            return @{ Ok = $false; Code = "CANDIDATE_SCENARIO_INVALID"; Reason = "Candidate scenario entry invalid: $($_.Exception.Message)" }
        }
        if (-not $seenSc.Add($sid)) {
            return @{ Ok = $false; Code = "CANDIDATE_SCENARIO_DUPLICATE"; Reason = "Duplicate scenario ID '$sid' in Candidate Manifest." }
        }
        if ($script:ValidScenarioStates -notcontains $sst) {
            return @{ Ok = $false; Code = "CANDIDATE_SCENARIO_BAD_STATE"; Reason = "Invalid scenario status '$sst' for '$sid' in Candidate Manifest." }
        }
        if ($sreq -and $sst -cne "PASS") {
            return @{ Ok = $false; Code = "CANDIDATE_REQUIRED_SCENARIO_NOT_PASS"; Reason = "Required scenario '$sid' has status '$sst' in Candidate Manifest." }
        }
        $candScById[$sid] = @{ status = $sst; required = $sreq }
    }
    if ($ExpectedRequiredScenarioIds.Count -gt 0) {
        $expReq = @($ExpectedRequiredScenarioIds | Sort-Object -Unique)
        $candReq = @($candScById.Keys | Where-Object { $candScById[$_].required -eq $true } | Sort-Object -Unique)
        if (@($expReq | Where-Object { $candReq -notcontains $_ }).Count -gt 0 -or @($candReq | Where-Object { $expReq -notcontains $_ }).Count -gt 0) {
            return @{ Ok = $false; Code = "CANDIDATE_SCENARIO_SET_MISMATCH"; Reason = "Candidate Manifest required scenarios do not match trusted required scenario set." }
        }
    }
    if ($ExpectedScenarioRegistry.Count -gt 0) {
        if ($ExpectedScenarioRegistry.Count -ne $scArr.Count) {
            return @{ Ok = $false; Code = "CANDIDATE_REGISTRY_COUNT_MISMATCH"; Reason = "Candidate Manifest scenario count ($($scArr.Count)) != frozen registry ($($ExpectedScenarioRegistry.Count))." }
        }
        foreach ($rs in $ExpectedScenarioRegistry) {
            $rid = [string]$rs.id
            if (-not $candScById.ContainsKey($rid)) {
                return @{ Ok = $false; Code = "CANDIDATE_REGISTRY_ID_MISSING"; Reason = "Scenario '$rid' from frozen registry missing in Candidate Manifest." }
            }
            if ($candScById[$rid].status -cne [string]$rs.status -or $candScById[$rid].required -ne [bool]$rs.required) {
                return @{ Ok = $false; Code = "CANDIDATE_REGISTRY_DIVERGENCE"; Reason = "Candidate Manifest scenario '$rid' diverges from frozen scenario-registry.json." }
            }
        }
    }

    # POSITIVE Allowlists for final DB and file states (missing/unknown states are REJECTED)
    $allowedFinalDbStates = @("Cleaned", "PreservedForInvestigation")
    foreach ($db in $dbArr) {
        try {
            $dbName = Get-RequiredTypedProperty $db "databaseName" "NonEmptyString"
            $dbState = Get-RequiredTypedProperty $db "resourceState" "NonEmptyString"
        } catch {
            return @{ Ok = $false; Code = "CANDIDATE_DB_SCHEMA_INVALID"; Reason = "Candidate database entry invalid: $($_.Exception.Message)" }
        }
        if ($allowedFinalDbStates -notcontains $dbState) {
            return @{ Ok = $false; Code = "CANDIDATE_BAD_DB_STATE"; Reason = "Database '$dbName' final state '$dbState' is not in positive allowlist ($($allowedFinalDbStates -join ', '))." }
        }
        if ($dbState -ceq "PreservedForInvestigation") {
            $isSent = ($null -ne $db.PSObject.Properties["isSentinel"] -and $db.isSentinel -eq $true)
            if (-not $isSent) {
                return @{ Ok = $false; Code = "CANDIDATE_NON_SENTINEL_PRESERVED"; Reason = "Non-sentinel database '$dbName' was left PreservedForInvestigation." }
            }
        }
    }
    $allowedFinalFileStates = @("Cleaned")
    foreach ($fl in $fileArr) {
        try {
            $flPath = Get-RequiredTypedProperty $fl "relativePath" "NonEmptyString"
            $flState = Get-RequiredTypedProperty $fl "resourceState" "NonEmptyString"
        } catch {
            return @{ Ok = $false; Code = "CANDIDATE_FILE_SCHEMA_INVALID"; Reason = "Candidate file entry invalid: $($_.Exception.Message)" }
        }
        if ($allowedFinalFileStates -notcontains $flState) {
            return @{ Ok = $false; Code = "CANDIDATE_BAD_FILE_STATE"; Reason = "File '$flPath' final state '$flState' is not in positive allowlist ($($allowedFinalFileStates -join ', '))." }
        }
    }
    if ($null -eq $ExpectedDatabaseResourceIds -or $ExpectedDatabaseResourceIds.Count -eq 0) {
        return @{ Ok = $false; Code = "CANDIDATE_EXPECTED_DB_SET_EMPTY"; Reason = "ExpectedDatabaseResourceIds is mandatory and cannot be empty." }
    }
    if ($null -eq $ExpectedFileResourceIds -or $ExpectedFileResourceIds.Count -eq 0) {
        return @{ Ok = $false; Code = "CANDIDATE_EXPECTED_FILE_SET_EMPTY"; Reason = "ExpectedFileResourceIds is mandatory and cannot be empty." }
    }
    if ($ExpectedDatabaseResourceIds.Count -gt 0) {
        $candDbIds = @($dbArr | ForEach-Object { [string]$_.resourceId })
        try { [void](Assert-ExactStringSet -Expected $ExpectedDatabaseResourceIds -Actual $candDbIds -SetName "CandidateDatabases") }
        catch { return @{ Ok = $false; Code = "CANDIDATE_DB_SET_MISMATCH"; Reason = $_.Exception.Message } }
    }
    if ($ExpectedFileResourceIds.Count -gt 0) {
        $candFileIds = @($fileArr | ForEach-Object { [string]$_.resourceId })
        try { [void](Assert-ExactStringSet -Expected $ExpectedFileResourceIds -Actual $candFileIds -SetName "CandidateFiles") }
        catch { return @{ Ok = $false; Code = "CANDIDATE_FILE_SET_MISMATCH"; Reason = $_.Exception.Message } }
    }
    return @{ Ok = $true; Code = "CANDIDATE_VALID"; Manifest = $m }
}

function Test-JournalIntegrity {
    param(
        [Parameter(Mandatory = $true)][string]$JournalPath,
        [Parameter(Mandatory = $true)][string]$ExpectedRunId,
        [string]$ExpectedEvidenceRoot = "",
        [switch]$ValidateEvidenceFiles
    )
    if ($ValidateEvidenceFiles -and [string]::IsNullOrWhiteSpace($ExpectedEvidenceRoot)) {
        return @{ Ok = $false; Reason = "ExpectedEvidenceRoot is mandatory when ValidateEvidenceFiles is enabled." }
    }
    if (-not (Test-Path -LiteralPath $JournalPath -PathType Leaf)) {
        return @{ Ok = $false; Reason = "Journal file '$JournalPath' does not exist." }
    }
    $lines = @(Get-Content -LiteralPath $JournalPath -Encoding UTF8)
    if ($lines.Count -eq 0) {
        return @{ Ok = $false; Reason = "Journal file '$JournalPath' is empty." }
    }
    $seenIds = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    $lastStateByResource = @{}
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
        if ($script:AllowedJournalResourceTypes -notcontains [string]$obj.resourceType) {
            return @{ Ok = $false; Reason = "Unknown journal resourceType '$($obj.resourceType)' at journal line $lineNo." }
        }
        $prevSt = [string]$obj.previousState
        $newSt = [string]$obj.newState
        $resKey = "$($obj.runId.Length):$($obj.runId)|$($obj.resourceType.Length):$($obj.resourceType)|$($obj.resourceId.Length):$($obj.resourceId)"
        if (-not $lastStateByResource.ContainsKey($resKey)) {
            $allowedInit = $script:AllowedJournalInitialStates[[string]$obj.resourceType]
            if ($null -eq $allowedInit -or $allowedInit -notcontains $prevSt) {
                return @{ Ok = $false; Reason = "Invalid initial state '$prevSt' for resourceType '$($obj.resourceType)' at journal line $lineNo." }
            }
        } elseif ($lastStateByResource[$resKey] -cne $prevSt) {
            return @{ Ok = $false; Reason = "State discontinuity for '$resKey' at journal line $lineNo (previous event ended in '$($lastStateByResource[$resKey])', current starts from '$prevSt')." }
        }
        if ($obj.resourceType -eq "Database") {
            if (-not $script:AllowedDbTransitions.ContainsKey($prevSt) -or -not $script:AllowedDbTransitions.ContainsKey($newSt)) {
                return @{ Ok = $false; Reason = "Unknown Database state ('$prevSt' -> '$newSt') at journal line $lineNo." }
            }
            if ($prevSt -ne $newSt -and $script:AllowedDbTransitions[$prevSt] -notcontains $newSt) {
                return @{ Ok = $false; Reason = "Illegal Database transition '$prevSt' -> '$newSt' at journal line $lineNo." }
            }
        }
        if ($obj.resourceType -eq "BackupFile" -or $obj.resourceType -eq "TemporaryFile") {
            if (-not $script:AllowedFileTransitions.ContainsKey($prevSt) -or -not $script:AllowedFileTransitions.ContainsKey($newSt)) {
                return @{ Ok = $false; Reason = "Unknown BackupFile/TemporaryFile state ('$prevSt' -> '$newSt') at journal line $lineNo." }
            }
            if ($prevSt -ne $newSt -and $script:AllowedFileTransitions[$prevSt] -notcontains $newSt) {
                return @{ Ok = $false; Reason = "Illegal BackupFile/TemporaryFile transition '$prevSt' -> '$newSt' at journal line $lineNo." }
            }
        }
        if ($obj.resourceType -eq "Scenario") {
            if (-not $script:AllowedScenarioTransitions.ContainsKey($prevSt) -or -not $script:AllowedScenarioTransitions.ContainsKey($newSt)) {
                return @{ Ok = $false; Reason = "Unknown Scenario state ('$prevSt' -> '$newSt') at journal line $lineNo." }
            }
            if ($prevSt -ne $newSt -and $script:AllowedScenarioTransitions[$prevSt] -notcontains $newSt) {
                return @{ Ok = $false; Reason = "Illegal Scenario transition '$prevSt' -> '$newSt' at journal line $lineNo." }
            }
        }
        if ($obj.resourceType -in @("Container", "CertificateFixture", "EvidenceArtifact", "System")) {
            if (-not $script:AllowedGenericTransitions.ContainsKey($prevSt) -or -not $script:AllowedGenericTransitions.ContainsKey($newSt)) {
                return @{ Ok = $false; Reason = "Unknown $($obj.resourceType) state ('$prevSt' -> '$newSt') at journal line $lineNo." }
            }
            if ($prevSt -ne $newSt -and $script:AllowedGenericTransitions[$prevSt] -notcontains $newSt) {
                return @{ Ok = $false; Reason = "Illegal $($obj.resourceType) transition '$prevSt' -> '$newSt' at journal line $lineNo." }
            }
        }
        $evRefRaw = if ($null -ne $obj.PSObject.Properties["evidenceRef"]) { [string]$obj.evidenceRef } else { "" }
        $evShaRaw = if ($null -ne $obj.PSObject.Properties["evidenceSha256"]) { [string]$obj.evidenceSha256 } else { "" }
        if ($ValidateEvidenceFiles -and ($script:MandatoryEvidenceEventTypes -contains [string]$obj.eventType)) {
            if ([string]::IsNullOrWhiteSpace($evRefRaw)) {
                return @{ Ok = $false; Reason = "Mandatory evidenceRef missing for eventType '$($obj.eventType)' at journal line $lineNo." }
            }
            if ($evShaRaw -notmatch '^[0-9a-fA-F]{64}$') {
                return @{ Ok = $false; Reason = "Mandatory 64-hex evidenceSha256 missing/malformed for eventType '$($obj.eventType)' at journal line $lineNo." }
            }
        }
        if ($ValidateEvidenceFiles -and -not [string]::IsNullOrWhiteSpace($evRefRaw)) {
            if ($evRefRaw.StartsWith("\\") -or [System.IO.Path]::IsPathRooted($evRefRaw) -or $evRefRaw -match '^[A-Za-z]:') {
                return @{ Ok = $false; Reason = "Evidence reference must be a relative path under ExpectedEvidenceRoot at journal line $lineNo (got '$evRefRaw')." }
            }
            if ($evRefRaw -match '(^|[\\/])\.\.([\\/]|$)') {
                return @{ Ok = $false; Reason = "Evidence path traversal rejected at journal line $lineNo." }
            }
            $rootFull = [System.IO.Path]::GetFullPath($ExpectedEvidenceRoot).TrimEnd('\', '/')
            $rootSafe = Test-SafeBackupPath -ApprovedRoot (Split-Path -Parent $rootFull) -CandidatePath $rootFull -IsLinuxPath $false
            if (-not $rootSafe.Ok) {
                return @{ Ok = $false; Reason = "ExpectedEvidenceRoot failed reparse-point check at journal line ${lineNo}: $($rootSafe.Reason)" }
            }
            $candidateSafe = Test-SafeBackupPath -ApprovedRoot $rootFull -CandidatePath (Join-Path $rootFull $evRefRaw) -IsLinuxPath $false
            if (-not $candidateSafe.Ok) {
                return @{ Ok = $false; Reason = "Evidence path '$evRefRaw' failed containment/reparse-point check at journal line ${lineNo}: $($candidateSafe.Reason)" }
            }
            $evRef = $candidateSafe.CanonicalPath
            if (-not (Test-Path -LiteralPath $evRef -PathType Leaf)) {
                return @{ Ok = $false; Reason = "Referenced evidence file '$evRef' at journal line $lineNo does not exist." }
            }
            if ((Get-Item -LiteralPath $evRef).Length -le 0) {
                return @{ Ok = $false; Reason = "Referenced evidence file '$evRef' at journal line $lineNo is empty." }
            }
            if (-not [string]::IsNullOrWhiteSpace($evShaRaw)) {
                try { [void](Get-VerifiedSha256 -LiteralPath $evRef -ExpectedSha256 $evShaRaw) }
                catch { return @{ Ok = $false; Reason = "Evidence hash mismatch at journal line ${lineNo}: $($_.Exception.Message)" } }
            }
        }
        $lastStateByResource[$resKey] = $newSt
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
        [Parameter(Mandatory = $true)][string]$ScenarioRegistryPath,
        [Parameter(Mandatory = $true)][string]$FinalStatus,
        [Parameter(Mandatory = $true)][string]$RepositorySha,
        [Parameter(Mandatory = $true)][string]$ApprovedPolicySha256,
        [int]$RequiredScenarioCount = 0,
        [int]$PassedScenarioCount = 0,
        [string]$ResourceVerificationResult = "UNKNOWN",
        [string]$CleanupVerificationResult = "UNKNOWN",
        [bool]$DockerIdentityRequired = $false,
        [string]$DockerIdentityResult = "UNKNOWN",
        [bool]$SqlIntegrationExecuted = $false,
        [string]$SqlIntegrationResult = "UNKNOWN"
    )
    if ($FinalStatus -cne "COMPLETED") {
        return @{ Ok = $false; Code = "RECEIPT_FORBIDDEN_FOR_NON_COMPLETED"; Reason = "Completion receipt may only be published for FinalStatus='COMPLETED' (got '$FinalStatus'). Write execution-result.json for non-completed runs." }
    }
    $mHash = Get-FileSha256Hex -FilePath $CandidateManifestPath
    if (-not $mHash.Ok) { return @{ Ok = $false; Code = "CANDIDATE_MISSING"; Reason = "Candidate manifest missing or unreadable: $($mHash.Reason)" } }
    $jHash = Get-FileSha256Hex -FilePath $JournalPath
    if (-not $jHash.Ok) { return @{ Ok = $false; Code = "JOURNAL_MISSING"; Reason = "Journal missing or unreadable: $($jHash.Reason)" } }
    $rHash = Get-FileSha256Hex -FilePath $ScenarioRegistryPath
    if (-not $rHash.Ok) { return @{ Ok = $false; Code = "REGISTRY_MISSING"; Reason = "Scenario registry missing or unreadable: $($rHash.Reason)" } }

    $receipt = [ordered]@{
        schemaVersion              = "3.0"
        artifactType               = "RetailFlow.M03.CompletionReceipt"
        runId                      = $RunId
        repositorySha              = $RepositorySha
        approvedPolicySha256       = $ApprovedPolicySha256.ToLowerInvariant()
        scenarioRegistrySha256     = $rHash.Sha256
        eventJournalSha256         = $jHash.Sha256
        candidateManifestSha256    = $mHash.Sha256
        requiredScenarioCount      = $RequiredScenarioCount
        passedScenarioCount        = $PassedScenarioCount
        resourceVerificationResult = $ResourceVerificationResult
        cleanupVerificationResult  = $CleanupVerificationResult
        dockerIdentityRequired     = $DockerIdentityRequired
        dockerIdentityResult       = $DockerIdentityResult
        sqlIntegrationExecuted     = $SqlIntegrationExecuted
        sqlIntegrationResult       = $SqlIntegrationResult
        finalStatus                = "COMPLETED"
        createdUtc                 = [DateTimeOffset]::UtcNow.ToString("o")
    }
    $pub = Publish-EvidenceAtomicNoOverwrite -DestinationPath $ReceiptPath -EvidenceObject $receipt -RunId $RunId
    if (-not $pub.Ok) { return $pub }
    return @{ Ok = $true; Path = $ReceiptPath; Sha256 = $pub.Sha256; Receipt = $receipt }
}

function Test-CompletionReceipt {
    param(
        [Parameter(Mandatory = $true)][string]$ReceiptPath,
        [Parameter(Mandatory = $true)][string]$ExpectedEvidenceDir,
        [Parameter(Mandatory = $true)][string]$TrustedRunId,
        [Parameter(Mandatory = $true)][string]$TrustedRepositorySha,
        [Parameter(Mandatory = $true)][string]$TrustedPolicySha256,
        [Parameter(Mandatory = $true)][string[]]$ExpectedRequiredScenarioIds,
        [string[]]$ExpectedDatabaseResourceIds = @(),
        [string[]]$ExpectedFileResourceIds = @(),
        [bool]$DockerIdentityRequired = $false,
        [bool]$SqlIntegrationRequired = $true
    )
    if (-not (Test-Path -LiteralPath $ReceiptPath -PathType Leaf)) {
        return @{ Ok = $false; Code = "RECEIPT_MISSING"; Reason = "Completion receipt '$ReceiptPath' does not exist." }
    }
    try { $r = Get-Content -LiteralPath $ReceiptPath -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { return @{ Ok = $false; Code = "RECEIPT_INVALID_JSON"; Reason = "Completion receipt JSON is unreadable or invalid." } }

    try {
        $sv       = Get-RequiredTypedProperty $r "schemaVersion" "NonEmptyString"
        $atype    = Get-RequiredTypedProperty $r "artifactType" "NonEmptyString"
        $rId      = Get-RequiredTypedProperty $r "runId" "NonEmptyString"
        $repoSha  = Get-RequiredTypedProperty $r "repositorySha" "NonEmptyString"
        $polSha   = Get-RequiredTypedProperty $r "approvedPolicySha256" "NonEmptyString"
        $regSha   = Get-RequiredTypedProperty $r "scenarioRegistrySha256" "NonEmptyString"
        $jSha     = Get-RequiredTypedProperty $r "eventJournalSha256" "NonEmptyString"
        $mSha     = Get-RequiredTypedProperty $r "candidateManifestSha256" "NonEmptyString"
        $reqCnt   = Get-RequiredTypedProperty $r "requiredScenarioCount" "Integer"
        $passCnt  = Get-RequiredTypedProperty $r "passedScenarioCount" "Integer"
        $resVer   = Get-RequiredTypedProperty $r "resourceVerificationResult" "NonEmptyString"
        $clnVer   = Get-RequiredTypedProperty $r "cleanupVerificationResult" "NonEmptyString"
        $dckReq   = Get-RequiredTypedProperty $r "dockerIdentityRequired" "Boolean"
        $dckRes   = Get-RequiredTypedProperty $r "dockerIdentityResult" "NonEmptyString"
        $sqlExec  = Get-RequiredTypedProperty $r "sqlIntegrationExecuted" "Boolean"
        $sqlRes   = Get-RequiredTypedProperty $r "sqlIntegrationResult" "NonEmptyString"
        $finalSt  = Get-RequiredTypedProperty $r "finalStatus" "NonEmptyString"
        $cUtc     = Get-TimestampStringProperty $r "createdUtc"
    } catch {
        return @{ Ok = $false; Code = "RECEIPT_SCHEMA_INVALID"; Reason = $_.Exception.Message }
    }

    if ($dckReq -ne $DockerIdentityRequired) {
        return @{ Ok = $false; Code = "RECEIPT_DOCKER_REQUIRED_MISMATCH"; Reason = "Receipt dockerIdentityRequired ($dckReq) != trusted ($DockerIdentityRequired)." }
    }

    if ($sv -cne "3.0" -or $atype -cne "RetailFlow.M03.CompletionReceipt") {
        return @{ Ok = $false; Code = "RECEIPT_TYPE_OR_VERSION_INVALID"; Reason = "Expected schemaVersion=3.0 and artifactType=RetailFlow.M03.CompletionReceipt." }
    }
    if ($rId -cne $TrustedRunId) { return @{ Ok = $false; Code = "RECEIPT_RUNID_MISMATCH"; Reason = "RunId mismatch." } }
    if ($repoSha -cne $TrustedRepositorySha) { return @{ Ok = $false; Code = "RECEIPT_REPO_SHA_MISMATCH"; Reason = "RepositorySha mismatch." } }
    if ($polSha.ToLowerInvariant() -cne $TrustedPolicySha256.ToLowerInvariant()) { return @{ Ok = $false; Code = "RECEIPT_POLICY_SHA_MISMATCH"; Reason = "Policy SHA-256 mismatch." } }
    if (-not (Test-ValidIso8601UtcTimestamp $cUtc)) { return @{ Ok = $false; Code = "RECEIPT_TIMESTAMP_INVALID"; Reason = "Invalid createdUtc." } }
    if ($finalSt -cne "COMPLETED") { return @{ Ok = $false; Code = "RECEIPT_STATUS_NOT_COMPLETED"; Reason = "FinalStatus must be COMPLETED (got '$finalSt')." } }
    if ($resVer -cne "PASS" -or $clnVer -cne "PASS") { return @{ Ok = $false; Code = "RECEIPT_VERIFICATION_NOT_PASS"; Reason = "Resource or cleanup verification did not pass." } }
    if ($DockerIdentityRequired -and $dckRes -cne "PASS") { return @{ Ok = $false; Code = "RECEIPT_DOCKER_NOT_PASS"; Reason = "Docker identity verification did not pass." } }
    if ($SqlIntegrationRequired -and (-not $sqlExec -or $sqlRes -cne "PASS")) { return @{ Ok = $false; Code = "RECEIPT_SQL_NOT_PASS"; Reason = "SQL integration was not executed and passed." } }

    # Fixed safe paths under ExpectedEvidenceDir (never trust paths supplied inside receipt)
    $candPath = Join-Path $ExpectedEvidenceDir "candidate-manifest.json"
    $regPath  = Join-Path $ExpectedEvidenceDir "scenario-registry.json"
    $jPath    = Join-Path $ExpectedEvidenceDir "events.jsonl"
    try {
        [void](Get-VerifiedSha256 -LiteralPath $candPath -ExpectedSha256 $mSha)
        [void](Get-VerifiedSha256 -LiteralPath $regPath  -ExpectedSha256 $regSha)
        [void](Get-VerifiedSha256 -LiteralPath $jPath    -ExpectedSha256 $jSha)
    } catch {
        return @{ Ok = $false; Code = "RECEIPT_HASH_MISMATCH"; Reason = $_.Exception.Message }
    }

    # Exact required scenario set equality against TRUSTED ExpectedRequiredScenarioIds
    try {
        $regParsed = Get-Content -LiteralPath $regPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $regArr = @($regParsed | ForEach-Object { $_ })
        if ($regArr.Count -eq 1 -and $regArr[0] -is [System.Array]) { $regArr = @($regArr[0]) }
    }
    catch { return @{ Ok = $false; Code = "REGISTRY_INVALID_JSON"; Reason = "Frozen scenario-registry.json unreadable." } }

    $seenReg = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    foreach ($sc in $regArr) {
        if (-not $seenReg.Add([string]$sc.id)) {
            return @{ Ok = $false; Code = "REGISTRY_DUPLICATE_ID"; Reason = "Duplicate scenario ID '$($sc.id)'." }
        }
    }
    $expReq = @($ExpectedRequiredScenarioIds | Sort-Object -Unique)
    $obsReq = @($regArr | Where-Object { $_.required -eq $true } | ForEach-Object { [string]$_.id } | Sort-Object -Unique)
    $obsPass = @($regArr | Where-Object { $_.required -eq $true -and [string]$_.status -ceq "PASS" } | ForEach-Object { [string]$_.id } | Sort-Object -Unique)

    $missing = @($expReq | Where-Object { $obsReq -notcontains $_ })
    $unexpected = @($obsReq | Where-Object { $expReq -notcontains $_ })
    $notPassed = @($expReq | Where-Object { $obsPass -notcontains $_ })
    if ($missing.Count -gt 0 -or $unexpected.Count -gt 0 -or $notPassed.Count -gt 0) {
        return @{ Ok = $false; Code = "RECEIPT_SCENARIO_SET_MISMATCH"; Reason = "Required scenario set mismatch (missing=$($missing.Count), unexpected=$($unexpected.Count), notPassed=$($notPassed.Count))." }
    }
    if ($reqCnt -ne $expReq.Count -or $passCnt -ne $expReq.Count) {
        return @{ Ok = $false; Code = "RECEIPT_COUNT_MISMATCH"; Reason = "Scenario count mismatch (expected=$($expReq.Count), req=$reqCnt, pass=$passCnt)." }
    }

    # Validate FULL Candidate Manifest schema, positive allowlists, AND exact match vs external trusted registries
    $candCheck = Test-CandidateManifest -CandidateManifestPath $candPath -TrustedRunId $TrustedRunId -TrustedRepositorySha $TrustedRepositorySha -TrustedPolicySha256 $TrustedPolicySha256 -ExpectedRequiredScenarioIds $ExpectedRequiredScenarioIds -ExpectedScenarioRegistry $regArr -ExpectedDatabaseResourceIds $ExpectedDatabaseResourceIds -ExpectedFileResourceIds $ExpectedFileResourceIds
    if (-not $candCheck.Ok) { return $candCheck }

    $jInt = Test-JournalIntegrity -JournalPath $jPath -ExpectedRunId $TrustedRunId -ExpectedEvidenceRoot $ExpectedEvidenceDir -ValidateEvidenceFiles
    if (-not $jInt.Ok) { return @{ Ok = $false; Code = "JOURNAL_INTEGRITY_FAILED"; Reason = $jInt.Reason } }

    return @{ Ok = $true; Code = "RECEIPT_VERIFIED"; Receipt = $r }
}
