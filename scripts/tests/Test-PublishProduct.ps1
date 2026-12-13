[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "..\PublishProduct.Validation.psm1"
Import-Module -Name $modulePath -Force

$testRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("RetailFlow.PublishProduct.Tests." + [guid]::NewGuid().ToString("N"))
$dist = Join-Path $testRoot "dist"
$public = Join-Path $testRoot "public"
$distAssets = Join-Path $dist "assets"
$distBrand = Join-Path $dist "brand"
$distNexaCore = Join-Path $distBrand "nexacore"
$publicBrand = Join-Path $public "brand"
$publicNexaCore = Join-Path $publicBrand "nexacore"
$publicLogo = Join-Path $publicNexaCore "logo-compact.svg"
$distLogo = Join-Path $distNexaCore "logo-compact.svg"

function Write-TestFile {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Content
    )

    $parent = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }

    [System.IO.File]::WriteAllText($Path, $Content, [System.Text.Encoding]::UTF8)
}

function Assert-ExpectedFailure {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][scriptblock]$Action
    )

    $didFail = $false
    try {
        & $Action | Out-Null
    }
    catch {
        $didFail = $true
    }

    if (-not $didFail) {
        throw "Expected validation failure was not detected: $Name"
    }

    Write-Host "PASS: $Name"
}

try {
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    New-Item -ItemType Directory -Path $public -Force | Out-Null

    Write-TestFile -Path (Join-Path $dist "index.html") -Content @'
<!doctype html>
<html>
<head>
  <link rel="stylesheet" href="/assets/site.css">
  <link rel="icon" href="/favicon.svg">
  <link rel="preconnect" href="https://fonts.example.test">
</head>
<body>
  <script type="module" src="/assets/app.js"></script>
</body>
</html>
'@
    Write-TestFile -Path (Join-Path $dist "assets\site.css") -Content "body { margin: 0; }"
    Write-TestFile -Path (Join-Path $dist "assets\app.js") -Content "console.log('production');"
    Write-TestFile -Path (Join-Path $dist "favicon.svg") -Content "<svg xmlns='http://www.w3.org/2000/svg'></svg>"
    Write-TestFile -Path (Join-Path $public "brand\nexacore\logo-compact.svg") -Content "<svg></svg>"
    Write-TestFile -Path (Join-Path $dist "brand\nexacore\logo-compact.svg") -Content "<svg></svg>"

    $valid = Assert-RetailFlowFrontendOutput -Directory $dist -PublicDirectory $public
    if ($valid.References.Count -ne 3) {
        throw "Expected three local HTML asset references; found $($valid.References.Count)."
    }
    Write-Host "PASS: valid production output and external URL handling"

    Remove-Item -LiteralPath (Join-Path $dist "index.html") -Force
    Assert-ExpectedFailure -Name "missing index.html" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<script type="module" src="/assets/missing.js"></script>'
    Assert-ExpectedFailure -Name "missing JavaScript bundle" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<link rel="stylesheet" href="/assets/missing.css">'
    Assert-ExpectedFailure -Name "missing CSS bundle" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<link rel="stylesheet" href="/assets/site.css">'
    Remove-Item -LiteralPath (Join-Path $dist "brand\nexacore\logo-compact.svg") -Force
    Assert-ExpectedFailure -Name "missing Vite public asset" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist -PublicDirectory $public | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<script type="module" src="/@vite/client"></script>'
    Assert-ExpectedFailure -Name "Vite development client/HMR reference" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<script type="module" src="/%2e%2e/outside.js"></script>'
    Assert-ExpectedFailure -Name "encoded path traversal" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-Host "All publish-output validation tests passed."
}
finally {
    if (Test-Path -LiteralPath $testRoot -PathType Container) {
        Remove-Item -LiteralPath $testRoot -Recurse -Force
    }
}
