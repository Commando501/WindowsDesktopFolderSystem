[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $Version,

    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $InstallerPath,

    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $ManifestPath,

    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $StagingDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$semVerPattern = '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$'
if ($Version -notmatch $semVerPattern) {
    throw "Version '$Version' is not valid SemVer."
}

foreach ($requiredPath in @($InstallerPath, $ManifestPath)) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required release input was not found: '$requiredPath'."
    }
}

$installerFile = Get-Item -LiteralPath (Resolve-Path -LiteralPath $InstallerPath)
$manifestFile = Get-Item -LiteralPath (Resolve-Path -LiteralPath $ManifestPath)
$expectedInstallerName = "DesktopFolders-Setup-$Version.exe"
if ($installerFile.Name -cne $expectedInstallerName) {
    throw "Installer must be named '$expectedInstallerName', not '$($installerFile.Name)'."
}
if ($manifestFile.Name -cne 'release-manifest.json') {
    throw "Manifest must be named 'release-manifest.json', not '$($manifestFile.Name)'."
}
if ($manifestFile.Length -gt 64KB) {
    throw 'Release manifest exceeds the 64 KiB staging limit.'
}

$manifest = Get-Content -LiteralPath $manifestFile.FullName -Raw | ConvertFrom-Json
$actualHash = (Get-FileHash -LiteralPath $installerFile.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
if ($manifest.schemaVersion -ne 1) {
    throw 'Release manifest schemaVersion must be 1.'
}
if ($manifest.version -cne $Version) {
    throw "Release manifest version '$($manifest.version)' does not match '$Version'."
}
if ($manifest.installerAssetName -cne $expectedInstallerName) {
    throw 'Release manifest installerAssetName does not match the installer.'
}
if ($manifest.sizeBytes -ne $installerFile.Length) {
    throw 'Release manifest sizeBytes does not match the installer.'
}
if ($manifest.sha256 -cne $actualHash) {
    throw 'Release manifest sha256 does not match the installer.'
}
if ($manifest.updateBehavior -cne 'download-then-prompt') {
    throw 'Release manifest updateBehavior must be download-then-prompt.'
}

$StagingDirectory = [IO.Path]::GetFullPath($StagingDirectory)
if (Test-Path -LiteralPath $StagingDirectory) {
    if (-not (Test-Path -LiteralPath $StagingDirectory -PathType Container)) {
        throw "Release staging path is not a directory: '$StagingDirectory'."
    }
    if ($null -ne (Get-ChildItem -LiteralPath $StagingDirectory -Force | Select-Object -First 1)) {
        throw "Release staging directory must be empty: '$StagingDirectory'."
    }
}
else {
    New-Item -ItemType Directory -Path $StagingDirectory | Out-Null
}

$stagedInstaller = Join-Path $StagingDirectory $expectedInstallerName
$stagedManifest = Join-Path $StagingDirectory 'release-manifest.json'
$checksumName = "$expectedInstallerName.sha256"
$stagedChecksum = Join-Path $StagingDirectory $checksumName

Copy-Item -LiteralPath $installerFile.FullName -Destination $stagedInstaller
Copy-Item -LiteralPath $manifestFile.FullName -Destination $stagedManifest
[IO.File]::WriteAllText(
    $stagedChecksum,
    "$actualHash  $expectedInstallerName" + [Environment]::NewLine,
    [Text.UTF8Encoding]::new($false))

$stagedNames = @(Get-ChildItem -LiteralPath $StagingDirectory -File |
    Select-Object -ExpandProperty Name |
    Sort-Object)
$expectedNames = @($expectedInstallerName, $checksumName, 'release-manifest.json') | Sort-Object
if (Compare-Object -ReferenceObject $expectedNames -DifferenceObject $stagedNames) {
    throw "Release staging contains unexpected or missing assets: $($stagedNames -join ', ')."
}

Write-Output $StagingDirectory
