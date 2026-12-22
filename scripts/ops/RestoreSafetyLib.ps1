<#
.SYNOPSIS
    Shared SQL Server Restore Safety, Ownership & Preflight Library (M0.3 Final Remediation).
    Single authoritative source for security-critical helpers reused by both
    Invoke-SqlRestoreDrill.ps1 and Test-SqlRestoreDrillIntegration.ps1.
#>
Set-StrictMode -Version Latest

# --- F-03: Authoritative Environment & Identifier Validation (NO duplicate copies allowed) ---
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

# --- F-05: Unified Encryption Classification (CERTIFICATE only; explicit UnsupportedEncryptor) ---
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

# --- F-06: Shared TLS & Control Database Preflight (NO LocalDev bypass for DisposableIntegration) ---
function Test-SqlConnectionPreflight {
    param(
        [string]$ConnectionString,
        [string]$TargetEnv,
        [bool]$AllowLocalDevInsecure = $false
    )
    if ([string]::IsNullOrWhiteSpace($ConnectionString)) { return @{ Ok = $false; Reason = "Connection string is empty." } }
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

# --- F-01: Ownership-Verified Database Cleanup Gate ---
function Test-DatabaseOwnershipForCleanup {
    param(
        [Parameter(Mandatory = $true)][string]$DatabaseName,
        [Parameter(Mandatory = $true)][string]$AllowedPrefix,
        [Parameter(Mandatory = $true)][string]$ExpectedRunId,
        [Parameter(Mandatory = $true)][string]$ExpectedRole,
        [string]$ObservedRunId = "",
        [string]$ObservedRole = "",
        [string]$ManifestState = "",
        [bool]$IsSentinel = $false
    )
    if ($IsSentinel) { return @{ Ok = $false; Reason = "Refusing to drop collision sentinel '$DatabaseName'." } }
    if (-not $DatabaseName.StartsWith($AllowedPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Database '$DatabaseName' does not match policy prefix '$AllowedPrefix'." }
    }
    if ($ManifestState -notin @("Created", "OwnershipVerified")) {
        return @{ Ok = $false; Reason = "Manifest state '$ManifestState' does not prove run creation/ownership for '$DatabaseName'." }
    }
    if ([string]::IsNullOrWhiteSpace($ObservedRunId) -or $ObservedRunId -ne $ExpectedRunId) {
        return @{ Ok = $false; Reason = "Database ownership marker RunId '$ObservedRunId' does not match expected '$ExpectedRunId'." }
    }
    if ([string]::IsNullOrWhiteSpace($ObservedRole) -or $ObservedRole -ne $ExpectedRole) {
        return @{ Ok = $false; Reason = "Database ownership marker Role '$ObservedRole' does not match expected '$ExpectedRole'." }
    }
    return @{ Ok = $true }
}

# --- F-07: Docker Container Identity Binding ---
function Test-DockerContainerIdentity {
    param(
        [Parameter(Mandatory = $true)]$InspectObj,
        [Parameter(Mandatory = $true)][string]$ExpectedSqlMachineName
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
    if ($img -notmatch 'mssql/server:2022') {
        return @{ Ok = $false; Reason = "Docker image '$img' is not an official SQL Server 2022 image." }
    }
    $cHost = ([string]$InspectObj.Config.Hostname).Trim()
    if ([string]::IsNullOrWhiteSpace($cHost) -or -not [string]::Equals($cHost, $ExpectedSqlMachineName.Trim(), [System.StringComparison]::OrdinalIgnoreCase)) {
        return @{ Ok = $false; Reason = "Container hostname '$cHost' does not match SQL Server MachineName '$ExpectedSqlMachineName'." }
    }
    return @{ Ok = $true; ContainerId = $id; Image = $img; Hostname = $cHost }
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

function Parse-LinuxDfAvailableBytes {
    param([AllowEmptyCollection()][string[]]$DfLines = @())
    if ($null -eq $DfLines -or $DfLines.Count -lt 2) { return @{ Ok = $false; Reason = "df -PB1 output did not contain header + data line." } }
    $tokens = @($DfLines[1].Trim() -split '\s+')
    if ($tokens.Count -lt 6 -or ($tokens[3] -notmatch '^\d+$')) { return @{ Ok = $false; Reason = "Unexpected df -PB1 output format: '$($DfLines[1])'." } }
    return @{ Ok = $true; Filesystem = $tokens[0]; AvailableBytes = [long]$tokens[3]; MountPoint = $tokens[5] }
}
