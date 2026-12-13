[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path (Split-Path -Parent $PSScriptRoot) "PublishProduct.Validation.psm1"
Import-Module -Name $modulePath -Force

$testRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("RetailFlow.PublishProduct.Tests." + [guid]::NewGuid().ToString("N"))
$dist = Join-Path $testRoot "dist"
$public = Join-Path $testRoot "public"
$distAssets = Join-Path $dist "assets"
$distNexaCore = Join-Path (Join-Path $dist "brand") "nexacore"
$publicNexaCore = Join-Path (Join-Path $public "brand") "nexacore"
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
        [Parameter(Mandatory = $true)][string]$ExpectedMessage,
        [Parameter(Mandatory = $true)][scriptblock]$Action
    )

    $didFail = $false
    try {
        & $Action | Out-Null
    }
    catch {
        $actualMessage = $_.Exception.Message
        if ($actualMessage -notlike "*$ExpectedMessage*") {
            throw "Unexpected validation failure for '$Name'. Expected '$ExpectedMessage'; received '$actualMessage'."
        }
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
    Write-TestFile -Path (Join-Path $distAssets "site.css") -Content "body { margin: 0; }"
    Write-TestFile -Path (Join-Path $distAssets "app.js") -Content "console.log('production');"
    Write-TestFile -Path (Join-Path $dist "favicon.svg") -Content "<svg xmlns='http://www.w3.org/2000/svg'></svg>"
    Write-TestFile -Path $publicLogo -Content "<svg></svg>"
    Write-TestFile -Path $distLogo -Content "<svg></svg>"

    $valid = Assert-RetailFlowFrontendOutput -Directory $dist -PublicDirectory $public
    if ($valid.References.Count -ne 3) {
        throw "Expected three local HTML asset references; found $($valid.References.Count)."
    }
    Write-Host "PASS: valid production output and external URL handling"

    Remove-Item -LiteralPath (Join-Path $dist "index.html") -Force
    Assert-ExpectedFailure -Name "missing index.html" -ExpectedMessage "missing index.html" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<script type="module" src="/assets/missing.js"></script>'
    Assert-ExpectedFailure -Name "missing JavaScript bundle" -ExpectedMessage "does not exist" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<link rel="stylesheet" href="/assets/missing.css">'
    Assert-ExpectedFailure -Name "missing CSS bundle" -ExpectedMessage "does not exist" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<link rel="stylesheet" href="/assets/site.css">'
    Remove-Item -LiteralPath $distLogo -Force
    Assert-ExpectedFailure -Name "missing Vite public asset" -ExpectedMessage "Required Vite public asset is missing" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist -PublicDirectory $public | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<script type="module" src="/@vite/client"></script>'
    Assert-ExpectedFailure -Name "Vite development client/HMR reference" -ExpectedMessage "Vite development/HMR" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<script type="module" src="/%2e%2e/outside.js"></script>'
    Assert-ExpectedFailure -Name "encoded path traversal" -ExpectedMessage "Path traversal" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<script type="module" src="javascript:alert(1)"></script>'
    Assert-ExpectedFailure -Name "unsupported URL scheme" -ExpectedMessage "Unsupported URL scheme" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-TestFile -Path (Join-Path $dist "index.html") -Content '<link rel="stylesheet" href="\assets\site.css">'
    Assert-ExpectedFailure -Name "backslash asset path" -ExpectedMessage "Backslashes are not allowed" -Action {
        Assert-RetailFlowFrontendOutput -Directory $dist | Out-Null
    }

    Write-Host "All publish-output validation tests passed."
}
finally {
    if (Test-Path -LiteralPath $testRoot -PathType Container) {
        Remove-Item -LiteralPath $testRoot -Recurse -Force
    }
}
