[CmdletBinding()]
param(
    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string] $Version = '0.1.0-dev',

    [Parameter()]
    [ValidateSet('win-x64')]
    [string] $Runtime = 'win-x64',

    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string] $OutputDirectory,

    [Parameter()]
    [switch] $NoRestore
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$') {
    throw "Version '$Version' is not valid SemVer."
}

$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$projectPath = Join-Path $repositoryRoot 'src\DesktopFolders.App\DesktopFolders.App.csproj'

if (-not $PSBoundParameters.ContainsKey('OutputDirectory')) {
    $OutputDirectory = Join-Path $repositoryRoot "artifacts\publish\$Runtime"
}

$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts'))

if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
    throw "Application project was not found at '$projectPath'."
}

if (Test-Path -LiteralPath $OutputDirectory) {
    $isManagedArtifactPath = $OutputDirectory.StartsWith(
        $artifactRoot + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)

    if (-not $isManagedArtifactPath) {
        $existingEntry = Get-ChildItem -LiteralPath $OutputDirectory -Force | Select-Object -First 1
        if ($null -ne $existingEntry) {
            throw "Refusing to clear non-empty output directory outside '$artifactRoot': '$OutputDirectory'."
        }
    }
    else {
        Remove-Item -LiteralPath $OutputDirectory -Recurse -Force
    }
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$publishArguments = @(
    'publish',
    $projectPath,
    '--configuration', $Configuration,
    '--runtime', $Runtime,
    '--self-contained', 'true',
    '--output', $OutputDirectory,
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:PublishTrimmed=false',
    '-p:PublishReadyToRun=false',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    '-p:ContinuousIntegrationBuild=true',
    "-p:Version=$Version"
)

if ($NoRestore) {
    $publishArguments += '--no-restore'
}

& dotnet @publishArguments
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$applicationPath = Join-Path $OutputDirectory 'DesktopFolders.exe'
if (-not (Test-Path -LiteralPath $applicationPath -PathType Leaf)) {
    throw "Publish completed without producing '$applicationPath'."
}

Write-Output $OutputDirectory
