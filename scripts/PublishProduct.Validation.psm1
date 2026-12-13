Set-StrictMode -Version Latest

function Get-RetailFlowHtmlAttributeValue {
    param(
        [Parameter(Mandatory = $true)][string]$Tag,
        [Parameter(Mandatory = $true)][string]$Name
    )

    $escapedName = [regex]::Escape($Name)
    $pattern = '(?is)(?:^|\s)' + $escapedName + '\s*=\s*(?:"(?<double>[^"]*)"|''(?<single>[^'']*)''|(?<bare>[^\s>]+))'
    $match = [regex]::Match($Tag, $pattern)

    if (-not $match.Success) {
        return $null
    }

    foreach ($groupName in @("double", "single", "bare")) {
        if ($match.Groups[$groupName].Success) {
            return [System.Net.WebUtility]::HtmlDecode($match.Groups[$groupName].Value)
        }
    }

    return $null
}

function Resolve-RetailFlowLocalAssetReference {
    param(
        [Parameter(Mandatory = $true)][string]$Reference,
        [Parameter(Mandatory = $true)][string]$RootPath,
        [Parameter(Mandatory = $true)][string]$RootPrefix,
        [Parameter(Mandatory = $true)][System.StringComparison]$PathComparison
    )

    $value = [System.Net.WebUtility]::HtmlDecode($Reference).Trim()
    if ([string]::IsNullOrWhiteSpace($value) -or $value.StartsWith("#", [System.StringComparison]::Ordinal)) {
        return $null
    }

    if ($value -match '^(?i:https?:|data:|blob:|mailto:|tel:|//)') {
        return $null
    }

    if ($value -match '^[A-Za-z][A-Za-z0-9+.-]*:') {
        throw "Unsupported URL scheme in local frontend asset reference: '$Reference'."
    }

    $pathPart = ($value -split '#', 2)[0]
    $pathPart = ($pathPart -split '\?', 2)[0]
    if ([string]::IsNullOrWhiteSpace($pathPart)) {
        return $null
    }

    try {
        $decodedPath = [System.Uri]::UnescapeDataString($pathPart)
    }
    catch {
        throw "Invalid URL encoding in frontend asset reference: '$Reference'."
    }

    if ($decodedPath.Contains('\')) {
        throw "Backslashes are not allowed in frontend asset references: '$Reference'."
    }

    $segments = $decodedPath -split '/'
    foreach ($segment in $segments) {
        if ($segment -eq "..") {
            throw "Path traversal is not allowed in frontend asset references: '$Reference'."
        }
    }

    $relativePath = $decodedPath.TrimStart([char[]]@('/'))
    if ([string]::IsNullOrWhiteSpace($relativePath)) {
        return $null
    }

    $nativeRelativePath = $relativePath.Replace('/', [System.IO.Path]::DirectorySeparatorChar)
    $candidatePath = [System.IO.Path]::GetFullPath((Join-Path $RootPath $nativeRelativePath))

    if (-not $candidatePath.StartsWith($RootPrefix, $PathComparison)) {
        throw "Frontend asset reference resolves outside the output directory: '$Reference'."
    }

    if (-not (Test-Path -LiteralPath $candidatePath -PathType Leaf)) {
        throw "Frontend asset reference '$Reference' does not exist under '$RootPath'."
    }

    return $candidatePath
}

function Assert-RetailFlowFrontendOutput {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Directory,
        [string]$PublicDirectory
    )

    if (-not (Test-Path -LiteralPath $Directory -PathType Container)) {
        throw "Frontend output directory does not exist: '$Directory'."
    }

    $rootPath = [System.IO.Path]::GetFullPath((Resolve-Path -LiteralPath $Directory).Path)
    $rootPath = $rootPath.TrimEnd([char[]]@(
        [System.IO.Path]::DirectorySeparatorChar,
        [System.IO.Path]::AltDirectorySeparatorChar
    ))

    if ([System.IO.Path]::DirectorySeparatorChar -eq '\') {
        $pathComparison = [System.StringComparison]::OrdinalIgnoreCase
    }
    else {
        $pathComparison = [System.StringComparison]::Ordinal
    }

    $rootPrefix = $rootPath + [System.IO.Path]::DirectorySeparatorChar
    $indexPath = Join-Path $rootPath "index.html"

    if (-not (Test-Path -LiteralPath $indexPath -PathType Leaf)) {
        throw "Frontend output is missing index.html: '$indexPath'."
    }

    $html = [System.IO.File]::ReadAllText($indexPath)
    if ($html -match '(?i)(/@vite/client|@vite/client|__vite_ping|vite-hmr|/src/main\.(tsx?|jsx?))') {
        throw "Production index.html contains a Vite development/HMR reference."
    }

    $references = New-Object System.Collections.Generic.List[object]
    $tagMatches = [regex]::Matches($html, '(?is)<(?<element>script|link)\b[^>]*>')

    foreach ($tagMatch in $tagMatches) {
        $element = $tagMatch.Groups["element"].Value.ToLowerInvariant()
        $tag = $tagMatch.Value
        $attributeName = if ($element -eq "script") { "src" } else { "href" }
        $reference = Get-RetailFlowHtmlAttributeValue -Tag $tag -Name $attributeName

        if ([string]::IsNullOrWhiteSpace($reference)) {
            continue
        }

        $resolvedPath = Resolve-RetailFlowLocalAssetReference -Reference $reference -RootPath $rootPath -RootPrefix $rootPrefix -PathComparison $pathComparison

        if ($null -ne $resolvedPath) {
            $references.Add([PSCustomObject]@{
                Element = $element
                Attribute = $attributeName
                Url = $reference
                Path = $resolvedPath
            })
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($PublicDirectory)) {
        if (-not (Test-Path -LiteralPath $PublicDirectory -PathType Container)) {
            throw "Vite public directory does not exist: '$PublicDirectory'."
        }

        $publicRoot = [System.IO.Path]::GetFullPath((Resolve-Path -LiteralPath $PublicDirectory).Path)
        $publicRoot = $publicRoot.TrimEnd([char[]]@(
            [System.IO.Path]::DirectorySeparatorChar,
            [System.IO.Path]::AltDirectorySeparatorChar
        ))

        $publicFiles = @(Get-ChildItem -LiteralPath $publicRoot -File -Recurse -Force)
        foreach ($publicFile in $publicFiles) {
            $relativePath = $publicFile.FullName.Substring($publicRoot.Length).TrimStart([char[]]@(
                [System.IO.Path]::DirectorySeparatorChar,
                [System.IO.Path]::AltDirectorySeparatorChar
            ))
            $destinationPath = [System.IO.Path]::GetFullPath((Join-Path $rootPath $relativePath))

            if (-not $destinationPath.StartsWith($rootPrefix, $pathComparison)) {
                throw "Public asset path resolves outside the frontend output directory: '$relativePath'."
            }

            if (-not (Test-Path -LiteralPath $destinationPath -PathType Leaf)) {
                throw "Required Vite public asset is missing from the output: '$relativePath'."
            }
        }
    }

    $files = @(Get-ChildItem -LiteralPath $rootPath -File -Recurse -Force)
    [long]$totalBytes = 0
    foreach ($file in $files) {
        $totalBytes += [long]$file.Length
    }

    return [PSCustomObject]@{
        Directory = $rootPath
        IndexPath = $indexPath
        References = $references.ToArray()
        FileCount = $files.Count
        TotalBytes = $totalBytes
    }
}

Export-ModuleMember -Function Assert-RetailFlowFrontendOutput
