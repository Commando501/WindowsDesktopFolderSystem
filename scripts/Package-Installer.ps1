[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $Version,

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string] $PublishDirectory,

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string] $OutputDirectory,

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string] $InnoCompilerPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$semVerPattern = '^(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$'
if ($Version -notmatch $semVerPattern) {
    throw "Version '$Version' is not valid SemVer."
}

$versionInfoVersion = '{0}.{1}.{2}.0' -f $Matches.major, $Matches.minor, $Matches.patch
foreach ($versionPart in @($Matches.major, $Matches.minor, $Matches.patch)) {
    if ([uint64] $versionPart -gt 65535) {
        throw "Version '$Version' cannot be represented in Windows version metadata; each numeric part must be at most 65535."
    }
}

$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$installerScript = Join-Path $repositoryRoot 'installer\DesktopFolders.iss'

if (-not $PSBoundParameters.ContainsKey('PublishDirectory')) {
    $PublishDirectory = Join-Path $repositoryRoot 'artifacts\publish\win-x64'
}

if (-not $PSBoundParameters.ContainsKey('OutputDirectory')) {
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts\installer'
}

$PublishDirectory = [IO.Path]::GetFullPath($PublishDirectory)
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$applicationPath = Join-Path $PublishDirectory 'DesktopFolders.exe'

if (-not (Test-Path -LiteralPath $applicationPath -PathType Leaf)) {
    throw "Published application was not found at '$applicationPath'. Run Publish-App.ps1 first."
}

& (Join-Path $PSScriptRoot 'Test-PublishContents.ps1') -PublishDirectory $PublishDirectory | Out-Null

if (-not (Test-Path -LiteralPath $installerScript -PathType Leaf)) {
    throw "Inno Setup script was not found at '$installerScript'."
}

if (-not $PSBoundParameters.ContainsKey('InnoCompilerPath')) {
    $compilerCommand = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($null -ne $compilerCommand) {
        $InnoCompilerPath = $compilerCommand.Source
    }
    else {
        $standardCompilerPaths = @(
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
        )
        $InnoCompilerPath = $standardCompilerPaths | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
}

if ([string]::IsNullOrWhiteSpace($InnoCompilerPath) -or -not (Test-Path -LiteralPath $InnoCompilerPath -PathType Leaf)) {
    throw 'ISCC.exe was not found. Install Inno Setup 6 or pass -InnoCompilerPath.'
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$installerBaseName = "DesktopFolders-Setup-$Version"
$existingInstallers = @(Get-ChildItem -LiteralPath $OutputDirectory -Filter '*.exe' -File)
if ($existingInstallers.Count -ne 0) {
    throw "Installer output directory must not contain existing executables: '$OutputDirectory'."
}

$compilerArguments = @(
    "/DMyAppVersion=$Version",
    "/DMyVersionInfoVersion=$versionInfoVersion",
    "/DPublishDir=$PublishDirectory",
    "/DOutputDir=$OutputDirectory",
    "/DInstallerBaseName=$installerBaseName",
    $installerScript
)

& $InnoCompilerPath @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
}

$installerPath = Join-Path $OutputDirectory "$installerBaseName.exe"
if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) {
    throw "Inno Setup completed without producing '$installerPath'."
}

$producedInstallers = @(Get-ChildItem -LiteralPath $OutputDirectory -Filter '*.exe' -File)
if ($producedInstallers.Count -ne 1 -or
    -not [IO.Path]::GetFullPath($producedInstallers[0].FullName).Equals(
        [IO.Path]::GetFullPath($installerPath),
        [StringComparison]::OrdinalIgnoreCase)) {
    throw "Expected exactly one installer executable named '$installerBaseName.exe'."
}

Write-Output $installerPath
