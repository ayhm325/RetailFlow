[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path (Split-Path -Parent $PSScriptRoot) "PublishProduct.Validation.psm1"
Import-Module -Name $modulePath -Force

$publishScriptPath = Join-Path (Split-Path -Parent $PSScriptRoot) "publish-product.ps1"
. $publishScriptPath

$testRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("RetailFlow.PublishProduct.Tests." + [guid]::NewGuid().ToString("N"))
$dist = Join-Path $testRoot "dist"
$public = Join-Path $testRoot "public"
$distAssets = Join-Path $dist "assets"
$distSampleBrand = Join-Path (Join-Path $dist "brand") "sample"
$publicSampleBrand = Join-Path (Join-Path $public "brand") "sample"
$publicLogo = Join-Path $publicSampleBrand "logo-compact.svg"
$distLogo = Join-Path $distSampleBrand "logo-compact.svg"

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

    # Native command invocation regression tests (WP-CI-02)
    $nodeExecutable = Get-NativeCommandPath -Name "node"

    # Test A: stderr with successful exit (exit code 0)
    $ErrorActionPreference = "Stop"
    $testAOutput = @(Invoke-NativeCommand -FilePath $nodeExecutable -Arguments @("-e", "console.error('vite-reporter warning on stderr'); process.exit(0);") -WorkingDirectory $testRoot -DisplayName "Test A stderr success" 6>&1 | ForEach-Object { "$_" })
    if ($ErrorActionPreference -ne "Stop") {
        throw "Test A failed: ErrorActionPreference was not restored to Stop (actual: $ErrorActionPreference)."
    }
    if (-not ($testAOutput -match "vite-reporter warning on stderr")) {
        throw "Test A failed: stderr diagnostic output was not preserved in logs."
    }
    Write-Host "PASS: Invoke-NativeCommand Test A (stderr with exit code 0)"

    # Test B: stderr with failed exit (exit code 23)
    $ErrorActionPreference = "Stop"
    $testBOutput = New-Object System.Collections.Generic.List[string]
    Assert-ExpectedFailure -Name "Invoke-NativeCommand Test B (stderr with exit code 23)" -ExpectedMessage "failed with exit code 23" -Action {
        Invoke-NativeCommand -FilePath $nodeExecutable -Arguments @("-e", "console.error('fatal native stderr error'); process.exit(23);") -WorkingDirectory $testRoot -DisplayName "Test B stderr failure" 6>&1 | ForEach-Object {
            $testBOutput.Add("$_")
        }
    }
    if ($ErrorActionPreference -ne "Stop") {
        throw "Test B failed: ErrorActionPreference was not restored to Stop (actual: $ErrorActionPreference)."
    }
    if (-not ($testBOutput -match "fatal native stderr error")) {
        throw "Test B failed: stderr diagnostic output was not preserved on failure."
    }

    # Test C: stdout with successful exit (exit code 0)
    $ErrorActionPreference = "Stop"
    $testCOutput = @(Invoke-NativeCommand -FilePath $nodeExecutable -Arguments @("-e", "console.log('standard output line'); process.exit(0);") -WorkingDirectory $testRoot -DisplayName "Test C stdout success" 6>&1 | ForEach-Object { "$_" })
    if ($ErrorActionPreference -ne "Stop") {
        throw "Test C failed: ErrorActionPreference was not restored to Stop (actual: $ErrorActionPreference)."
    }
    if (-not ($testCOutput -match "standard output line")) {
        throw "Test C failed: stdout output was not preserved."
    }
    Write-Host "PASS: Invoke-NativeCommand Test C (stdout with exit code 0)"

    # Test D: missing executable or process-start failure
    $ErrorActionPreference = "Stop"
    $missingExecutable = Join-Path $testRoot "nonexistent-command-retailflow.exe"
    $testDFailed = $false
    try {
        Invoke-NativeCommand -FilePath $missingExecutable -Arguments @("--version") -WorkingDirectory $testRoot -DisplayName "Test D missing executable" | Out-Null
    }
    catch {
        if ([string]::IsNullOrWhiteSpace($_.Exception.Message)) {
            throw "Test D failed: missing executable raised an empty error message."
        }
        $testDFailed = $true
    }
    if (-not $testDFailed) {
        throw "Test D failed: missing executable did not raise an error."
    }
    if ($ErrorActionPreference -ne "Stop") {
        throw "Test D failed: ErrorActionPreference was not restored to Stop (actual: $ErrorActionPreference)."
    }
    Write-Host "PASS: Invoke-NativeCommand Test D (missing executable)"

    Write-Host "All publish-output and native-command validation tests passed."
}
finally {
    if (Test-Path -LiteralPath $testRoot -PathType Container) {
        Remove-Item -LiteralPath $testRoot -Recurse -Force
    }
}
