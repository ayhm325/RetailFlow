<#
.SYNOPSIS
    Shared SQL Server Restore Safety & Preflight Library (M0.3).
    Reused by both Invoke-SqlRestoreDrill.ps1 and Test-SqlRestoreDrillIntegration.ps1
    so security-critical validation logic never diverges.
#>
Set-StrictMode -Version Latest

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

function Normalize-ThumbprintHex {
    param([string]$Value)
    if ([string]::IsNullOrWhiteSpace($Value)) { return "" }
    return ($Value.Trim() -replace '^0x', '' -replace '[^0-9A-Fa-f]', '').ToUpperInvariant()
}

function Test-CertificateThumbprintMatch {
    param(
        [string]$BackupHeaderThumbprint,
        [string]$InstalledCertThumbprint
    )
    $b = Normalize-ThumbprintHex $BackupHeaderThumbprint
    $c = Normalize-ThumbprintHex $InstalledCertThumbprint
    if ([string]::IsNullOrWhiteSpace($b) -or [string]::IsNullOrWhiteSpace($c)) {
        return @{ Ok = $false; Reason = "Backup or certificate thumbprint is empty." }
    }
    if ($b -ne $c) {
        return @{ Ok = $false; Reason = "Certificate thumbprint mismatch (installed cert does not match backup EncryptorThumbprint)." }
    }
    return @{ Ok = $true; Thumbprint = $c }
}

function Test-SqlServer2022Version {
    param([string]$ProductVersion)
    if ([string]::IsNullOrWhiteSpace($ProductVersion)) {
        return @{ Ok = $false; Reason = "ProductVersion is empty." }
    }
    $parts = $ProductVersion.Trim().Split('.')
    if ($parts.Count -lt 1 -or ($parts[0] -notmatch '^\d+$')) {
        return @{ Ok = $false; Reason = "Malformed ProductVersion '$ProductVersion'." }
    }
    if ([int]$parts[0] -ne 16) {
        return @{ Ok = $false; Reason = "Expected SQL Server 2022 (major version 16), observed '$ProductVersion'." }
    }
    return @{ Ok = $true; MajorVersion = 16; ProductVersion = $ProductVersion.Trim() }
}

function Test-CertificatePrivateKeyState {
    param(
        [string]$PvtKeyEncryptionType,
        [string]$PvtKeyEncryptionTypeDesc
    )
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

function Parse-LinuxDfAvailableBytes {
    param([AllowEmptyCollection()][string[]]$DfLines = @())
    if ($null -eq $DfLines -or $DfLines.Count -lt 2) {
        return @{ Ok = $false; Reason = "df -PB1 output did not contain header + data line." }
    }
    $tokens = @($DfLines[1].Trim() -split '\s+')
    if ($tokens.Count -lt 6 -or ($tokens[3] -notmatch '^\d+$')) {
        return @{ Ok = $false; Reason = "Unexpected df -PB1 output format: '$($DfLines[1])'." }
    }
    return @{ Ok = $true; Filesystem = $tokens[0]; AvailableBytes = [long]$tokens[3]; MountPoint = $tokens[5] }
}
