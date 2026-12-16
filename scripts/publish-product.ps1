[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Get-NativeCommandPath {
    param([Parameter(Mandatory = $true)][string]$Name)

    $command = Get-Command -Name $Name -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1

    if ($null -eq $command) {
        throw "Required native command was not found on PATH: $Name"
    }

    $commandPath = $command.Source
    if ([string]::IsNullOrWhiteSpace($commandPath)) {
        $commandPath = $command.Definition
    }

    if ([string]::IsNullOrWhiteSpace($commandPath)) {
        throw "Native command path could not be resolved: $Name"
    }

    return $commandPath
}

function Invoke-NativeCommand {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$WorkingDirectory,
        [Parameter(Mandatory = $true)][string]$DisplayName
    )

    Write-Host "==> $DisplayName"

    $resolvedCommand = Get-Command -Name $FilePath -ErrorAction Stop | Select-Object -First 1
    if ($null -eq $resolvedCommand) {
        throw "Native command could not be resolved: $FilePath"
    }

    $previousErrorActionPreference = $ErrorActionPreference
    $hasNativePref = $null -ne (Get-Variable -Name PSNativeCommandUseErrorActionPreference -ErrorAction SilentlyContinue)
    if ($hasNativePref) {
        $previousNativePref = $PSNativeCommandUseErrorActionPreference
    }

    $launchFailure = $null
    $commandExitCode = $null

    Push-Location -LiteralPath $WorkingDirectory
    try {
        # Native commands (such as Vite / npm) legitimately write warnings or progress
        # to stderr while exiting 0. Temporarily use Continue so stderr ErrorRecords
        # do not abort under $ErrorActionPreference = "Stop", while keeping
        # $LASTEXITCODE authoritative.
        $ErrorActionPreference = "Continue"
        if ($hasNativePref) {
            $PSNativeCommandUseErrorActionPreference = $false
        }

        $global:LASTEXITCODE = $null
        & $FilePath @Arguments 2>&1 | ForEach-Object {
            if ($_ -is [System.Management.Automation.ErrorRecord]) {
                if ($_.FullyQualifiedErrorId -eq "NativeCommandError" -or
                    $_.FullyQualifiedErrorId -eq "NativeCommandErrorMessage" -or
                    $_.Exception -is [System.Management.Automation.RemoteException]) {
                    Write-Host $_.Exception.Message
                }
                else {
                    if ($null -eq $launchFailure) {
                        $launchFailure = $_
                    }
                    Write-Host $_.Exception.Message
                }
            }
            else {
                Write-Host "$_"
            }
        }
        $commandExitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
        if ($hasNativePref) {
            $PSNativeCommandUseErrorActionPreference = $previousNativePref
        }
        Pop-Location
    }

    if ($null -ne $launchFailure) {
        throw "Failed to execute $DisplayName ('$FilePath'): $($launchFailure.Exception.Message)"
    }

    if ($null -eq $commandExitCode -or $commandExitCode -ne 0) {
        throw "$DisplayName failed with exit code $commandExitCode."
    }
}

function Assert-SafePublishOutputPath {
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$OutputPath
    )

    $expectedPath = [System.IO.Path]::GetFullPath((Join-Path $RepositoryRoot "artifacts/publish/RetailFlow.Api"))
    $actualPath = [System.IO.Path]::GetFullPath($OutputPath)

    if ([System.IO.Path]::DirectorySeparatorChar -eq '\') {
        $comparison = [System.StringComparison]::OrdinalIgnoreCase
    }
    else {
        $comparison = [System.StringComparison]::Ordinal
    }

    if (-not $actualPath.Equals($expectedPath, $comparison)) {
        throw "Refusing to use an unexpected publish output path."
    }

    $relativeParts = @("artifacts", "publish", "RetailFlow.Api")
    $currentPath = $RepositoryRoot

    foreach ($part in $relativeParts) {
        $currentPath = Join-Path $currentPath $part

        if (Test-Path -LiteralPath $currentPath) {
            $item = Get-Item -LiteralPath $currentPath -Force
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Refusing to clean a publish path containing a reparse point: '$currentPath'."
            }

            if ($currentPath -ne $expectedPath -and -not $item.PSIsContainer) {
                throw "Publish output parent is not a directory: '$currentPath'."
            }

            if ($currentPath -eq $expectedPath -and -not $item.PSIsContainer) {
                throw "Publish output path exists as a file: '$currentPath'."
            }
        }
    }

    return $expectedPath
}

if ($MyInvocation.InvocationName -eq ".") {
    return
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$modulePath = Join-Path $PSScriptRoot "PublishProduct.Validation.psm1"
Import-Module -Name $modulePath -Force

$webDirectory = Join-Path $repositoryRoot "web"
$publicDirectory = Join-Path $webDirectory "public"
$distDirectory = Join-Path $webDirectory "dist"
$projectPath = Join-Path $repositoryRoot "src/RetailFlow.Api/RetailFlow.Api.csproj"
$outputDirectory = Join-Path $repositoryRoot "artifacts/publish/RetailFlow.Api"

foreach ($requiredPath in @(
    (Join-Path $repositoryRoot "global.json"),
    (Join-Path $webDirectory "package.json"),
    (Join-Path $webDirectory "package-lock.json"),
    $projectPath
)) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required repository input is missing: '$requiredPath'."
    }
}

$nodeCommand = Get-NativeCommandPath -Name "node"
if ([System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT) {
    $npmCommand = Get-NativeCommandPath -Name "npm.cmd"
}
else {
    $npmCommand = Get-NativeCommandPath -Name "npm"
}
$dotnetCommand = Get-NativeCommandPath -Name "dotnet"

Push-Location -LiteralPath $repositoryRoot
try {
    Invoke-NativeCommand -FilePath $nodeCommand -Arguments @("--version") -WorkingDirectory $repositoryRoot -DisplayName "Check Node.js version"
    Invoke-NativeCommand -FilePath $npmCommand -Arguments @("--version") -WorkingDirectory $repositoryRoot -DisplayName "Check npm version"
    Invoke-NativeCommand -FilePath $dotnetCommand -Arguments @("--version") -WorkingDirectory $repositoryRoot -DisplayName "Resolve .NET SDK from global.json"

    Invoke-NativeCommand -FilePath $npmCommand -Arguments @("ci") -WorkingDirectory $webDirectory -DisplayName "Install frontend dependencies from package-lock.json"
    Invoke-NativeCommand -FilePath $npmCommand -Arguments @("run", "build") -WorkingDirectory $webDirectory -DisplayName "Build React production assets"

    $frontendResult = Assert-RetailFlowFrontendOutput -Directory $distDirectory -PublicDirectory $publicDirectory
    Write-Host "Frontend output validated: $($frontendResult.FileCount) files, $($frontendResult.TotalBytes) bytes."

    Invoke-NativeCommand -FilePath $dotnetCommand -Arguments @("restore", "src/RetailFlow.Api/RetailFlow.Api.csproj", "--locked-mode") -WorkingDirectory $repositoryRoot -DisplayName "Restore Product Host dependencies in locked mode"

    $safeOutputDirectory = Assert-SafePublishOutputPath -RepositoryRoot $repositoryRoot -OutputPath $outputDirectory
    if (Test-Path -LiteralPath $safeOutputDirectory) {
        Remove-Item -LiteralPath $safeOutputDirectory -Recurse -Force
    }

    Invoke-NativeCommand -FilePath $dotnetCommand -Arguments @("publish", "src/RetailFlow.Api/RetailFlow.Api.csproj", "--configuration", "Release", "--no-restore", "--output", $safeOutputDirectory) -WorkingDirectory $repositoryRoot -DisplayName "Publish ASP.NET Core Product Host (Release)"

    $webRoot = Join-Path $safeOutputDirectory "wwwroot"
    if (-not (Test-Path -LiteralPath $webRoot -PathType Container)) {
        New-Item -ItemType Directory -Path $webRoot -Force | Out-Null
    }

    $distItems = @(Get-ChildItem -LiteralPath $distDirectory -Force)
    foreach ($item in $distItems) {
        $destination = Join-Path $webRoot $item.Name
        Copy-Item -LiteralPath $item.FullName -Destination $destination -Recurse -Force
    }

    $assembledResult = Assert-RetailFlowFrontendOutput -Directory $webRoot -PublicDirectory $publicDirectory
    $publishFiles = @(Get-ChildItem -LiteralPath $safeOutputDirectory -File -Recurse -Force)
    [long]$publishBytes = 0
    foreach ($file in $publishFiles) {
        $publishBytes += [long]$file.Length
    }

    Write-Host ""
    Write-Host "Publish artifact assembled successfully."
    Write-Host "Output: artifacts/publish/RetailFlow.Api"
    Write-Host "Frontend files: $($assembledResult.FileCount)"
    Write-Host "Publish files: $($publishFiles.Count)"
    Write-Host "Publish size: $publishBytes bytes"
}
finally {
    Pop-Location
}
