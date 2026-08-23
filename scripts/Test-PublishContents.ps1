[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $PublishDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$PublishDirectory = [IO.Path]::GetFullPath($PublishDirectory)
if (-not (Test-Path -LiteralPath $PublishDirectory -PathType Container)) {
    throw "Publish directory was not found: '$PublishDirectory'."
}

$expectedApplicationPath = Join-Path $PublishDirectory 'DesktopFolders.exe'
$files = @(Get-ChildItem -LiteralPath $PublishDirectory -File -Recurse -Force)
$directories = @(Get-ChildItem -LiteralPath $PublishDirectory -Directory -Recurse -Force)
$hasExpectedApplication = $files.Count -eq 1 -and
    [IO.Path]::GetFullPath($files[0].FullName).Equals(
        [IO.Path]::GetFullPath($expectedApplicationPath),
        [StringComparison]::OrdinalIgnoreCase)

if (-not $hasExpectedApplication -or $directories.Count -ne 0) {
    $relativeEntries = @(
        Get-ChildItem -LiteralPath $PublishDirectory -Force -Recurse |
            ForEach-Object { $_.FullName.Substring($PublishDirectory.Length).TrimStart('\') } |
            Sort-Object)
    throw "Publish directory must contain exactly one file named 'DesktopFolders.exe' at its root; found: $($relativeEntries -join ', ')."
}

if ($files[0].Length -le 0) {
    throw "Published application is empty: '$expectedApplicationPath'."
}

Write-Output ([IO.Path]::GetFullPath($expectedApplicationPath))
