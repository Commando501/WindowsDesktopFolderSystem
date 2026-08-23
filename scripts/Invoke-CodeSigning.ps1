[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string[]] $Path,

    [Parameter()]
    [ValidateSet('Disabled', 'Required')]
    [string] $Mode = 'Disabled',

    [Parameter()]
    [AllowEmptyString()]
    [string] $CertificateThumbprint = '',

    [Parameter()]
    [AllowEmptyString()]
    [string] $TimestampUrl = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$resolvedPaths = @(foreach ($candidatePath in $Path) {
    if (-not (Test-Path -LiteralPath $candidatePath -PathType Leaf)) {
        throw "Signing target was not found: '$candidatePath'."
    }
    (Resolve-Path -LiteralPath $candidatePath).Path
})

if ($Mode -eq 'Disabled') {
    Write-Host "Code signing is disabled; verified $($resolvedPaths.Count) target(s) exist."
    return
}

$normalizedThumbprint = $CertificateThumbprint.Replace(' ', '')
if ($normalizedThumbprint -notmatch '^[0-9A-Fa-f]{40}$') {
    throw 'Required code signing is enabled, but WINDOWS_SIGNING_CERT_THUMBPRINT is missing or invalid.'
}

$timestampUri = $null
if (-not [Uri]::TryCreate($TimestampUrl, [UriKind]::Absolute, [ref] $timestampUri) -or $timestampUri.Scheme -ne 'https') {
    throw 'Required code signing is enabled, but WINDOWS_SIGNING_TIMESTAMP_URL is not a valid HTTPS URL.'
}

$signToolCommand = Get-Command 'signtool.exe' -ErrorAction SilentlyContinue
$signToolPath = if ($null -ne $signToolCommand) { $signToolCommand.Source } else { $null }
if ([string]::IsNullOrWhiteSpace($signToolPath)) {
    $windowsKitsBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (Test-Path -LiteralPath $windowsKitsBin -PathType Container) {
        $signToolFile = Get-ChildItem -LiteralPath $windowsKitsBin -Filter 'signtool.exe' -File -Recurse |
            Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($null -ne $signToolFile) {
            $signToolPath = $signToolFile.FullName
        }
    }
}

if ([string]::IsNullOrWhiteSpace($signToolPath)) {
    throw 'Required code signing is enabled, but signtool.exe was not found.'
}

foreach ($targetPath in $resolvedPaths) {
    Write-Host "Signing '$([IO.Path]::GetFileName($targetPath))'."
    & $signToolPath sign /sha1 $normalizedThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 /v $targetPath
    if ($LASTEXITCODE -ne 0) {
        throw "signtool.exe failed for '$targetPath' with exit code $LASTEXITCODE."
    }

    $signature = Get-AuthenticodeSignature -LiteralPath $targetPath
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw "Signature verification failed for '$targetPath': $($signature.Status)."
    }
}

Write-Host "Signed and verified $($resolvedPaths.Count) target(s)."
