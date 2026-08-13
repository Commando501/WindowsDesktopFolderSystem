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
    [string] $ReleaseUrl,

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string] $OutputPath,

    [Parameter()]
    [switch] $SigningRequired
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$') {
    throw "Version '$Version' is not valid SemVer."
}

$releaseUri = $null
if (-not [Uri]::TryCreate($ReleaseUrl, [UriKind]::Absolute, [ref] $releaseUri) -or
    $releaseUri.Scheme -ne 'https' -or
    $releaseUri.Host -ne 'github.com') {
    throw 'ReleaseUrl must be an absolute HTTPS URL on github.com.'
}

if (-not (Test-Path -LiteralPath $InstallerPath -PathType Leaf)) {
    throw "Installer was not found at '$InstallerPath'."
}

$InstallerPath = (Resolve-Path -LiteralPath $InstallerPath).Path
$installerFile = Get-Item -LiteralPath $InstallerPath
$hash = (Get-FileHash -LiteralPath $InstallerPath -Algorithm SHA256).Hash.ToLowerInvariant()
$signature = Get-AuthenticodeSignature -LiteralPath $InstallerPath
$signatureIsValid = $signature.Status -eq [System.Management.Automation.SignatureStatus]::Valid

if ($SigningRequired -and -not $signatureIsValid) {
    throw "Signing is required, but '$InstallerPath' does not have a valid Authenticode signature."
}

if (-not $PSBoundParameters.ContainsKey('OutputPath')) {
    $OutputPath = Join-Path $installerFile.DirectoryName 'release-manifest.json'
}

$OutputPath = [IO.Path]::GetFullPath($OutputPath)
$outputDirectory = Split-Path -Parent $OutputPath
New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null

$signerSubject = $null
$signerThumbprint = $null
if ($signatureIsValid) {
    $signerSubject = $signature.SignerCertificate.Subject
    $signerThumbprint = $signature.SignerCertificate.Thumbprint
}

$manifest = [ordered]@{
    schemaVersion = 1
    version = $Version
    releaseUrl = $ReleaseUrl
    installerAssetName = $installerFile.Name
    sha256 = $hash
    sizeBytes = $installerFile.Length
    updateBehavior = 'download-then-prompt'
    signingRequired = [bool] $SigningRequired
    signing = [ordered]@{
        required = [bool] $SigningRequired
        status = if ($signatureIsValid) { 'valid' } else { 'unsigned' }
        subject = $signerSubject
        thumbprint = $signerThumbprint
    }
}

$json = $manifest | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText($OutputPath, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))

Write-Output $OutputPath
