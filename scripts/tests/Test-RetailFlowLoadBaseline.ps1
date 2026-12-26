[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'perf\retailflow-load-baseline.ps1'
if (-not (Test-Path -LiteralPath $scriptPath -PathType Leaf)) {
    throw "Baseline script not found at '$scriptPath'."
}

$script:Passed = 0
$script:Failed = 0

function Test-Case {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][scriptblock]$Body
    )
    try {
        & $Body
        $script:Passed++
        Write-Host "PASS: $Name"
    }
    catch {
        $script:Failed++
        Write-Host "FAIL: $Name -> $($_.Exception.Message)"
    }
}

function Assert-True {
    param(
        [Parameter(Mandatory = $true)][bool]$Condition,
        [Parameter(Mandatory = $true)][string]$Message
    )
    if (-not $Condition) { throw $Message }
}

function Assert-Equal {
    param(
        $Expected,
        $Actual,
        [Parameter(Mandatory = $true)][string]$Message
    )
    if ($Expected -ne $Actual) {
        throw "$Message (expected='$Expected', actual='$Actual')"
    }
}

function Assert-Throws {
    param(
        [Parameter(Mandatory = $true)][scriptblock]$Action,
        [Parameter(Mandatory = $true)][string]$MessagePart
    )
    $threw = $false
    try {
        & $Action | Out-Null
    }
    catch {
        $threw = $true
        if ($_.Exception.Message -notlike "*$MessagePart*") {
            throw "Unexpected error message. Expected substring '$MessagePart', got '$($_.Exception.Message)'."
        }
    }
    if (-not $threw) {
        throw "Expected exception containing '$MessagePart' but none was thrown."
    }
}

function New-ValidProductItemJson {
    return '{"id":"1ecae270-1064-48e9-917c-8d250a524e24","categoryId":"8e9b0ce3-2b46-499a-a5b5-a4487221dd90","categoryName":"Featured","categorySlug":"featured","name":"Cedar Craft Mug","price":15.0,"currencyCode":"JOD","primaryImageUrl":null,"isAvailable":true,"brandName":null,"brandSlug":null,"regularPrice":null,"discountPercent":null,"createdAtUtc":"2026-12-20T21:54:06.145+00:00","shortDescription":"Handcrafted ceramic mug.","isFeatured":false,"hasVariants":false}'
}

function New-ValidCatalogJson {
    param(
        [int]$Page = 1,
        [int]$PageSize = 20,
        [int]$TotalCount = 1,
        [int]$TotalPages = 1,
        [string]$ItemsJson = ''
    )
    if ([string]::IsNullOrEmpty($ItemsJson)) {
        $ItemsJson = New-ValidProductItemJson
    }
    return ('{"page":' + $Page + ',"pageSize":' + $PageSize + ',"totalCount":' + $TotalCount + ',"totalPages":' + $TotalPages + ',"items":[' + $ItemsJson + ']}')
}

# Static safety assertions.
Test-Case 'Static: script uses /catalog/products, disables redirects, preserves TLS, and exposes R1 helpers' {
    $raw = Get-Content -LiteralPath $scriptPath -Raw
    Assert-True ($raw -match '/catalog/products') 'Expected script to reference /catalog/products.'
    Assert-True ($raw -notmatch '/api/stores/\$StoreSlug/products\b') 'Legacy route must not exist.'
    Assert-True ($raw -match 'AllowAutoRedirect\s*=\s*\$false') 'Expected AllowAutoRedirect = $false.'
    Assert-True ($raw -notmatch 'ServerCertificateValidationCallback') 'TLS validation callback must not be overridden.'
    Assert-True ($raw -match 'MaxDurationSeconds') 'Global deadline parameter MaxDurationSeconds missing.'
    Assert-True ($raw -match 'MaxResponseBytes') 'Bounded body parameter MaxResponseBytes missing.'
    Assert-True ($raw -match 'ResponseHeadersRead') 'Expected ResponseHeadersRead to separate body read and validation.'
    Assert-True ($raw -match 'AllowNonLoopbackTarget') 'Expected explicit non-loopback target authorization switch.'
}

# Dot-source script without executing main entrypoint.
. $scriptPath

# --- URI Construction & Target Safety (WP-02D-R1-02 / AC-07 / AC-08 / AC-16) ---
Test-Case 'URI: normalizes trailing slashes, preserves path prefix, and encodes slug/query' {
    $uri = Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1:8443/proxy/v1///' -StoreSlug 'cedar-craft' -Page 2 -PageSize 15 -Sort 'price_asc'
    Assert-Equal 'https://127.0.0.1:8443/proxy/v1/api/stores/cedar-craft/catalog/products?page=2&pageSize=15&sort=price_asc' $uri.AbsoluteUri 'Unexpected URI with path prefix'
}

Test-Case 'URI: rejects invalid scheme, credentials, query, fragment, path traversal, and overlong slug' {
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'ftp://127.0.0.1' -StoreSlug 'cedar' } 'http or https'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://user:pass@127.0.0.1' -StoreSlug 'cedar' } 'credentials'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1?foo=bar' -StoreSlug 'cedar' } 'query'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1#frag' -StoreSlug 'cedar' } 'fragment'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug '../admin' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug '.' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug '..' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar/sub' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar\sub' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar%2fsub' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar?x=1' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar#frag' } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug ('a' * 101) } 'StoreSlug'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar' -Page 0 } 'Page'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar' -PageSize 51 } 'PageSize'
    Assert-Throws { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'cedar' -Sort 'invalid' } 'Sort'
}

Test-Case 'URI: allows Unicode StoreSlug encoded per route contract and length 1..100' {
    $u1 = Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'a'
    Assert-True ($u1.AbsoluteUri -match '/api/stores/a/catalog/products\?') 'Min length 1 slug'
    $slug100 = 's' * 100
    $u100 = Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug $slug100
    Assert-True ($u100.AbsoluteUri -match "/api/stores/$slug100/catalog/products\?") 'Max length 100 slug'
    $uUni = Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug 'متجر-الأرز'
    Assert-True ($uUni.AbsoluteUri -match '/api/stores/%D9%85%D8%AA%D8%AC%D8%B1') 'Unicode slug should be percent-encoded'
}

Test-Case 'Redaction: validation exceptions never echo sentinel credentials or raw untrusted inputs' {
    $sentinel = 'WP02D_SENTINEL_PASSWORD_7F91'
    foreach ($action in @(
        { Build-CatalogProductsUri -BaseUrl "https://user:$sentinel@127.0.0.1" -StoreSlug 'cedar' },
        { Build-CatalogProductsUri -BaseUrl "https://127.0.0.1?secret=$sentinel" -StoreSlug 'cedar' },
        { Build-CatalogProductsUri -BaseUrl "not-a-uri-$sentinel" -StoreSlug 'cedar' },
        { Build-CatalogProductsUri -BaseUrl 'https://127.0.0.1' -StoreSlug "bad/$sentinel" },
        { Assert-TargetAuthorized -Uri ([Uri]'https://staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @("bad*$sentinel.test") -AllowNonLoopbackTarget },
        { Assert-TargetAuthorized -Uri ([Uri]'https://staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('staging.example.test') -BlockedHosts @("https://$sentinel.test") -AllowNonLoopbackTarget }
    )) {
        $threw = $false
        try { & $action | Out-Null }
        catch {
            $threw = $true
            Assert-True ($_.Exception.Message -notmatch $sentinel) "Sentinel leaked in exception: $($_.Exception.Message)"
        }
        Assert-True $threw 'Expected validation exception to be thrown'
    }
}

Test-Case 'Target safety: loopback HTTP/HTTPS allowed; non-loopback requires HTTPS, exact allowlist, and explicit switch' {
    $null = Assert-TargetAuthorized -Uri ([Uri]'http://127.0.0.1:5000/api/stores/cedar/catalog/products')
    $null = Assert-TargetAuthorized -Uri ([Uri]'https://localhost:5001/api/stores/cedar/catalog/products')
    $null = Assert-TargetAuthorized -Uri ([Uri]'http://[::1]:5000/api/stores/cedar/catalog/products')
    $null = Assert-TargetAuthorized -Uri ([Uri]'https://staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('staging.example.test') -AllowNonLoopbackTarget

    Assert-Throws { Assert-TargetAuthorized -Uri ([Uri]'http://staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('staging.example.test') -AllowNonLoopbackTarget } 'HTTPS'
    Assert-Throws { Assert-TargetAuthorized -Uri ([Uri]'https://staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('staging.example.test') } 'AllowNonLoopbackTarget'
    Assert-Throws { Assert-TargetAuthorized -Uri ([Uri]'https://other.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('staging.example.test') -AllowNonLoopbackTarget } 'not in ApprovedHosts'
    Assert-Throws { Assert-TargetAuthorized -Uri ([Uri]'https://evil-staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('staging.example.test') -AllowNonLoopbackTarget } 'not in ApprovedHosts'
    Assert-Throws { Assert-TargetAuthorized -Uri ([Uri]'https://staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('*.example.test') -AllowNonLoopbackTarget } 'wildcard'
    Assert-Throws { Assert-TargetAuthorized -Uri ([Uri]'https://shop.example.com/api/stores/cedar/catalog/products') -ApprovedHosts @('shop.example.com') -BlockedHosts @('shop.example.com') -AllowNonLoopbackTarget } 'blocked'
    Assert-Throws { Assert-TargetAuthorized -Uri ([Uri]'https://staging.example.test/api/stores/cedar/catalog/products') -ApprovedHosts @('staging.example.test') -BlockedHosts @('https://prod.example.test') -AllowNonLoopbackTarget } 'BlockedHosts'
}

Test-Case 'Safe display URL preserves path prefix and strips credentials/query/fragment' {
    $safe = Get-SafeDisplayUrl -Uri ([Uri]'https://user:secret@example.test:8443/proxy/v1/api/stores/cedar/catalog/products?token=abc#h')
    Assert-Equal 'https://example.test:8443/proxy/v1/api/stores/cedar/catalog/products' $safe 'Safe URL must keep path prefix and omit secrets'
}

# --- Percentile Math & Sample Warnings (WP-02D-R1-04 / AC-12 / AC-13) ---
Test-Case 'Percentile: nearest-rank values and boundary ranks for n=0,1,2,19,20,50,51,99,100,200' {
    $empty = Get-NearestRankPercentile -Values @() -Percentile 95
    Assert-True ($null -eq $empty) 'Empty sample must return $null.'
    Assert-Equal 42.0 (Get-NearestRankPercentile -Values @(42.0) -Percentile 50) 'n=1 p50'
    Assert-Equal 10.0 (Get-NearestRankPercentile -Values @(20.0, 10.0) -Percentile 50) 'n=2 unsorted p50'
    Assert-Equal 20.0 (Get-NearestRankPercentile -Values @(20.0, 10.0) -Percentile 95) 'n=2 unsorted p95'
    Assert-Equal 5.0 (Get-NearestRankPercentile -Values @(5.0, 5.0, 5.0, 5.0, 100.0) -Percentile 50) 'dups p50'
    Assert-Equal 100.0 (Get-NearestRankPercentile -Values @(5.0, 5.0, 5.0, 5.0, 100.0) -Percentile 95) 'dups p95'

    Assert-Throws { Get-NearestRankPercentile -Values @([double]::NaN) -Percentile 50 } 'finite'
    Assert-Throws { Get-NearestRankPercentile -Values @([double]::PositiveInfinity) -Percentile 50 } 'finite'
    Assert-Throws { Get-NearestRankPercentile -Values @([double]::NegativeInfinity) -Percentile 50 } 'finite'
    Assert-Throws { Get-NearestRankPercentile -Values @(1.0, 2.0) -Percentile 0 } 'range'
    Assert-Throws { Get-NearestRankPercentile -Values @(1.0, 2.0) -Percentile 101 } 'range'

    $s0 = Get-LatencyStatistics -Values @()
    Assert-True ($null -eq $s0.P50) 'n=0 P50 null'
    Assert-True $s0.P95SampleWarning 'n=0 P95SampleWarning'
    Assert-True $s0.P99SampleWarning 'n=0 P99SampleWarning'

    $s19 = Get-LatencyStatistics -Values (1..19 | ForEach-Object { [double]$_ })
    Assert-Equal 19 $s19.P95Rank 'n=19 p95 rank'
    Assert-Equal 19 $s19.P99Rank 'n=19 p99 rank'
    Assert-True $s19.P95SampleWarning 'n=19 p95 warning'
    Assert-True $s19.P99RankUsesMaximumObservation 'n=19 p99 uses max'

    $s20 = Get-LatencyStatistics -Values (1..20 | ForEach-Object { [double]$_ })
    Assert-Equal 19 $s20.P95Rank 'n=20 p95 rank'
    Assert-Equal 20 $s20.P99Rank 'n=20 p99 rank'
    Assert-Equal 1 $s20.ObservationsAboveP95 'n=20 obs above p95'
    Assert-Equal 0 $s20.ObservationsAboveP99 'n=20 obs above p99'
    Assert-True $s20.P99RankUsesMaximumObservation 'n=20 p99 uses max'
    Assert-True $s20.P99SampleWarning 'n=20 p99 warning must be true'

    $s50 = Get-LatencyStatistics -Values (1..50 | ForEach-Object { [double]$_ })
    Assert-Equal 48 $s50.P95Rank 'n=50 p95 rank'
    Assert-Equal 50 $s50.P99Rank 'n=50 p99 rank'
    Assert-True $s50.P99RankUsesMaximumObservation 'n=50 p99 uses max'

    $s51 = Get-LatencyStatistics -Values (1..51 | ForEach-Object { [double]$_ })
    Assert-Equal 49 $s51.P95Rank 'n=51 p95 rank'
    Assert-Equal 51 $s51.P99Rank 'n=51 p99 rank'
    Assert-True $s51.P99RankUsesMaximumObservation 'n=51 p99 uses max'

    $s99 = Get-LatencyStatistics -Values (1..99 | ForEach-Object { [double]$_ })
    Assert-Equal 99 $s99.P99Rank 'n=99 p99 rank'
    Assert-True $s99.P99RankUsesMaximumObservation 'n=99 p99 uses max'

    $s100 = Get-LatencyStatistics -Values (1..100 | ForEach-Object { [double]$_ })
    Assert-Equal 50.0 $s100.P50 'n=100 p50'
    Assert-Equal 95.0 $s100.P95 'n=100 p95'
    Assert-Equal 99.0 $s100.P99 'n=100 p99'
    Assert-Equal 1 $s100.ObservationsAboveP99 'n=100 obs above p99'
    Assert-True (-not $s100.P99RankUsesMaximumObservation) 'n=100 p99 != max'
    Assert-True (-not $s100.P95SampleWarning) 'n=100 p95 warning false'
    Assert-True $s100.P99SampleWarning 'n=100 p99 caution warning remains true (weak tail stability)'

    $s200 = Get-LatencyStatistics -Values (1..200 | ForEach-Object { [double]$_ })
    Assert-Equal 190.0 $s200.P95 'n=200 p95'
    Assert-Equal 198.0 $s200.P99 'n=200 p99'
    Assert-True (-not $s200.P99RankUsesMaximumObservation) 'n=200 p99 != max'
}

# --- Strict DTO Validation (WP-02D-R1-05 / AC-14) ---
Test-Case 'Schema: accepts full valid CatalogProductSummaryDto and empty-items response' {
    Assert-Equal 'Success' (Test-CatalogProductsJson -Json (New-ValidCatalogJson) -ExpectedPage 1 -ExpectedPageSize 20) 'Full valid DTO'
    Assert-Equal 'Success' (Test-CatalogProductsJson -Json '{"page":1,"pageSize":20,"totalCount":0,"totalPages":0,"items":[]}' -ExpectedPage 1 -ExpectedPageSize 20) 'Empty valid response'
}

Test-Case 'Schema: rejects minimal {id:1}, missing item props, bad GUID, wrong types, null/scalar items, and pagination mismatch' {
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json '{"page":1,"pageSize":20,"totalCount":1,"totalPages":1,"items":[{"id":"1"}]}' -ExpectedPage 1 -ExpectedPageSize 20) 'Minimal fake item'
    Assert-Equal 'InvalidJson' (Test-CatalogProductsJson -Json '' -ExpectedPage 1 -ExpectedPageSize 20) 'Empty body'
    Assert-Equal 'InvalidJson' (Test-CatalogProductsJson -Json '{not-json' -ExpectedPage 1 -ExpectedPageSize 20) 'Malformed JSON'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json '[]' -ExpectedPage 1 -ExpectedPageSize 20) 'Top-level array'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json '{"page":1,"pageSize":20,"totalCount":1,"totalPages":1,"items":"nope"}' -ExpectedPage 1 -ExpectedPageSize 20) 'items string'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json '{"page":1,"pageSize":20,"totalCount":1,"totalPages":1,"items":{}}' -ExpectedPage 1 -ExpectedPageSize 20) 'items object'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson 'null') -ExpectedPage 1 -ExpectedPageSize 20) 'null item'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson '"scalar"') -ExpectedPage 1 -ExpectedPageSize 20) 'scalar item'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '1ecae270-1064-48e9-917c-8d250a524e24', 'not-a-guid')) -ExpectedPage 1 -ExpectedPageSize 20) 'Invalid GUID'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"price":15.0', '"price":"15.0"')) -ExpectedPage 1 -ExpectedPageSize 20) 'String price'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"isAvailable":true', '"isAvailable":"true"')) -ExpectedPage 1 -ExpectedPageSize 20) 'String bool'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"name":"Cedar Craft Mug",', '')) -ExpectedPage 1 -ExpectedPageSize 20) 'Missing name'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -Page 2) -ExpectedPage 1 -ExpectedPageSize 20) 'Mismatched page'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -PageSize 10) -ExpectedPage 1 -ExpectedPageSize 20) 'Mismatched pageSize'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -TotalCount 50 -TotalPages 1) -ExpectedPage 1 -ExpectedPageSize 20) 'Inconsistent totalPages'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json '{"page":9999999999,"pageSize":20,"totalCount":0,"totalPages":0,"items":[]}' -ExpectedPage 1 -ExpectedPageSize 20) 'Integer overflow page'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '2026-12-20T21:54:06.145\+00:00', 'not-a-real-date')) -ExpectedPage 1 -ExpectedPageSize 20) 'Invalid createdAtUtc string'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '2026-12-20T21:54:06.145\+00:00', '2026-12-20T21:54:06')) -ExpectedPage 1 -ExpectedPageSize 20) 'Offset-less createdAtUtc'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"price":15.0', '"price":1e100')) -ExpectedPage 1 -ExpectedPageSize 20) 'Decimal overflow price 1e100'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"price":15.0', '"price":-1.5')) -ExpectedPage 1 -ExpectedPageSize 20) 'Negative price'
    Assert-Equal 'Success' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '2026-12-20T21:54:06.145\+00:00', '2026-12-20T21:54:06Z')) -ExpectedPage 1 -ExpectedPageSize 20) 'Valid UTC Z timestamp'
    Assert-Equal 'Success' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '2026-12-20T21:54:06.145\+00:00', '2026-12-20T21:54:06-05:00')) -ExpectedPage 1 -ExpectedPageSize 20) 'Valid negative offset timestamp'
}

# --- F01: PrimaryImageUrl required presence ---
Test-Case 'F01: primaryImageUrl accepts null or string, rejects absent/numeric/boolean' {
    $withUrl = (New-ValidProductItemJson) -replace '"primaryImageUrl":null', '"primaryImageUrl":"https://cdn.example.test/image.webp"'
    Assert-Equal 'Success' (Test-CatalogProductsJson -Json (New-ValidCatalogJson) -ExpectedPage 1 -ExpectedPageSize 20) 'primaryImageUrl null valid'
    Assert-Equal 'Success' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson $withUrl) -ExpectedPage 1 -ExpectedPageSize 20) 'primaryImageUrl string valid'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"primaryImageUrl":null,', '')) -ExpectedPage 1 -ExpectedPageSize 20) 'Missing primaryImageUrl rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"primaryImageUrl":null', '"primaryImageUrl":123')) -ExpectedPage 1 -ExpectedPageSize 20) 'Numeric primaryImageUrl rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"primaryImageUrl":null', '"primaryImageUrl":true')) -ExpectedPage 1 -ExpectedPageSize 20) 'Boolean primaryImageUrl rejected'
}

# --- F02: Exact ordinal JSON property matching ---
Test-Case 'F02: response envelope and product DTO require exact camelCase ordinal names' {
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json ((New-ValidCatalogJson) -replace '"page":1', '"Page":1') -ExpectedPage 1 -ExpectedPageSize 20) 'Envelope Page rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json ((New-ValidCatalogJson) -replace '"totalPages":1', '"TotalPages":1') -ExpectedPage 1 -ExpectedPageSize 20) 'Envelope TotalPages rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"categoryId":', '"CategoryId":')) -ExpectedPage 1 -ExpectedPageSize 20) 'Item CategoryId rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"categoryId":', '"CATEGORYID":')) -ExpectedPage 1 -ExpectedPageSize 20) 'Item CATEGORYID rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"isAvailable":', '"IsAvailable":')) -ExpectedPage 1 -ExpectedPageSize 20) 'Item IsAvailable rejected'
    Assert-Equal 'InvalidJson' (Test-CatalogProductsJson -Json ((New-ValidCatalogJson) -replace '"page":1,', '"page":1,"Page":2,') -ExpectedPage 1 -ExpectedPageSize 20) 'Duplicate-case key rejected by PS 5.1 parser'
}

# --- F04: Full serialized DTO property presence ---
Test-Case 'F04: all 17 serialized CatalogProductSummaryDto properties are required to exist' {
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"brandName":null,', '')) -ExpectedPage 1 -ExpectedPageSize 20) 'Missing brandName rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"regularPrice":null,', '')) -ExpectedPage 1 -ExpectedPageSize 20) 'Missing regularPrice rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"createdAtUtc":"2026-12-20T21:54:06\.145\+00:00",', '')) -ExpectedPage 1 -ExpectedPageSize 20) 'Missing createdAtUtc rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace '"isFeatured":false,', '')) -ExpectedPage 1 -ExpectedPageSize 20) 'Missing isFeatured rejected'
    Assert-Equal 'InvalidSchema' (Test-CatalogProductsJson -Json (New-ValidCatalogJson -ItemsJson ((New-ValidProductItemJson) -replace ',"hasVariants":false', '')) -ExpectedPage 1 -ExpectedPageSize 20) 'Missing hasVariants rejected'
}

# --- Deterministic Network Exception Classification (AC-17) ---
Test-Case 'Network classification: deterministic exception chains for DNS, TLS, Connection, Timeout' {
    $dnsEx = [System.Net.WebException]::new('dns', [System.Net.WebExceptionStatus]::NameResolutionFailure)
    Assert-Equal 'DnsError' (Get-NetworkFailureCategory -Exception $dnsEx) 'WebException DNS'

    $tlsEx = [System.Security.Authentication.AuthenticationException]::new('bad cert')
    Assert-Equal 'TlsError' (Get-NetworkFailureCategory -Exception ([System.Net.Http.HttpRequestException]::new('wrap', $tlsEx))) 'Wrapped AuthenticationException'

    $connEx = [System.Net.Sockets.SocketException]::new(10061) # ConnectionRefused
    Assert-Equal 'ConnectionError' (Get-NetworkFailureCategory -Exception $connEx) 'SocketException ConnectionRefused'

    $timeoutEx = [System.Threading.Tasks.TaskCanceledException]::new('timeout')
    Assert-Equal 'RequestTimeout' (Get-NetworkFailureCategory -Exception $timeoutEx -IsGlobalDeadlineExceeded $false) 'TaskCanceledException per-request timeout'
    Assert-Equal 'RunDeadlineExceeded' (Get-NetworkFailureCategory -Exception $timeoutEx -IsGlobalDeadlineExceeded $true) 'TaskCanceledException global deadline'
}

# --- Controlled Local HTTP Server Integration Tests (TcpListener on 127.0.0.1) ---
$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
$listener.Start()
$port = ([System.Net.IPEndPoint]$listener.LocalEndpoint).Port
$state = $null
$rs = $null
$ps = $null
try {
    $state = [hashtable]::Synchronized(@{
        Mode = 'ok'
        Stop = $false
        LastPath = ''
        RequestCount = 0
        BodyJson = (New-ValidCatalogJson)
    })
    $rs = [runspacefactory]::CreateRunspace()
    $rs.Open()
    $rs.SessionStateProxy.SetVariable('Listener', $listener)
    $rs.SessionStateProxy.SetVariable('State', $state)
    $ps = [powershell]::Create()
    $ps.Runspace = $rs
    [void]$ps.AddScript({
        while (-not $State.Stop) {
            try { $client = $Listener.AcceptTcpClient() } catch { break }
            $stream = $null
            try {
                $stream = $client.GetStream()
                $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::ASCII, $false, 4096, $true)
                $requestLine = $reader.ReadLine()
                if (-not [string]::IsNullOrEmpty($requestLine)) {
                    $parts = $requestLine.Split(' ')
                    if ($parts.Length -ge 2) { $State.LastPath = $parts[1] }
                }
                while (-not [string]::IsNullOrEmpty($reader.ReadLine())) { }
                $State.RequestCount++

                switch ($State.Mode) {
                    'ok' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'delayed-body' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Flush()
                        Start-Sleep -Milliseconds 350
                        $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'stall-mid-body' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Flush()
                        Start-Sleep -Milliseconds 2200
                    }
                    'slow-drip' {
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: 40`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Flush()
                        for ($d = 0; $d -lt 20; $d++) {
                            Start-Sleep -Milliseconds 200
                            $b = [byte[]]@([byte][char]' ')
                            $stream.Write($b, 0, 1); $stream.Flush()
                        }
                    }
                    'invalid-utf8' {
                        # Valid JSON structure except raw invalid UTF-8 byte 0xFF inside name string.
                        $prefix = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson.Replace('Cedar Craft Mug', 'Mug'))
                        $bodyBytes = New-Object byte[] ($prefix.Length + 1)
                        $idx = [Array]::IndexOf($prefix, [byte][char]'M') + 3
                        [Array]::Copy($prefix, 0, $bodyBytes, 0, $idx)
                        $bodyBytes[$idx] = [byte]0xFF
                        [Array]::Copy($prefix, $idx, $bodyBytes, $idx + 1, $prefix.Length - $idx)
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'utf8-bom' {
                        $raw = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        $bom = [byte[]]@(0xEF, 0xBB, 0xBF)
                        $bodyBytes = New-Object byte[] ($bom.Length + $raw.Length)
                        [Array]::Copy($bom, 0, $bodyBytes, 0, 3)
                        [Array]::Copy($raw, 0, $bodyBytes, 3, $raw.Length)
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'bad-charset' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=iso-8859-1`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'ok-unicode' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson.Replace('Cedar Craft Mug', 'كوب خزفي يدوي'))
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=`"utf-8`"`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'first-ok-then-slow' {
                        if ($State.RequestCount -eq 1) {
                            $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        } else {
                            Start-Sleep -Milliseconds 1500
                            $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        }
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'oversize-content-length' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes(('x' * 4096))
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    'oversize-chunked' {
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json`r`nTransfer-Encoding: chunked`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Flush()
                        $chunkPayload = [System.Text.Encoding]::ASCII.GetBytes(('y' * 1024))
                        $chunkHdr = [System.Text.Encoding]::ASCII.GetBytes("400`r`n")
                        $crlf = [System.Text.Encoding]::ASCII.GetBytes("`r`n")
                        for ($c = 0; $c -lt 4; $c++) {
                            $stream.Write($chunkHdr, 0, $chunkHdr.Length)
                            $stream.Write($chunkPayload, 0, $chunkPayload.Length)
                            $stream.Write($crlf, 0, $crlf.Length)
                            $stream.Flush()
                        }
                        $end = [System.Text.Encoding]::ASCII.GetBytes("0`r`n`r`n")
                        $stream.Write($end, 0, $end.Length)
                    }
                    'html200' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes('<!doctype html><html>SPA</html>')
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: text/html; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    '304' {
                        $hdr = "HTTP/1.1 304 Not Modified`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length)
                    }
                    'redirect-external' {
                        $hdr = "HTTP/1.1 302 Found`r`nLocation: https://other.example.test/login`r`nContent-Length: 0`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length)
                    }
                    'redirect-same-origin' {
                        $hdr = "HTTP/1.1 302 Found`r`nLocation: /api/stores/cedar/catalog/products?page=1&pageSize=20`r`nContent-Length: 0`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length)
                    }
                    'redirect-diff-port' {
                        $hdr = "HTTP/1.1 302 Found`r`nLocation: http://127.0.0.1:65432/other`r`nContent-Length: 0`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length)
                    }
                    'redirect-missing-location' {
                        $hdr = "HTTP/1.1 302 Found`r`nContent-Length: 0`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length)
                    }
                    'redirect-malformed-location' {
                        $hdr = "HTTP/1.1 302 Found`r`nLocation: http://[bad`r`nContent-Length: 0`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length)
                    }
                    'redirect-with-json-body' {
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        $hdr = "HTTP/1.1 302 Found`r`nLocation: /other`r`nContent-Type: application/json`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    '300-unexpected' {
                        $hdr = "HTTP/1.1 300 Multiple Choices`r`nContent-Length: 0`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length)
                    }
                    'slow-700' {
                        Start-Sleep -Milliseconds 700
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($State.BodyJson)
                        $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/json`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                    default {
                        $code = [int]$State.Mode
                        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes('{"status":' + $code + '}')
                        $hdr = "HTTP/1.1 $code Error`r`nContent-Type: application/problem+json`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                        $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                        $stream.Write($hb, 0, $hb.Length); $stream.Write($bodyBytes, 0, $bodyBytes.Length)
                    }
                }
                $stream.Flush()
            }
            catch { }
            finally {
                if ($null -ne $stream) { try { $stream.Close() } catch { } }
                try { $client.Close() } catch { }
            }
        }
    })
    $null = $ps.BeginInvoke()

    $base = "http://127.0.0.1:$port"

    Test-Case 'HTTP: valid 200 JSON succeeds with separated ResponseDurationMs and ValidationDurationMs' {
        $state.Mode = 'ok'
        $state.RequestCount = 0
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 3 -WarmupCount 1 -TimeoutSeconds 5 -MaxDurationSeconds 15 -Page 1 -PageSize 20
        Assert-Equal 4 $state.RequestCount '1 warmup + 3 measured'
        Assert-Equal 'Completed' $report.Results.ExecutionState 'ExecutionState'
        Assert-True $report.Results.IsComplete 'IsComplete'
        Assert-Equal 3 $report.Results.SuccessfulRequests 'SuccessfulRequests'
        Assert-True ($report.Results.ResponseDurationMs.P50 -ge 0) 'ResponseDurationMs populated'
        Assert-True ($report.Results.ValidationDurationMs.P50 -ge 0) 'ValidationDurationMs populated'
        Assert-True ($report.Results.TotalClientCycleDurationMs.P50 -ge $report.Results.ResponseDurationMs.P50) 'Total >= Response'
        Assert-True ($null -ne $report.Results.ObservedSuccessfulRps) 'ObservedSuccessfulRps populated'
        Assert-True $report.Results.ResponseDurationMs.P99RankUsesMaximumObservation 'n=3 P99 uses max'
    }

    Test-Case 'HTTP: delayed body after headers is included in ResponseDurationMs' {
        $state.Mode = 'delayed-body'
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5 -MaxDurationSeconds 10
        Assert-Equal 1 $report.Results.SuccessfulRequests 'Delayed body should succeed'
        Assert-True ($report.Results.ResponseDurationMs.Min -ge 250) "ResponseDurationMs must include body delay (got $($report.Results.ResponseDurationMs.Min)ms)"
    }

    Test-Case 'HTTP: mid-body stall is aborted by RequestTimeout via Task.Wait(CancellationToken)' {
        $state.Mode = 'stall-mid-body'
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 1 -MaxDurationSeconds 10
        $sw.Stop()
        Assert-Equal 1 $report.Results.RequestTimeoutCount 'Mid-body stall must classify as RequestTimeout'
        Assert-Equal 0 $report.Results.SuccessfulRequests 'Stall must not succeed'
        Assert-True ($sw.Elapsed.TotalMilliseconds -lt 2000) "Stall should abort near 1s timeout (took $([Math]::Round($sw.Elapsed.TotalMilliseconds))ms)"
    }

    Test-Case 'Global deadline: earlier than request timeout during stalled body read aborts as RunDeadlineExceeded' {
        $state.Mode = 'stall-mid-body'
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5 -MaxDurationSeconds 1
        $sw.Stop()
        Assert-Equal 1 $report.Results.RunDeadlineExceededCount 'Must classify as RunDeadlineExceeded'
        Assert-Equal 0 $report.Results.RequestTimeoutCount 'Must not misclassify as RequestTimeout'
        Assert-Equal 'AbortedByDeadline' $report.Results.ExecutionState 'ExecutionState AbortedByDeadline'
        Assert-True ($sw.Elapsed.TotalMilliseconds -lt 1800) "Global deadline must abort near 1s, not 5s request timeout (took $([Math]::Round($sw.Elapsed.TotalMilliseconds))ms)"
    }

    Test-Case 'Global deadline: slow-drip response body cannot extend absolute deadline' {
        $state.Mode = 'slow-drip'
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5 -MaxDurationSeconds 1
        $sw.Stop()
        Assert-Equal 1 $report.Results.RunDeadlineExceededCount 'Slow-drip must hit RunDeadlineExceeded'
        Assert-Equal 'AbortedByDeadline' $report.Results.ExecutionState 'ExecutionState AbortedByDeadline'
        Assert-True ($sw.Elapsed.TotalMilliseconds -lt 1800) "Slow-drip must abort near 1s global deadline (took $([Math]::Round($sw.Elapsed.TotalMilliseconds))ms)"
    }

    Test-Case 'Global deadline: near-simultaneous deadlines classify deterministically as RunDeadlineExceeded' {
        $state.Mode = 'stall-mid-body'
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 1 -MaxDurationSeconds 1
        $sw.Stop()
        Assert-Equal 1 $report.Results.RunDeadlineExceededCount 'Global deadline takes deterministic precedence when both expire together'
        Assert-Equal 0 $report.Results.RequestTimeoutCount 'Must not double-count or misclassify as RequestTimeout'
        Assert-True ($sw.Elapsed.TotalMilliseconds -lt 1800) "Close deadlines must abort near 1s (took $([Math]::Round($sw.Elapsed.TotalMilliseconds))ms)"
    }

    Test-Case 'Fallback: non-timeoutable stream (CanTimeout=false) reads cleanly via ReadAsync fallback' {
        $payload = [System.Text.Encoding]::UTF8.GetBytes('{"ok":true}')
        $ms = [System.IO.MemoryStream]::new($payload)
        $content = [System.Net.Http.StreamContent]::new($ms)
        $cts = [System.Threading.CancellationTokenSource]::new()
        try {
            $res = Read-BoundedResponseBytes -Content $content -MaxResponseBytes 1024 -CancellationToken $cts.Token -MaxReadDurationMs 1000
            Assert-Equal 'Ok' $res.Category 'Fallback should succeed'
            Assert-Equal $payload.Length $res.Bytes.Length 'Fallback byte length matches'
        }
        finally {
            $content.Dispose()
            $cts.Dispose()
        }
    }

    Test-Case 'HTTP: oversized body rejected for both Content-Length and chunked transfer' {
        $state.Mode = 'oversize-content-length'
        $r1 = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5 -MaxResponseBytes 1024
        Assert-Equal 1 $r1.Diagnostics.FailureCategories['ResponseTooLarge'] 'Content-Length oversize'

        $state.Mode = 'oversize-chunked'
        $r2 = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5 -MaxResponseBytes 1024
        Assert-Equal 1 $r2.Diagnostics.FailureCategories['ResponseTooLarge'] 'Chunked oversize'
    }

    Test-Case 'HTTP: 304 Not Modified is NOT classified as redirect' {
        $state.Mode = '304'
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 0 $report.Results.CountRedirects '304 must not increment redirect count'
        Assert-Equal 1 $report.Results.Count304 'Count304'
        Assert-Equal 1 $report.Diagnostics.FailureCategories['NotModified'] 'NotModified category'
    }

    Test-Case 'HTTP: 302 redirect to another host is NOT followed and flagged' {
        $state.Mode = 'redirect-external'
        $report = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $report.Results.CountRedirects '302 redirect count'
        Assert-Equal 1 $report.Diagnostics.UnexpectedRedirects.Count 'UnexpectedRedirects count'
    }

    Test-Case 'F03: redirect matrix covers same-origin, diff-port, missing, malformed, JSON body, and 300' {
        $state.Mode = 'redirect-same-origin'
        $rSame = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $rSame.Results.CountRedirects 'Same-origin redirect count'
        Assert-Equal 0 $rSame.Results.SuccessfulRequests 'Same-origin redirect must not succeed'
        Assert-Equal 0 $rSame.Diagnostics.UnexpectedRedirects.Count 'Same-origin relative redirect not cross-origin'

        $state.Mode = 'redirect-diff-port'
        $rPort = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $rPort.Results.CountRedirects 'Diff-port redirect count'
        Assert-Equal 1 $rPort.Diagnostics.UnexpectedRedirects.Count 'Diff-port must be flagged cross-origin'
        Assert-Equal 65432 $rPort.Diagnostics.UnexpectedRedirects[0].TargetPort 'Diff-port target port'

        $state.Mode = 'redirect-missing-location'
        $rMiss = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $rMiss.Results.CountRedirects 'Missing location redirect count'
        Assert-Equal 1 $rMiss.Diagnostics.UnexpectedRedirects.Count 'Missing location recorded'
        Assert-Equal 'MissingLocation' $rMiss.Diagnostics.UnexpectedRedirects[0].Classification 'MissingLocation classification'

        $state.Mode = 'redirect-malformed-location'
        $rMal = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 0 $rMal.Results.SuccessfulRequests 'Malformed location must never succeed'
        Assert-Equal 1 $rMal.Results.CountRedirects 'Malformed location redirect count'
        Assert-Equal 1 $rMal.Diagnostics.UnexpectedRedirects.Count 'Malformed location recorded'
        Assert-Equal 'MalformedLocation' $rMal.Diagnostics.UnexpectedRedirects[0].Classification 'MalformedLocation classification'
        $malJson = $rMal | ConvertTo-Json -Depth 6
        Assert-True ($malJson -notmatch '\[bad') 'Raw malformed Location must not leak into report'

        $state.Mode = 'redirect-with-json-body'
        $rBody = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 0 $rBody.Results.SuccessfulRequests 'Redirect with JSON body must not succeed'
        Assert-Equal 1 $rBody.Results.CountRedirects 'Redirect with JSON body count'

        $state.Mode = '300-unexpected'
        $r300 = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $r300.Results.CountUnexpected3xx '300 Unexpected3xx count'
        Assert-Equal 0 $r300.Results.CountRedirects '300 not counted as redirect'
    }

    Test-Case 'HTTP: HTML 200 rejected as UnexpectedContentType; 400/429/500/503 classified' {
        $state.Mode = 'html200'
        $rh = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $rh.Diagnostics.FailureCategories['UnexpectedContentType'] 'HTML 200 category'

        foreach ($code in @(400, 429, 500, 503)) {
            $state.Mode = "$code"
            $r = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
            Assert-Equal 0 $r.Results.SuccessfulRequests "HTTP $code must fail"
        }
    }

    Test-Case 'Global deadline: stops run, marks incomplete, preserves partial samples, and separates from RequestTimeout' {
        $state.Mode = 'slow-700'
        $state.RequestCount = 0
        $rDeadline = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 10 -WarmupCount 2 -TimeoutSeconds 5 -MaxDurationSeconds 1
        Assert-True (-not $rDeadline.Results.IsComplete) 'Run cut short by deadline must not be complete'
        Assert-Equal 'AbortedByDeadline' $rDeadline.Results.ExecutionState 'ExecutionState AbortedByDeadline'
        Assert-Equal 'RunDeadlineExceeded' $rDeadline.Results.TerminationReason 'TerminationReason RunDeadlineExceeded'
        Assert-True ($state.RequestCount -lt 12) "Deadline must stop starting new requests (sent $($state.RequestCount))"
        Assert-True ($rDeadline.Diagnostics.FailureCategories.ContainsKey('RunDeadlineExceeded') -or $rDeadline.Results.AttemptedRequestCount -lt $rDeadline.Results.RequestedRequestCount) 'Must record deadline termination'
    }

    Test-Case 'HTTP: strict UTF-8 rejects invalid bytes, BOM, and unsupported charset; accepts Unicode and quoted utf-8' {
        $state.Mode = 'invalid-utf8'
        $rBad = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 0 $rBad.Results.SuccessfulRequests 'Invalid UTF-8 must not succeed'
        Assert-Equal 1 $rBad.Diagnostics.FailureCategories['InvalidEncoding'] 'Invalid UTF-8 category'

        $state.Mode = 'utf8-bom'
        $rBom = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $rBom.Diagnostics.FailureCategories['InvalidEncoding'] 'UTF-8 BOM rejected per RFC 8259 8.1'

        $state.Mode = 'bad-charset'
        $rCs = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $rCs.Diagnostics.FailureCategories['InvalidEncoding'] 'Unsupported charset rejected'

        $state.Mode = 'ok-unicode'
        $rUni = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5
        Assert-Equal 1 $rUni.Results.SuccessfulRequests 'Valid Unicode + quoted utf-8 charset should succeed'
    }

    Test-Case 'Deadline: partial measured run preserves first valid sample and stops on second request' {
        $state.Mode = 'first-ok-then-slow'
        $state.RequestCount = 0
        $rPart = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 3 -WarmupCount 0 -TimeoutSeconds 5 -MaxDurationSeconds 1
        Assert-True (-not $rPart.Results.IsComplete) 'Partial run must be incomplete'
        Assert-Equal 'AbortedByDeadline' $rPart.Results.ExecutionState 'ExecutionState AbortedByDeadline'
        Assert-Equal 1 $rPart.Results.SuccessfulRequests 'First valid sample must be preserved'
        Assert-True ($rPart.Results.AttemptedRequestCount -lt 3) 'Should stop before 3rd request'
    }

    Test-Case 'Deadline: overrun during final synchronous validation marks run AbortedByDeadline' {
        $state.Mode = 'ok'
        $slowValidator = {
            param([AllowEmptyString()][string]$Json, [int]$ExpectedPage = 0, [int]$ExpectedPageSize = 0)
            Start-Sleep -Milliseconds 2500
            return 'Success'
        }
        $rOver = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 1 -WarmupCount 0 -TimeoutSeconds 5 -MaxDurationSeconds 2 -CatalogProductsValidator $slowValidator
        Assert-Equal 1 $rOver.Results.SuccessfulRequests 'HTTP response was valid and preserved by the injected validator'
        Assert-True (-not $rOver.Results.IsComplete) 'Run crossing deadline in validation must not be complete'
        Assert-Equal 'AbortedByDeadline' $rOver.Results.ExecutionState 'ExecutionState AbortedByDeadline'
        Assert-Equal 'RunDeadlineExceededDuringValidation' $rOver.Results.TerminationReason 'TerminationReason RunDeadlineExceededDuringValidation'
    }

    Test-Case 'Warmup: failed warm-up stops baseline cleanly with WarmupFailed termination' {
        $state.Mode = '500'
        $rW = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 3 -WarmupCount 1 -TimeoutSeconds 5 -MaxDurationSeconds 10
        Assert-True (-not $rW.Results.IsComplete) 'Failed warm-up must not mark run complete'
        Assert-Equal 'WarmupFailed' $rW.Results.TerminationReason 'TerminationReason WarmupFailed'
        Assert-Equal 0 $rW.Results.AttemptedRequestCount 'Measured requests must not start after failed warm-up'
    }

    Test-Case 'JSON output file is written, valid JSON, and omits secrets/bodies' {
        $state.Mode = 'ok'
        $outPath = Join-Path ([System.IO.Path]::GetTempPath()) ("wp02d-report-" + [guid]::NewGuid().ToString('N') + '.json')
        try {
            $null = Invoke-RetailFlowCatalogBaseline -BaseUrl $base -StoreSlug 'cedar' -RequestCount 2 -WarmupCount 0 -TimeoutSeconds 5 -OutputPath $outPath
            Assert-True (Test-Path -LiteralPath $outPath -PathType Leaf) 'JSON report file missing'
            $jsonText = Get-Content -LiteralPath $outPath -Raw
            $parsed = ConvertFrom-Json -InputObject $jsonText -ErrorAction Stop
            Assert-Equal '1.0' $parsed.SchemaVersion 'SchemaVersion'
            Assert-Equal 'sequential' $parsed.Configuration.ExecutionMode 'ExecutionMode'
            Assert-True ($jsonText -notmatch 'Handcrafted ceramic mug') 'Response body must never appear in report'
            Assert-True ($jsonText -notmatch '"(Authorization|Cookie|Set-Cookie)"|Bearer\s+') 'Sensitive headers/tokens must not appear in serialized JSON report'
        }
        finally {
            if (Test-Path -LiteralPath $outPath) { Remove-Item -LiteralPath $outPath -Force }
        }
    }
}
finally {
    if ($null -ne $state) { $state.Stop = $true }
    try { $listener.Stop() } catch { }
    if ($ps) { try { $ps.Stop() } catch { }; try { $ps.Dispose() } catch { } }
    if ($rs) { try { $rs.Close() } catch { }; try { $rs.Dispose() } catch { } }
}

Write-Host "Summary: Passed=$script:Passed Failed=$script:Failed Skipped=0"
if ($script:Failed -gt 0) { exit 1 }
