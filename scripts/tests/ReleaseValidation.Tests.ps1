[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$resolveVersionScript = Join-Path $repositoryRoot 'scripts\Resolve-ReleaseVersion.ps1'
$resolveSigningModeScript = Join-Path $repositoryRoot 'scripts\Resolve-ReleaseSigningMode.ps1'
$publishContentsScript = Join-Path $repositoryRoot 'scripts\Test-PublishContents.ps1'
$manifestScript = Join-Path $repositoryRoot 'scripts\New-ReleaseManifest.ps1'
$stageScript = Join-Path $repositoryRoot 'scripts\Stage-ReleaseAssets.ps1'
$signingScript = Join-Path $repositoryRoot 'scripts\Invoke-CodeSigning.ps1'
$testCount = 0

function Assert-Equal {
    param(
        [Parameter(Mandatory)] $Expected,
        [Parameter(Mandatory)] $Actual,
        [Parameter(Mandatory)] [string] $Message
    )

    if ($Expected -cne $Actual) {
        throw "$Message Expected '$Expected', got '$Actual'."
    }
}

function Assert-True {
    param(
        [Parameter(Mandatory)] [bool] $Condition,
        [Parameter(Mandatory)] [string] $Message
    )

    if (-not $Condition) {
        throw $Message
    }
}

function Assert-Throws {
    param(
        [Parameter(Mandatory)] [scriptblock] $Action,
        [Parameter(Mandatory)] [string] $MessagePattern
    )

    try {
        & $Action
    }
    catch {
        if ($_.Exception.Message -notmatch $MessagePattern) {
            throw "Expected error matching '$MessagePattern', got '$($_.Exception.Message)'."
        }
        return
    }

    throw "Expected an error matching '$MessagePattern'."
}

function Invoke-Test {
    param(
        [Parameter(Mandatory)] [string] $Name,
        [Parameter(Mandatory)] [scriptblock] $Action
    )

    & $Action
    $script:testCount++
    Write-Host "PASS: $Name"
}

function New-TemporaryDirectory {
    $path = Join-Path ([IO.Path]::GetTempPath()) ("DesktopFolders.ReleaseValidation." + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $path | Out-Null
    return $path
}

Invoke-Test 'stable SemVer with build metadata remains stable' {
    $release = & $resolveVersionScript -Tag 'v1.2.3+build.9'
    Assert-Equal '1.2.3+build.9' $release.Version 'The tag prefix was not removed.'
    Assert-Equal 'Stable' $release.Channel 'Build metadata changed release channel.'
    Assert-Equal 'DesktopFolders-Setup-1.2.3+build.9.exe' $release.InstallerName 'Installer name changed.'
    Assert-Equal 'DesktopFolders-Setup-1.2.3+build.9.exe.sha256' $release.ChecksumName 'Checksum name changed.'
}

Invoke-Test 'prerelease SemVer with build metadata remains prerelease' {
    $release = & $resolveVersionScript -Tag 'v2.0.0-rc.1+build.9'
    Assert-Equal '2.0.0-rc.1+build.9' $release.Version 'The prerelease version changed.'
    Assert-Equal 'Prerelease' $release.Channel 'The prerelease was classified as stable.'
}

Invoke-Test 'invalid SemVer is rejected, including numeric prerelease leading zeroes' {
    foreach ($invalidTag in @('1.2.3', 'v01.2.3', 'v1.2.3-01', 'v1.2.3-rc.01')) {
        Assert-Throws { & $resolveVersionScript -Tag $invalidTag } 'v-prefixed SemVer|numeric prerelease identifiers'
    }
}

Invoke-Test 'release signing requires an explicit true or false repository setting' {
    Assert-Equal 'Required' (& $resolveSigningModeScript -Setting 'true') 'True signing configuration did not require signing.'
    Assert-Equal 'Disabled' (& $resolveSigningModeScript -Setting 'false') 'False signing configuration did not disable signing.'
    Assert-Throws { & $resolveSigningModeScript } 'explicitly true or false'
    Assert-Throws { & $resolveSigningModeScript -Setting '' } 'explicitly true or false'
    Assert-Throws { & $resolveSigningModeScript -Setting 'yes' } 'explicitly true or false'
}

Invoke-Test 'publish contents accept only the non-empty root application executable' {
    $temporaryRoot = New-TemporaryDirectory
    try {
        $applicationPath = Join-Path $temporaryRoot 'DesktopFolders.exe'
        [IO.File]::WriteAllBytes($applicationPath, [byte[]](1, 2, 3))

        $actual = & $publishContentsScript -PublishDirectory $temporaryRoot

        Assert-Equal ([IO.Path]::GetFullPath($applicationPath)) $actual 'The validated application path changed.'
    }
    finally {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}

Invoke-Test 'publish contents reject an unexpected sidecar that the installer would include' {
    $temporaryRoot = New-TemporaryDirectory
    try {
        [IO.File]::WriteAllBytes((Join-Path $temporaryRoot 'DesktopFolders.exe'), [byte[]](1))
        [IO.File]::WriteAllText((Join-Path $temporaryRoot 'unexpected.json'), '{}')

        Assert-Throws { & $publishContentsScript -PublishDirectory $temporaryRoot } 'exactly one file'
    }
    finally {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}

Invoke-Test 'release staging produces exactly the installer, checksum, and manifest' {
    $temporaryRoot = New-TemporaryDirectory
    try {
        $installerPath = Join-Path $temporaryRoot 'DesktopFolders-Setup-3.4.5.exe'
        $manifestPath = Join-Path $temporaryRoot 'release-manifest.json'
        $stagingPath = Join-Path $temporaryRoot 'stage'
        [IO.File]::WriteAllBytes($installerPath, [byte[]](10, 20, 30, 40))
        & $manifestScript `
            -Version '3.4.5' `
            -InstallerPath $installerPath `
            -ReleaseUrl 'https://github.com/OWNER/REPOSITORY/releases/tag/v3.4.5' `
            -OutputPath $manifestPath | Out-Null

        & $stageScript `
            -Version '3.4.5' `
            -InstallerPath $installerPath `
            -ManifestPath $manifestPath `
            -StagingDirectory $stagingPath | Out-Null

        $actualNames = @(Get-ChildItem -LiteralPath $stagingPath -File | Select-Object -ExpandProperty Name | Sort-Object)
        Assert-Equal 3 $actualNames.Count 'Release staging asset count changed.'
        Assert-Equal 'DesktopFolders-Setup-3.4.5.exe' $actualNames[0] 'The staged installer name changed.'
        Assert-Equal 'DesktopFolders-Setup-3.4.5.exe.sha256' $actualNames[1] 'The staged checksum name changed.'
        Assert-Equal 'release-manifest.json' $actualNames[2] 'The staged manifest name changed.'

        $expectedHash = (Get-FileHash -LiteralPath $installerPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $checksum = Get-Content -LiteralPath (Join-Path $stagingPath 'DesktopFolders-Setup-3.4.5.exe.sha256') -Raw
        Assert-Equal "$expectedHash  DesktopFolders-Setup-3.4.5.exe$([Environment]::NewLine)" $checksum 'The checksum file is not consumable by standard SHA-256 tooling.'
    }
    finally {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}

Invoke-Test 'release staging rejects an installer changed after manifest generation' {
    $temporaryRoot = New-TemporaryDirectory
    try {
        $installerPath = Join-Path $temporaryRoot 'DesktopFolders-Setup-3.4.5.exe'
        $manifestPath = Join-Path $temporaryRoot 'release-manifest.json'
        [IO.File]::WriteAllBytes($installerPath, [byte[]](10, 20, 30, 40))
        & $manifestScript `
            -Version '3.4.5' `
            -InstallerPath $installerPath `
            -ReleaseUrl 'https://github.com/OWNER/REPOSITORY/releases/tag/v3.4.5' `
            -OutputPath $manifestPath | Out-Null
        [IO.File]::WriteAllBytes($installerPath, [byte[]](10, 20, 30, 41))

        Assert-Throws {
            & $stageScript `
                -Version '3.4.5' `
                -InstallerPath $installerPath `
                -ManifestPath $manifestPath `
                -StagingDirectory (Join-Path $temporaryRoot 'stage')
        } 'sha256 does not match'
    }
    finally {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}

Invoke-Test 'required signing fails closed before signing when configuration is absent' {
    $temporaryRoot = New-TemporaryDirectory
    try {
        $targetPath = Join-Path $temporaryRoot 'unsigned.exe'
        [IO.File]::WriteAllBytes($targetPath, [byte[]](1, 2, 3))
        Assert-Throws {
            & $signingScript -Path $targetPath -Mode Required -CertificateThumbprint '' -TimestampUrl ''
        } 'missing or invalid'
    }
    finally {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}

Write-Host "Release validation behavior tests passed: $testCount"
