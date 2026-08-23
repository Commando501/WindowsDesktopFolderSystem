[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $Tag
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$semVerPattern = '^v(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)(?:-(?<prerelease>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+(?<build>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$'
$match = [regex]::Match($Tag, $semVerPattern, [Text.RegularExpressions.RegexOptions]::CultureInvariant)
if (-not $match.Success) {
    throw "Tag '$Tag' must be v-prefixed SemVer."
}

$prerelease = $match.Groups['prerelease'].Value
if (-not [string]::IsNullOrEmpty($prerelease)) {
    foreach ($identifier in $prerelease.Split('.')) {
        if ($identifier -match '^[0-9]+$' -and $identifier.Length -gt 1 -and $identifier[0] -eq '0') {
            throw "Tag '$Tag' is not valid SemVer; numeric prerelease identifiers must not contain leading zeroes."
        }
    }
}

$version = $Tag.Substring(1)
$installerName = "DesktopFolders-Setup-$version.exe"
[pscustomobject]@{
    Version = $version
    Channel = if ([string]::IsNullOrEmpty($prerelease)) { 'Stable' } else { 'Prerelease' }
    InstallerName = $installerName
    ChecksumName = "$installerName.sha256"
    ReleaseStage = "./artifacts/release/$version"
}
