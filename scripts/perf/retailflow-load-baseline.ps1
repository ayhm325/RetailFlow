<#
.SYNOPSIS
Bounded, sequential HTTP catalog baseline runner for RetailFlow (WP-02D-R3 / GAP-018).

.DESCRIPTION
Measures GET /api/stores/{slug}/catalog/products against an isolated local loopback target
or an explicitly approved HTTPS non-loopback staging target.
Compatible with Windows PowerShell 5.1 (.NET Framework 4.x). Never run against production or shared databases.
Uses a single reused System.Net.Http.HttpClient with AllowAutoRedirect = $false and default TLS certificate validation.
ResponseDurationMs measures from request start until complete bounded body receipt (ResponseHeadersRead + stream read).
ValidationDurationMs measures local UTF-8 decoding, JSON parsing, and CatalogProductsResponse/DTO schema validation separately.
Percentiles use Nearest-Rank: sorted[ceil((p / 100) * n) - 1] over successful measured samples only.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)][string]$BaseUrl,
    [Parameter(Mandatory = $false)][string]$StoreSlug,
    [ValidateRange(1, 500)][int]$RequestCount = 20,
    [ValidateRange(0, 20)][int]$WarmupCount = 2,
    [ValidateRange(1, 120)][int]$TimeoutSeconds = 10,
    [ValidateRange(1, 300)][int]$MaxDurationSeconds = 30,
    [ValidateRange(1024, 10485760)][int]$MaxResponseBytes = 5242880,
    [ValidateRange(1, 100000)][int]$Page = 1,
    [ValidateRange(1, 50)][int]$PageSize = 20,
    [string]$Sort = '',
    [string[]]$ApprovedHosts = @(),
    [string[]]$BlockedHosts = @(),
    [switch]$AllowNonLoopbackTarget,
    [string]$OutputPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Net.Http

$script:AllowedSorts = @(
    'newest',
    'price_asc',
    'price_desc',
    'name_asc',
    'name_desc',
    'popular',
    'discount',
    'random'
)

$script:StrictUtf8Encoding = [System.Text.UTF8Encoding]::new($false, $true)
$script:RedirectStatusCodes = @(301, 302, 303, 307, 308)

function Build-CatalogProductsUri {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$BaseUrl,
        [Parameter(Mandatory = $true)][string]$StoreSlug,
        [int]$Page = 1,
        [int]$PageSize = 20,
        [string]$Sort = ''
    )

    if ([string]::IsNullOrWhiteSpace($BaseUrl)) {
        throw 'BaseUrl must not be empty.'
    }

    $trimmedBase = $BaseUrl.Trim()
    $parsedBase = $null
    if (-not [Uri]::TryCreate($trimmedBase, [UriKind]::Absolute, [ref]$parsedBase)) {
        throw 'Invalid BaseUrl: expected an absolute http or https URI.'
    }
    if ($parsedBase.Scheme -notin @('http', 'https')) {
        throw 'Invalid BaseUrl: only http or https schemes are allowed.'
    }
    if (-not [string]::IsNullOrEmpty($parsedBase.UserInfo)) {
        throw 'Invalid BaseUrl: embedded credentials are not allowed.'
    }
    if (-not [string]::IsNullOrEmpty($parsedBase.Query)) {
        throw 'Invalid BaseUrl: query strings are not allowed.'
    }
    if (-not [string]::IsNullOrEmpty($parsedBase.Fragment)) {
        throw 'Invalid BaseUrl: fragments are not allowed.'
    }

    if ([string]::IsNullOrWhiteSpace($StoreSlug)) {
        throw 'Invalid StoreSlug: value must not be empty.'
    }
    $trimmedSlug = $StoreSlug.Trim()
    # Store.NormalizeSlug trims/lowercases and StoreConfiguration defines HasMaxLength(100).
    # Reject route-boundary delimiters, dot-only segments, percent-encoded slashes, and control chars.
    if ($trimmedSlug.Length -gt 100) {
        throw 'Invalid StoreSlug: length must not exceed 100 characters.'
    }
    if ($trimmedSlug -eq '.' -or $trimmedSlug -eq '..') {
        throw 'Invalid StoreSlug: dot-only path segments are not allowed.'
    }
    if ($trimmedSlug -match '[/\\?#\x00-\x1F\x7F]' -or $trimmedSlug -match '(?i)%2f|%5c') {
        throw 'Invalid StoreSlug: route delimiters, encoded slashes, and control characters are not allowed.'
    }

    if ($Page -lt 1) {
        throw 'Invalid Page: must be greater than or equal to 1.'
    }
    if ($PageSize -lt 1 -or $PageSize -gt 50) {
        throw 'Invalid PageSize: must be between 1 and 50.'
    }

    $queryParts = @(
        "page=$([Uri]::EscapeDataString($Page.ToString([System.Globalization.CultureInfo]::InvariantCulture)))",
        "pageSize=$([Uri]::EscapeDataString($PageSize.ToString([System.Globalization.CultureInfo]::InvariantCulture)))"
    )

    if (-not [string]::IsNullOrWhiteSpace($Sort)) {
        $normalizedSort = $Sort.Trim().ToLowerInvariant()
        if ($script:AllowedSorts -notcontains $normalizedSort) {
            throw "Invalid Sort: allowed values are $($script:AllowedSorts -join ', ')."
        }
        $queryParts += "sort=$([Uri]::EscapeDataString($normalizedSort))"
    }

    $encodedSlug = [Uri]::EscapeDataString($trimmedSlug)
    $origin = $parsedBase.GetLeftPart([UriPartial]::Authority)
    $basePath = $parsedBase.AbsolutePath.TrimEnd('/')
    $fullUri = "$origin$basePath/api/stores/$encodedSlug/catalog/products?$($queryParts -join '&')"

    return [Uri]::new($fullUri, [UriKind]::Absolute)
}

function Test-IsLoopbackHost {
    param([Parameter(Mandatory = $true)][string]$HostName)

    $normalized = $HostName.Trim().Trim('[', ']').ToLowerInvariant()
    if ($normalized -eq 'localhost') { return $true }

    $ip = $null
    if ([System.Net.IPAddress]::TryParse($normalized, [ref]$ip)) {
        return [System.Net.IPAddress]::IsLoopback($ip)
    }
    return $false
}

function Assert-ExactHostnameFormat {
    param(
        [Parameter(Mandatory = $true)][string]$Entry,
        [Parameter(Mandatory = $true)][string]$ParamName
    )

    if ([string]::IsNullOrWhiteSpace($Entry)) {
        throw "$ParamName entries must not be empty."
    }
    if ($Entry.Contains('*') -or $Entry.Contains('?') -or $Entry.Contains('/') -or $Entry.Contains(':')) {
        throw "$ParamName entries must be exact hostnames without wildcards, schemes, paths, or ports."
    }
    return $Entry.Trim().Trim('[', ']').ToLowerInvariant()
}

function Assert-TargetAuthorized {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][Uri]$Uri,
        [string[]]$ApprovedHosts = @(),
        [string[]]$BlockedHosts = @(),
        [switch]$AllowNonLoopbackTarget
    )

    $hostName = $Uri.Host.Trim().Trim('[', ']').ToLowerInvariant()

    foreach ($blocked in $BlockedHosts) {
        $normBlocked = Assert-ExactHostnameFormat -Entry $blocked -ParamName 'BlockedHosts'
        if ($hostName -eq $normBlocked) {
            throw 'Target host is explicitly blocked by BlockedHosts.'
        }
    }

    if (Test-IsLoopbackHost -HostName $Uri.Host) {
        return 'Loopback'
    }

    if ($Uri.Scheme -ine 'https') {
        throw 'Non-loopback target must use HTTPS.'
    }

    if (-not $AllowNonLoopbackTarget) {
        throw 'Non-loopback target requires explicit -AllowNonLoopbackTarget authorization.'
    }

    $normalizedAllowlist = @()
    foreach ($entry in $ApprovedHosts) {
        $normalizedAllowlist += Assert-ExactHostnameFormat -Entry $entry -ParamName 'ApprovedHosts'
    }

    if ($normalizedAllowlist -notcontains $hostName) {
        throw 'Target host is not in ApprovedHosts.'
    }

    return 'ApprovedNonLoopbackHttps'
}

function Get-SafeDisplayUrl {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][Uri]$Uri
    )

    $portPart = if ($Uri.IsDefaultPort) { '' } else { ":$($Uri.Port)" }
    return "$($Uri.Scheme)://$($Uri.Host)$portPart$($Uri.AbsolutePath)"
}

function Get-SafeBaseUrl {
    param([Parameter(Mandatory = $true)][string]$BaseUrl)

    $parsed = [Uri]::new($BaseUrl.Trim(), [UriKind]::Absolute)
    $origin = $parsed.GetLeftPart([UriPartial]::Authority)
    $basePath = $parsed.AbsolutePath.TrimEnd('/')
    return "$origin$basePath"
}

function Get-NearestRankPercentile {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $false)][AllowEmptyCollection()][double[]]$Values = @(),
        [Parameter(Mandatory = $true)][double]$Percentile
    )

    if ($Percentile -le 0 -or $Percentile -gt 100) {
        throw 'Percentile must be in the range (0, 100].'
    }

    if ($null -eq $Values -or $Values.Count -eq 0) {
        return $null
    }

    foreach ($value in $Values) {
        if ([double]::IsNaN($value) -or [double]::IsInfinity($value)) {
            throw 'All latency values must be finite numbers.'
        }
    }

    $sorted = [double[]]$Values.Clone()
    [Array]::Sort($sorted)

    $rank = [int][Math]::Ceiling(($Percentile / 100.0) * $sorted.Length)
    if ($rank -lt 1) { $rank = 1 }
    if ($rank -gt $sorted.Length) { $rank = $sorted.Length }

    return [double]$sorted[$rank - 1]
}

function Get-LatencyStatistics {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $false)][AllowEmptyCollection()][double[]]$Values = @()
    )

    $count = if ($null -eq $Values) { 0 } else { $Values.Count }
    if ($count -eq 0) {
        return [pscustomobject]@{
            Count                         = 0
            Min                           = $null
            Avg                           = $null
            P50                           = $null
            P95                           = $null
            P99                           = $null
            Max                           = $null
            P50Rank                       = $null
            P95Rank                       = $null
            P99Rank                       = $null
            ObservationsAboveP95          = $null
            ObservationsAboveP99          = $null
            P95SampleWarning              = $true
            P99SampleWarning              = $true
            P99RankUsesMaximumObservation = $true
            SmallSampleWarning            = $true
        }
    }

    foreach ($value in $Values) {
        if ([double]::IsNaN($value) -or [double]::IsInfinity($value)) {
            throw 'All latency values must be finite numbers.'
        }
    }

    $sorted = [double[]]$Values.Clone()
    [Array]::Sort($sorted)
    $n = $sorted.Length

    $sum = 0.0
    foreach ($v in $sorted) { $sum += $v }

    $p50Rank = [Math]::Max(1, [Math]::Min($n, [int][Math]::Ceiling(0.50 * $n)))
    $p95Rank = [Math]::Max(1, [Math]::Min($n, [int][Math]::Ceiling(0.95 * $n)))
    $p99Rank = [Math]::Max(1, [Math]::Min($n, [int][Math]::Ceiling(0.99 * $n)))

    $p95UsesMax = ($p95Rank -eq $n)
    $p99UsesMax = ($p99Rank -eq $n)

    return [pscustomobject]@{
        Count                         = $n
        Min                           = [Math]::Round([double]$sorted[0], 3)
        Avg                           = [Math]::Round(($sum / $n), 3)
        P50                           = [Math]::Round([double]$sorted[$p50Rank - 1], 3)
        P95                           = [Math]::Round([double]$sorted[$p95Rank - 1], 3)
        P99                           = [Math]::Round([double]$sorted[$p99Rank - 1], 3)
        Max                           = [Math]::Round([double]$sorted[$n - 1], 3)
        P50Rank                       = $p50Rank
        P95Rank                       = $p95Rank
        P99Rank                       = $p99Rank
        ObservationsAboveP95          = ($n - $p95Rank)
        ObservationsAboveP99          = ($n - $p99Rank)
        # p95 equals the max observation at n <= 19; warn below 20 or when rank hits max.
        P95SampleWarning              = ($n -lt 20 -or $p95UsesMax)
        # Nearest-rank p99 equals max up to n=99 and only has 1 tail point at n=100; caution below 1000.
        P99SampleWarning              = ($n -lt 1000 -or $p99UsesMax)
        P99RankUsesMaximumObservation = $p99UsesMax
        SmallSampleWarning            = ($n -lt 20)
    }
}

function Test-IsJsonMediaType {
    param([string]$MediaType)

    if ([string]::IsNullOrWhiteSpace($MediaType)) { return $false }
    $lower = $MediaType.Trim().ToLowerInvariant()
    return ($lower -eq 'application/json') -or ($lower.EndsWith('+json') -and $lower.StartsWith('application/'))
}

function Test-IsIntegerValue {
    param($Value)

    if ($null -eq $Value) { return $false }
    if ($Value -is [int] -or $Value -is [int16] -or $Value -is [byte]) { return $true }
    if ($Value -is [long]) {
        return ($Value -ge [int]::MinValue -and $Value -le [int]::MaxValue)
    }
    if ($Value -is [double] -or $Value -is [decimal]) {
        $d = [double]$Value
        if ([double]::IsNaN($d) -or [double]::IsInfinity($d)) { return $false }
        if ($d -lt [int]::MinValue -or $d -gt [int]::MaxValue) { return $false }
        return ([Math]::Floor($d) -eq $d)
    }
    return $false
}

function Test-IsFiniteNumber {
    param($Value)

    if ($null -eq $Value) { return $false }
    if ($Value -is [bool]) { return $false }
    if ($Value -is [int] -or $Value -is [long] -or $Value -is [int16] -or $Value -is [byte] -or $Value -is [decimal] -or $Value -is [double] -or $Value -is [single]) {
        $d = [double]$Value
        return (-not [double]::IsNaN($d) -and -not [double]::IsInfinity($d))
    }
    return $false
}

function Test-IsRepresentableDecimal {
    param(
        $Value,
        [switch]$RequireNonNegative
    )

    if ($null -eq $Value -or $Value -is [bool] -or $Value -is [string]) { return $false }
    if (-not ($Value -is [int] -or $Value -is [long] -or $Value -is [int16] -or $Value -is [byte] -or $Value -is [decimal] -or $Value -is [double] -or $Value -is [single])) {
        return $false
    }

    if ($Value -is [double] -or $Value -is [single]) {
        $d = [double]$Value
        if ([double]::IsNaN($d) -or [double]::IsInfinity($d)) { return $false }
    }

    $text = [Convert]::ToString($Value, [System.Globalization.CultureInfo]::InvariantCulture)
    $dec = [decimal]0
    if (-not [decimal]::TryParse($text, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$dec)) {
        return $false
    }
    if ($RequireNonNegative -and $dec -lt 0) {
        return $false
    }
    return $true
}

function Test-IsIsoDateTimeOffsetWithOffset {
    param($Value)

    if ($Value -isnot [string] -or [string]::IsNullOrWhiteSpace($Value)) { return $false }
    # Require anchored ISO-8601 / RFC-3339 timestamp with explicit UTC 'Z' or numeric offset.
    if ($Value -cnotmatch '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})$') { return $false }
    $dto = [DateTimeOffset]::MinValue
    return [DateTimeOffset]::TryParse($Value, [System.Globalization.CultureInfo]::InvariantCulture, [System.Globalization.DateTimeStyles]::RoundtripKind, [ref]$dto)
}

function Test-IsUtf8CharsetOrMissing {
    param([string]$CharSet)

    if ([string]::IsNullOrWhiteSpace($CharSet)) { return $true }
    $normalized = $CharSet.Trim().Trim('"').ToLowerInvariant()
    return ($normalized -eq 'utf-8')
}

function ConvertFrom-StrictUtf8Bytes {
    param([Parameter(Mandatory = $true)][byte[]]$Bytes)

    # RFC 8259 Section 8.1: JSON implementations must not add a BOM; reject leading UTF-8 BOM.
    if ($Bytes.Length -ge 3 -and $Bytes[0] -eq 0xEF -and $Bytes[1] -eq 0xBB -and $Bytes[2] -eq 0xBF) {
        return [pscustomobject]@{ Ok = $false; Text = $null }
    }

    try {
        $text = $script:StrictUtf8Encoding.GetString($Bytes)
        return [pscustomobject]@{ Ok = $true; Text = $text }
    }
    catch [System.Text.DecoderFallbackException] {
        return [pscustomobject]@{ Ok = $false; Text = $null }
    }
}

function Test-IsGuidString {
    param($Value)

    if ($Value -isnot [string] -or [string]::IsNullOrWhiteSpace($Value)) { return $false }
    $g = [Guid]::Empty
    return [Guid]::TryParse($Value, [ref]$g)
}

function New-OrdinalPropertyMap {
    param([Parameter(Mandatory = $true)][PSCustomObject]$Object)

    $map = [System.Collections.Generic.Dictionary[string, object]]::new([System.StringComparer]::Ordinal)
    foreach ($p in $Object.PSObject.Properties) {
        if ($map.ContainsKey($p.Name)) {
            return $null
        }
        $map[$p.Name] = $p.Value
    }
    return $map
}

function Test-CatalogProductItem {
    param($Item)

    if ($null -eq $Item -or $Item -is [System.Array] -or $Item -isnot [PSCustomObject]) {
        return $false
    }

    $props = New-OrdinalPropertyMap -Object $Item
    if ($null -eq $props) { return $false }

    # ASP.NET Core 10 default System.Text.Json (camelCase, DefaultIgnoreCondition = Never)
    # emits all 17 CatalogProductSummaryDto properties (CatalogContracts.cs:80-85).
    foreach ($req in @(
        'id', 'categoryId', 'categoryName', 'categorySlug', 'name', 'price',
        'currencyCode', 'primaryImageUrl', 'isAvailable', 'brandName', 'brandSlug',
        'regularPrice', 'discountPercent', 'createdAtUtc', 'shortDescription',
        'isFeatured', 'hasVariants'
    )) {
        if (-not $props.ContainsKey($req)) { return $false }
    }

    if (-not (Test-IsGuidString -Value $props['id'])) { return $false }
    if (-not (Test-IsGuidString -Value $props['categoryId'])) { return $false }
    foreach ($s in @('categoryName', 'categorySlug', 'name', 'currencyCode')) {
        if ($props[$s] -isnot [string]) { return $false }
    }
    if (-not (Test-IsRepresentableDecimal -Value $props['price'] -RequireNonNegative)) { return $false }
    foreach ($b in @('isAvailable', 'isFeatured', 'hasVariants')) {
        if ($props[$b] -isnot [bool]) { return $false }
    }

    # Explicit nullable properties: must exist (checked above), may be null, otherwise must match type.
    foreach ($ns in @('primaryImageUrl', 'brandName', 'brandSlug', 'shortDescription')) {
        if ($null -ne $props[$ns] -and $props[$ns] -isnot [string]) { return $false }
    }
    if ($null -ne $props['createdAtUtc'] -and -not (Test-IsIsoDateTimeOffsetWithOffset -Value $props['createdAtUtc'])) { return $false }
    foreach ($nn in @('regularPrice', 'discountPercent')) {
        if ($null -ne $props[$nn] -and -not (Test-IsRepresentableDecimal -Value $props[$nn] -RequireNonNegative)) { return $false }
    }

    return $true
}

function Test-CatalogProductsJson {
    [CmdletBinding()]
    param(
        [AllowEmptyString()][string]$Json,
        [int]$ExpectedPage = 0,
        [int]$ExpectedPageSize = 0
    )

    if ([string]::IsNullOrWhiteSpace($Json)) {
        return 'InvalidJson'
    }

    $parsed = $null
    try {
        $parsed = ConvertFrom-Json -InputObject $Json -ErrorAction Stop
    }
    catch {
        return 'InvalidJson'
    }

    if ($null -eq $parsed -or $parsed -is [System.Array] -or $parsed -isnot [PSCustomObject]) {
        return 'InvalidSchema'
    }

    $envelope = New-OrdinalPropertyMap -Object $parsed
    if ($null -eq $envelope) { return 'InvalidSchema' }
    foreach ($required in @('page', 'pageSize', 'totalCount', 'totalPages', 'items')) {
        if (-not $envelope.ContainsKey($required)) { return 'InvalidSchema' }
    }

    $rawPage = $envelope['page']
    $rawPageSize = $envelope['pageSize']
    $rawTotalCount = $envelope['totalCount']
    $rawTotalPages = $envelope['totalPages']
    $rawItems = $envelope['items']

    if (-not (Test-IsIntegerValue -Value $rawPage)) { return 'InvalidSchema' }
    if (-not (Test-IsIntegerValue -Value $rawPageSize)) { return 'InvalidSchema' }
    if (-not (Test-IsIntegerValue -Value $rawTotalCount)) { return 'InvalidSchema' }
    if (-not (Test-IsIntegerValue -Value $rawTotalPages)) { return 'InvalidSchema' }

    $pageVal = [int]$rawPage
    $pageSizeVal = [int]$rawPageSize
    $totalCountVal = [int]$rawTotalCount
    $totalPagesVal = [int]$rawTotalPages

    if ($pageVal -lt 1 -or $pageSizeVal -lt 1 -or $pageSizeVal -gt 50 -or $totalCountVal -lt 0 -or $totalPagesVal -lt 0) {
        return 'InvalidSchema'
    }
    if ($ExpectedPage -gt 0 -and $pageVal -ne $ExpectedPage) { return 'InvalidSchema' }
    if ($ExpectedPageSize -gt 0 -and $pageSizeVal -ne $ExpectedPageSize) { return 'InvalidSchema' }

    $expectedTotalPages = if ($totalCountVal -eq 0) { 0 } else { [int][Math]::Ceiling($totalCountVal / [double]$pageSizeVal) }
    if ($totalPagesVal -ne $expectedTotalPages) { return 'InvalidSchema' }

    if ($null -eq $rawItems -or $rawItems -isnot [System.Array]) {
        return 'InvalidSchema'
    }
    if ($rawItems.Length -gt $pageSizeVal) { return 'InvalidSchema' }

    foreach ($item in $rawItems) {
        if (-not (Test-CatalogProductItem -Item $item)) { return 'InvalidSchema' }
    }

    return 'Success'
}

function Get-NetworkFailureCategory {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][System.Exception]$Exception,
        [bool]$IsGlobalDeadlineExceeded = $false
    )

    $current = $Exception
    while ($null -ne $current) {
        if ($current -is [System.Threading.Tasks.TaskCanceledException] -or $current -is [System.OperationCanceledException]) {
            if ($IsGlobalDeadlineExceeded) { return 'RunDeadlineExceeded' }
            return 'RequestTimeout'
        }
        if ($current -is [System.Security.Authentication.AuthenticationException]) { return 'TlsError' }
        if ($current -is [System.Net.WebException]) {
            switch ($current.Status) {
                'NameResolutionFailure' { return 'DnsError' }
                'TrustFailure' { return 'TlsError' }
                'SecureChannelFailure' { return 'TlsError' }
                'ConnectFailure' { return 'ConnectionError' }
                'Timeout' {
                    if ($IsGlobalDeadlineExceeded) { return 'RunDeadlineExceeded' }
                    return 'RequestTimeout'
                }
            }
        }
        if ($current -is [System.Net.Sockets.SocketException]) {
            switch ($current.SocketErrorCode) {
                'HostNotFound' { return 'DnsError' }
                'TryAgain' { return 'DnsError' }
                'NoData' { return 'DnsError' }
                'ConnectionRefused' { return 'ConnectionError' }
                'ConnectionReset' { return 'ConnectionError' }
                'NetworkUnreachable' { return 'ConnectionError' }
                'HostUnreachable' { return 'ConnectionError' }
                'TimedOut' {
                    if ($IsGlobalDeadlineExceeded) { return 'RunDeadlineExceeded' }
                    return 'RequestTimeout'
                }
            }
        }
        $current = $current.InnerException
    }

    return 'NetworkError'
}

function Add-Count {
    param(
        [Parameter(Mandatory = $true)][hashtable]$Map,
        [Parameter(Mandatory = $true)][string]$Key
    )

    if ($Map.ContainsKey($Key)) { $Map[$Key] = [int]$Map[$Key] + 1 }
    else { $Map[$Key] = 1 }
}

function Read-BoundedResponseBytes {
    param(
        [Parameter(Mandatory = $true)][System.Net.Http.HttpContent]$Content,
        [Parameter(Mandatory = $true)][int]$MaxResponseBytes,
        [Parameter(Mandatory = $true)][System.Threading.CancellationToken]$CancellationToken,
        [double]$MaxReadDurationMs = 0
    )

    if ($null -ne $Content.Headers -and $null -ne $Content.Headers.ContentLength -and $Content.Headers.ContentLength -gt $MaxResponseBytes) {
        return [pscustomobject]@{ Category = 'ResponseTooLarge'; Bytes = $null }
    }

    $stream = $null
    $bufferStream = $null
    $readWatch = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        $stream = $Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        $bufferStream = [System.IO.MemoryStream]::new()
        $chunk = New-Object byte[] 8192
        $totalRead = 0
        $useSyncReadTimeout = ($stream.CanTimeout -and $MaxReadDurationMs -gt 0)

        while ($true) {
            $CancellationToken.ThrowIfCancellationRequested()
            if ($useSyncReadTimeout) {
                $remainingMs = $MaxReadDurationMs - $readWatch.Elapsed.TotalMilliseconds
                if ($remainingMs -le 0) {
                    throw [System.OperationCanceledException]::new('Response body read exceeded timeout.', $CancellationToken)
                }
                # On .NET Framework 4.x (Windows PowerShell 5.1), ReadAsync ignores CancellationToken
                # on ConnectStream and disposing the stream with a pending ReadAsync blocks ~500ms in
                # ConnectStream.Close(timeout). Synchronous Read with ReadTimeout aborts cleanly
                # with ~3ms disposal and zero abandoned async tasks.
                $stream.ReadTimeout = [Math]::Max(1, [int][Math]::Ceiling($remainingMs))
                $read = $stream.Read($chunk, 0, $chunk.Length)
            }
            else {
                $readTask = $stream.ReadAsync($chunk, 0, $chunk.Length, $CancellationToken)
                $readTask.Wait($CancellationToken)
                $read = $readTask.Result
            }
            if ($read -le 0) { break }
            $totalRead += $read
            if ($totalRead -gt $MaxResponseBytes) {
                return [pscustomobject]@{ Category = 'ResponseTooLarge'; Bytes = $null }
            }
            $bufferStream.Write($chunk, 0, $read)
        }

        return [pscustomobject]@{ Category = 'Ok'; Bytes = $bufferStream.ToArray() }
    }
    finally {
        $readWatch.Stop()
        if ($null -ne $bufferStream) { $bufferStream.Dispose() }
        if ($null -ne $stream) { $stream.Dispose() }
    }
}

function Get-RedirectDiagnosticInfo {
    param(
        [Parameter(Mandatory = $true)][int]$StatusCode,
        [Parameter(Mandatory = $true)][System.Net.Http.Headers.HttpResponseHeaders]$Headers,
        [Parameter(Mandatory = $true)][Uri]$TargetUri
    )

    try {
        # On .NET Framework 4.x, typed Headers.Location returns $null for malformed raw values,
        # whereas TryGetValues still reports the header's presence.
        $rawValues = $null
        $hasHeader = $Headers.TryGetValues('Location', [ref]$rawValues)
        if (-not $hasHeader) {
            return [pscustomobject]@{
                StatusCode     = $StatusCode
                Classification = 'MissingLocation'
                TargetScheme   = ''
                TargetHost     = '<missing>'
                TargetPort     = $null
            }
        }

        $valuesArray = @($rawValues)
        if ($valuesArray.Count -ne 1 -or [string]::IsNullOrWhiteSpace($valuesArray[0])) {
            return [pscustomobject]@{
                StatusCode     = $StatusCode
                Classification = 'MalformedLocation'
                TargetScheme   = ''
                TargetHost     = '<malformed>'
                TargetPort     = $null
            }
        }

        $resolvedRedirect = $null
        $rawLocation = $valuesArray[0].Trim()
        if (-not [Uri]::TryCreate($TargetUri, $rawLocation, [ref]$resolvedRedirect) -or $null -eq $resolvedRedirect) {
            return [pscustomobject]@{
                StatusCode     = $StatusCode
                Classification = 'MalformedLocation'
                TargetScheme   = ''
                TargetHost     = '<malformed>'
                TargetPort     = $null
            }
        }

        if ($resolvedRedirect.Host -ine $TargetUri.Host -or $resolvedRedirect.Scheme -ine $TargetUri.Scheme -or $resolvedRedirect.Port -ne $TargetUri.Port) {
            return [pscustomobject]@{
                StatusCode     = $StatusCode
                Classification = 'CrossOrigin'
                TargetScheme   = $resolvedRedirect.Scheme
                TargetHost     = $resolvedRedirect.Host
                TargetPort     = $resolvedRedirect.Port
            }
        }

        return $null
    }
    catch {
        return [pscustomobject]@{
            StatusCode     = $StatusCode
            Classification = 'MalformedLocation'
            TargetScheme   = ''
            TargetHost     = '<malformed>'
            TargetPort     = $null
        }
    }
}

function Invoke-SingleCatalogRequest {
    param(
        [Parameter(Mandatory = $true)][System.Net.Http.HttpClient]$Client,
        [Parameter(Mandatory = $true)][Uri]$TargetUri,
        [Parameter(Mandatory = $true)][int]$TimeoutSeconds,
        [Parameter(Mandatory = $true)][int]$MaxResponseBytes,
        [Parameter(Mandatory = $true)][int]$ExpectedPage,
        [Parameter(Mandatory = $true)][int]$ExpectedPageSize,
        [Parameter(Mandatory = $true)][System.Threading.CancellationTokenSource]$GlobalCts,
        [System.Diagnostics.Stopwatch]$RunWatch = $null,
        [double]$MaxRunDurationMs = 0,
        [scriptblock]$CatalogProductsValidator = $null
    )

    $requestCts = $null
    $linkedCts = $null
    $response = $null
    $statusCode = $null
    $mediaType = ''
    $charSet = ''
    $category = 'NetworkError'
    $redirectInfo = $null
    $bodyBytes = $null
    $tighterDeadlineIsGlobal = $false
    $cycleWatch = [System.Diagnostics.Stopwatch]::StartNew()
    $responseWatch = [System.Diagnostics.Stopwatch]::StartNew()
    $validationMs = 0.0

    try {
        $requestCts = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds($TimeoutSeconds))
        $linkedCts = [System.Threading.CancellationTokenSource]::CreateLinkedTokenSource($GlobalCts.Token, $requestCts.Token)

        $response = $Client.GetAsync($TargetUri, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead, $linkedCts.Token).GetAwaiter().GetResult()
        $statusCode = [int]$response.StatusCode

        if ($null -ne $response.Content -and $null -ne $response.Content.Headers -and $null -ne $response.Content.Headers.ContentType) {
            $mediaType = [string]$response.Content.Headers.ContentType.MediaType
            $charSet = [string]$response.Content.Headers.ContentType.CharSet
        }

        if ($script:RedirectStatusCodes -contains $statusCode) {
            $category = 'Redirect'
            $redirectInfo = Get-RedirectDiagnosticInfo -StatusCode $statusCode -Headers $response.Headers -TargetUri $TargetUri
        }
        elseif ($statusCode -eq 304) {
            $category = 'NotModified'
        }
        elseif ($statusCode -ge 300 -and $statusCode -le 399) {
            $category = 'Unexpected3xx'
        }
        elseif ($statusCode -eq 429) {
            $category = 'RateLimited'
        }
        elseif ($statusCode -ge 400 -and $statusCode -le 499) {
            $category = 'ClientError'
        }
        elseif ($statusCode -ge 500 -and $statusCode -le 599) {
            $category = 'ServerError'
        }
        elseif ($statusCode -ne 200) {
            $category = 'UnexpectedStatus'
        }
        elseif (-not (Test-IsJsonMediaType -MediaType $mediaType)) {
            $category = 'UnexpectedContentType'
        }
        elseif (-not (Test-IsUtf8CharsetOrMissing -CharSet $charSet)) {
            $category = 'InvalidEncoding'
        }
        else {
            $reqRemainingMs = ($TimeoutSeconds * 1000.0) - $cycleWatch.Elapsed.TotalMilliseconds
            $effectiveRemainingMs = $reqRemainingMs
            $hasGlobalBudget = ($null -ne $RunWatch -and $MaxRunDurationMs -gt 0)
            if ($hasGlobalBudget) {
                $globalRemainingMs = $MaxRunDurationMs - $RunWatch.Elapsed.TotalMilliseconds
                if ($globalRemainingMs -le $reqRemainingMs) {
                    $tighterDeadlineIsGlobal = $true
                    $effectiveRemainingMs = $globalRemainingMs
                }
            }
            if ($effectiveRemainingMs -le 0) {
                $isGlobalExpired = ($GlobalCts.IsCancellationRequested -or ($hasGlobalBudget -and $RunWatch.Elapsed.TotalMilliseconds -ge $MaxRunDurationMs))
                $category = if ($isGlobalExpired -or $tighterDeadlineIsGlobal) { 'RunDeadlineExceeded' } else { 'RequestTimeout' }
            }
            else {
                $readResult = Read-BoundedResponseBytes -Content $response.Content -MaxResponseBytes $MaxResponseBytes -CancellationToken $linkedCts.Token -MaxReadDurationMs $effectiveRemainingMs
                if ($readResult.Category -ne 'Ok') {
                    $category = $readResult.Category
                }
                else {
                    $bodyBytes = $readResult.Bytes
                }
            }
        }
    }
    catch {
        $hasGlobalBudget = ($null -ne $RunWatch -and $MaxRunDurationMs -gt 0)
        $isGlobalExpired = ($GlobalCts.IsCancellationRequested -or ($hasGlobalBudget -and $RunWatch.Elapsed.TotalMilliseconds -ge $MaxRunDurationMs))
        $category = Get-NetworkFailureCategory -Exception $_.Exception -IsGlobalDeadlineExceeded $isGlobalExpired
        if ($category -eq 'RequestTimeout' -and $tighterDeadlineIsGlobal -and ($cycleWatch.Elapsed.TotalMilliseconds -lt ($TimeoutSeconds * 1000.0))) {
            $category = 'RunDeadlineExceeded'
        }
    }
    finally {
        $responseWatch.Stop()
        if ($null -ne $response) { $response.Dispose() }
        if ($null -ne $linkedCts) { $linkedCts.Dispose() }
        if ($null -ne $requestCts) { $requestCts.Dispose() }
    }

    $validationOverranDeadline = $false
    if ($null -ne $bodyBytes) {
        $validationWatch = [System.Diagnostics.Stopwatch]::StartNew()
        try {
            $decoded = ConvertFrom-StrictUtf8Bytes -Bytes $bodyBytes
            if (-not $decoded.Ok) {
                $category = 'InvalidEncoding'
            }
            else {
                if ($null -ne $CatalogProductsValidator) {
                    $category = & $CatalogProductsValidator -Json $decoded.Text -ExpectedPage $ExpectedPage -ExpectedPageSize $ExpectedPageSize
                }
                else {
                    $category = Test-CatalogProductsJson -Json $decoded.Text -ExpectedPage $ExpectedPage -ExpectedPageSize $ExpectedPageSize
                }
            }
        }
        finally {
            $validationWatch.Stop()
            $validationMs = $validationWatch.Elapsed.TotalMilliseconds
        }
        if ($GlobalCts.IsCancellationRequested) {
            $validationOverranDeadline = $true
        }
    }

    $cycleWatch.Stop()
    $responseMs = $responseWatch.Elapsed.TotalMilliseconds
    return [pscustomobject]@{
        ResponseDurationMs         = $responseMs
        ValidationDurationMs       = $validationMs
        TotalClientCycleDurationMs = $cycleWatch.Elapsed.TotalMilliseconds
        ValidationOverranDeadline  = $validationOverranDeadline
        StatusCode                 = $statusCode
        MediaType                  = $mediaType
        Category                   = $category
        IsSuccess                  = ($category -eq 'Success')
        RedirectInfo               = $redirectInfo
    }
}

function Invoke-RetailFlowCatalogBaseline {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$BaseUrl,
        [Parameter(Mandatory = $true)][string]$StoreSlug,
        [ValidateRange(1, 500)][int]$RequestCount = 20,
        [ValidateRange(0, 20)][int]$WarmupCount = 2,
        [ValidateRange(1, 120)][int]$TimeoutSeconds = 10,
        [ValidateRange(1, 300)][int]$MaxDurationSeconds = 30,
        [ValidateRange(1024, 10485760)][int]$MaxResponseBytes = 5242880,
        [ValidateRange(1, 100000)][int]$Page = 1,
        [ValidateRange(1, 50)][int]$PageSize = 20,
        [string]$Sort = '',
        [string[]]$ApprovedHosts = @(),
        [string[]]$BlockedHosts = @(),
        [switch]$AllowNonLoopbackTarget,
        [string]$OutputPath = '',
        # Optional deterministic seam for deadline tests; normal runtime uses the production validator.
        [scriptblock]$CatalogProductsValidator = $null
    )

    $targetUri = Build-CatalogProductsUri -BaseUrl $BaseUrl -StoreSlug $StoreSlug -Page $Page -PageSize $PageSize -Sort $Sort
    $targetAuthMode = Assert-TargetAuthorized -Uri $targetUri -ApprovedHosts $ApprovedHosts -BlockedHosts $BlockedHosts -AllowNonLoopbackTarget:$AllowNonLoopbackTarget
    $safeBaseUrl = Get-SafeBaseUrl -BaseUrl $BaseUrl
    $safeEndpointUrl = Get-SafeDisplayUrl -Uri $targetUri

    $handler = $null
    $client = $null
    $globalCts = $null
    $warmupResults = @()
    $warmupFailures = 0
    $warmupCompleted = $true
    $measuredResults = @()
    $deadlineExceeded = $false
    $terminationReason = 'Completed'

    $startedAtUtc = [DateTimeOffset]::UtcNow
    $totalWatch = [System.Diagnostics.Stopwatch]::StartNew()
    $measuredWatch = $null

    try {
        $globalCts = [System.Threading.CancellationTokenSource]::new()
        $globalCts.CancelAfter([TimeSpan]::FromSeconds($MaxDurationSeconds))

        $handler = [System.Net.Http.HttpClientHandler]::new()
        $handler.AllowAutoRedirect = $false
        $client = [System.Net.Http.HttpClient]::new($handler, $true)
        # Per-request timeout and global deadline are enforced together via linked CancellationTokenSource.
        $client.Timeout = [System.Threading.Timeout]::InfiniteTimeSpan

        for ($w = 0; $w -lt $WarmupCount; $w++) {
            if ($globalCts.IsCancellationRequested -or $totalWatch.Elapsed.TotalSeconds -ge $MaxDurationSeconds) {
                $deadlineExceeded = $true
                $warmupCompleted = $false
                $terminationReason = 'RunDeadlineExceeded'
                break
            }
            $wr = Invoke-SingleCatalogRequest -Client $client -TargetUri $targetUri -TimeoutSeconds $TimeoutSeconds -MaxResponseBytes $MaxResponseBytes -ExpectedPage $Page -ExpectedPageSize $PageSize -GlobalCts $globalCts -RunWatch $totalWatch -MaxRunDurationMs ($MaxDurationSeconds * 1000.0) -CatalogProductsValidator $CatalogProductsValidator
            $warmupResults += $wr
            if ($wr.Category -eq 'RunDeadlineExceeded') {
                $warmupFailures++
                $deadlineExceeded = $true
                $warmupCompleted = $false
                $terminationReason = 'RunDeadlineExceeded'
                break
            }
            if ($wr.ValidationOverranDeadline -or $globalCts.IsCancellationRequested -or $totalWatch.Elapsed.TotalSeconds -ge $MaxDurationSeconds) {
                if (-not $wr.IsSuccess) { $warmupFailures++ }
                $deadlineExceeded = $true
                $warmupCompleted = $false
                $terminationReason = if ($wr.ValidationOverranDeadline) { 'RunDeadlineExceededDuringValidation' } else { 'RunDeadlineExceeded' }
                break
            }
            if (-not $wr.IsSuccess) {
                $warmupFailures++
                $warmupCompleted = $false
                $terminationReason = 'WarmupFailed'
                break
            }
        }

        if (-not $deadlineExceeded -and $warmupCompleted) {
            $measuredWatch = [System.Diagnostics.Stopwatch]::StartNew()
            for ($i = 0; $i -lt $RequestCount; $i++) {
                if ($globalCts.IsCancellationRequested -or $totalWatch.Elapsed.TotalSeconds -ge $MaxDurationSeconds) {
                    $deadlineExceeded = $true
                    $terminationReason = 'RunDeadlineExceeded'
                    break
                }
                $mr = Invoke-SingleCatalogRequest -Client $client -TargetUri $targetUri -TimeoutSeconds $TimeoutSeconds -MaxResponseBytes $MaxResponseBytes -ExpectedPage $Page -ExpectedPageSize $PageSize -GlobalCts $globalCts -RunWatch $totalWatch -MaxRunDurationMs ($MaxDurationSeconds * 1000.0) -CatalogProductsValidator $CatalogProductsValidator
                $measuredResults += $mr
                if ($mr.Category -eq 'RunDeadlineExceeded') {
                    $deadlineExceeded = $true
                    $terminationReason = 'RunDeadlineExceeded'
                    break
                }
                if ($mr.ValidationOverranDeadline -or $globalCts.IsCancellationRequested -or $totalWatch.Elapsed.TotalSeconds -ge $MaxDurationSeconds) {
                    $deadlineExceeded = $true
                    $terminationReason = if ($mr.ValidationOverranDeadline) { 'RunDeadlineExceededDuringValidation' } else { 'RunDeadlineExceeded' }
                    break
                }
            }
            $measuredWatch.Stop()
        }
    }
    finally {
        $totalWatch.Stop()
        if ($null -ne $client) { $client.Dispose() }
        elseif ($null -ne $handler) { $handler.Dispose() }
        if ($null -ne $globalCts) { $globalCts.Dispose() }
    }

    $endedAtUtc = [DateTimeOffset]::UtcNow

    $successRespLatencies = New-Object System.Collections.Generic.List[double]
    $successValLatencies = New-Object System.Collections.Generic.List[double]
    $successTotalLatencies = New-Object System.Collections.Generic.List[double]
    $statusDist = @{}
    $contentTypeDist = @{}
    $failureCategories = @{}
    $unexpectedRedirects = @()

    $count2xx = 0
    $countRedirects = 0
    $count304 = 0
    $countUnexpected3xx = 0
    $count4xxExcl429 = 0
    $count429 = 0
    $count5xx = 0
    $networkFailures = 0
    $requestTimeouts = 0
    $deadlineFailures = 0
    $invalidResponses = 0
    $responseTooLarge = 0
    $successCount = 0

    foreach ($r in $measuredResults) {
        if ($null -ne $r.StatusCode) {
            Add-Count -Map $statusDist -Key ([string]$r.StatusCode)
            if ($r.StatusCode -ge 200 -and $r.StatusCode -le 299) { $count2xx++ }
            elseif ($script:RedirectStatusCodes -contains $r.StatusCode) { $countRedirects++ }
            elseif ($r.StatusCode -eq 304) { $count304++ }
            elseif ($r.StatusCode -ge 300 -and $r.StatusCode -le 399) { $countUnexpected3xx++ }
            elseif ($r.StatusCode -eq 429) { $count429++ }
            elseif ($r.StatusCode -ge 400 -and $r.StatusCode -le 499) { $count4xxExcl429++ }
            elseif ($r.StatusCode -ge 500 -and $r.StatusCode -le 599) { $count5xx++ }
        }

        if (-not [string]::IsNullOrWhiteSpace($r.MediaType)) {
            Add-Count -Map $contentTypeDist -Key $r.MediaType
        }

        if ($r.IsSuccess) {
            $successCount++
            $successRespLatencies.Add([double]$r.ResponseDurationMs)
            $successValLatencies.Add([double]$r.ValidationDurationMs)
            $successTotalLatencies.Add([double]$r.TotalClientCycleDurationMs)
        }
        else {
            Add-Count -Map $failureCategories -Key $r.Category
            switch ($r.Category) {
                'RequestTimeout' { $requestTimeouts++ }
                'RunDeadlineExceeded' { $deadlineFailures++ }
                'DnsError' { $networkFailures++ }
                'TlsError' { $networkFailures++ }
                'ConnectionError' { $networkFailures++ }
                'NetworkError' { $networkFailures++ }
                'UnexpectedContentType' { $invalidResponses++ }
                'InvalidEncoding' { $invalidResponses++ }
                'InvalidJson' { $invalidResponses++ }
                'InvalidSchema' { $invalidResponses++ }
                'ResponseTooLarge' { $responseTooLarge++ }
            }
        }

        if ($null -ne $r.RedirectInfo) { $unexpectedRedirects += $r.RedirectInfo }
    }

    $attemptedCount = $measuredResults.Count
    $failedCount = ($attemptedCount - $successCount)
    $isComplete = (-not $deadlineExceeded -and $attemptedCount -eq $RequestCount -and $warmupCompleted -and $warmupFailures -eq 0)

    $executionState = if ($deadlineExceeded) {
        'AbortedByDeadline'
    } elseif (-not $isComplete) {
        'PartiallyCompleted'
    } elseif ($failedCount -gt 0) {
        'CompletedWithFailures'
    } else {
        'Completed'
    }

    $respStats = Get-LatencyStatistics -Values ($successRespLatencies.ToArray())
    $valStats = Get-LatencyStatistics -Values ($successValLatencies.ToArray())
    $totalStats = Get-LatencyStatistics -Values ($successTotalLatencies.ToArray())

    $measuredSec = if ($null -ne $measuredWatch) { $measuredWatch.Elapsed.TotalSeconds } else { 0.0 }
    $observedRps = if ($measuredSec -gt 0) { [Math]::Round(($successCount / $measuredSec), 3) } else { 0.0 }

    $report = [pscustomobject]@{
        SchemaVersion = '1.0'
        Configuration = [pscustomobject]@{
            BaseUrl                    = $safeBaseUrl
            EndpointUrl                = $safeEndpointUrl
            EndpointPath               = $targetUri.AbsolutePath
            StoreSlug                  = $StoreSlug.Trim()
            TargetAuthorizationMode    = $targetAuthMode
            HttpMethod                 = 'GET'
            ExecutionMode              = 'sequential'
            TimeoutSeconds             = $TimeoutSeconds
            MaxDurationSeconds         = $MaxDurationSeconds
            MaxResponseBytes           = $MaxResponseBytes
            RequestedWarmupCount       = $WarmupCount
            RequestedRequestCount      = $RequestCount
            Page                       = $Page
            PageSize                   = $PageSize
            PercentileConvention       = 'nearest-rank'
            ThroughputNote             = 'Sequential single-client observed rate; not a concurrent capacity measurement.'
            StopwatchHighRes           = [System.Diagnostics.Stopwatch]::IsHighResolution
            StartedAtUtc               = $startedAtUtc.ToString('o')
            EndedAtUtc                 = $endedAtUtc.ToString('o')
            PowerShellVersion          = $PSVersionTable.PSVersion.ToString()
        }
        Warmup = [pscustomobject]@{
            RequestedWarmupCount = $WarmupCount
            AttemptedWarmupCount = $warmupResults.Count
            Completed            = $warmupCompleted
            Failures             = $warmupFailures
        }
        Results = [pscustomobject]@{
            ExecutionState             = $executionState
            IsComplete                 = $isComplete
            TerminationReason          = $terminationReason
            RequestedRequestCount      = $RequestCount
            AttemptedRequestCount      = $attemptedCount
            SuccessfulRequests         = $successCount
            FailedRequests             = $failedCount
            Count2xx                   = $count2xx
            CountRedirects             = $countRedirects
            Count304                   = $count304
            CountUnexpected3xx         = $countUnexpected3xx
            Count4xxExcl429            = $count4xxExcl429
            Count429                   = $count429
            Count5xx                   = $count5xx
            NetworkFailureCount        = $networkFailures
            RequestTimeoutCount        = $requestTimeouts
            RunDeadlineExceededCount   = $deadlineFailures
            InvalidResponseCount       = $invalidResponses
            ResponseTooLargeCount      = $responseTooLarge
            ObservedSuccessfulRps      = $observedRps
            ActualDurationSeconds      = [Math]::Round($totalWatch.Elapsed.TotalSeconds, 3)
            MeasuredDurationSeconds    = [Math]::Round($measuredSec, 3)
            ResponseDurationMs         = $respStats
            ValidationDurationMs       = $valStats
            TotalClientCycleDurationMs = $totalStats
        }
        Diagnostics = [pscustomobject]@{
            FailureCategories       = $failureCategories
            StatusDistribution      = $statusDist
            ContentTypeDistribution = $contentTypeDist
            UnexpectedRedirects     = $unexpectedRedirects
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($OutputPath)) {
        try {
            $parent = Split-Path -Parent $OutputPath
            if (-not [string]::IsNullOrWhiteSpace($parent) -and -not (Test-Path -LiteralPath $parent -PathType Container)) {
                New-Item -ItemType Directory -Path $parent -Force | Out-Null
            }
            $json = $report | ConvertTo-Json -Depth 6
            [System.IO.File]::WriteAllText($OutputPath, $json, $script:StrictUtf8Encoding)
        }
        catch {
            throw 'Failed to write JSON report to the specified OutputPath.'
        }
    }

    return $report
}

if ($MyInvocation.InvocationName -ne '.') {
    if ([string]::IsNullOrWhiteSpace($BaseUrl) -or [string]::IsNullOrWhiteSpace($StoreSlug)) {
        throw 'BaseUrl and StoreSlug are required when executing retailflow-load-baseline.ps1 directly.'
    }

    $result = Invoke-RetailFlowCatalogBaseline `
        -BaseUrl $BaseUrl `
        -StoreSlug $StoreSlug `
        -RequestCount $RequestCount `
        -WarmupCount $WarmupCount `
        -TimeoutSeconds $TimeoutSeconds `
        -MaxDurationSeconds $MaxDurationSeconds `
        -MaxResponseBytes $MaxResponseBytes `
        -Page $Page `
        -PageSize $PageSize `
        -Sort $Sort `
        -ApprovedHosts $ApprovedHosts `
        -BlockedHosts $BlockedHosts `
        -AllowNonLoopbackTarget:$AllowNonLoopbackTarget `
        -OutputPath $OutputPath

    Write-Output ("Endpoint: {0} ({1}, auth={2}, timeout={3}s, maxDuration={4}s)" -f $result.Configuration.EndpointUrl, $result.Configuration.ExecutionMode, $result.Configuration.TargetAuthorizationMode, $result.Configuration.TimeoutSeconds, $result.Configuration.MaxDurationSeconds)
    Write-Output ("State: {0} (IsComplete={1}, Reason={2})" -f $result.Results.ExecutionState, $result.Results.IsComplete, $result.Results.TerminationReason)
    Write-Output ("Warmup: Requested={0}, Attempted={1}, Completed={2}, Failures={3}" -f $result.Warmup.RequestedWarmupCount, $result.Warmup.AttemptedWarmupCount, $result.Warmup.Completed, $result.Warmup.Failures)
    Write-Output ("Results: Requested={0}, Attempted={1}, Ok={2}, Failed={3}, 2xx={4}, Redirect={5}, 304={6}, 4xx={7}, 429={8}, 5xx={9}, NetErr={10}, ReqTimeout={11}, Deadline={12}, InvalidResp={13}, TooLarge={14}" -f `
        $result.Results.RequestedRequestCount, $result.Results.AttemptedRequestCount, $result.Results.SuccessfulRequests, $result.Results.FailedRequests, `
        $result.Results.Count2xx, $result.Results.CountRedirects, $result.Results.Count304, $result.Results.Count4xxExcl429, $result.Results.Count429, `
        $result.Results.Count5xx, $result.Results.NetworkFailureCount, $result.Results.RequestTimeoutCount, $result.Results.RunDeadlineExceededCount, `
        $result.Results.InvalidResponseCount, $result.Results.ResponseTooLargeCount)
    Write-Output ("ResponseDurationMs (nearest-rank, ok samples only): Min={0}, Avg={1}, P50={2}, P95={3}, P99={4}, Max={5}, ObservedOkRps={6}" -f `
        $result.Results.ResponseDurationMs.Min, $result.Results.ResponseDurationMs.Avg, $result.Results.ResponseDurationMs.P50, `
        $result.Results.ResponseDurationMs.P95, $result.Results.ResponseDurationMs.P99, $result.Results.ResponseDurationMs.Max, $result.Results.ObservedSuccessfulRps)
    Write-Output ("ValidationDurationMs: Min={0}, Avg={1}, P50={2}, P95={3}, P99={4}, Max={5}" -f `
        $result.Results.ValidationDurationMs.Min, $result.Results.ValidationDurationMs.Avg, $result.Results.ValidationDurationMs.P50, `
        $result.Results.ValidationDurationMs.P95, $result.Results.ValidationDurationMs.P99, $result.Results.ValidationDurationMs.Max)
    if ($result.Results.ResponseDurationMs.P95SampleWarning) {
        Write-Warning "p95 sample warning (n=$($result.Results.SuccessfulRequests), p95Rank=$($result.Results.ResponseDurationMs.P95Rank)): statistically weak."
    }
    if ($result.Results.ResponseDurationMs.P99SampleWarning) {
        Write-Warning "p99 sample warning (n=$($result.Results.SuccessfulRequests), p99Rank=$($result.Results.ResponseDurationMs.P99Rank), usesMax=$($result.Results.ResponseDurationMs.P99RankUsesMaximumObservation)): weak tail stability."
    }
    if (-not $result.Results.IsComplete -or $result.Results.FailedRequests -gt 0) {
        exit 1
    }
}
