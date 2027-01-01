# Builds the Windows x64 installer for Duplicate File Finder with Inno Setup.
# By default it publishes the self-contained single-file executable first.
# Output: <repo>\dist\DuplicateFileFinder-Setup-v<version>-win-x64.exe
[CmdletBinding()]
param(
    [string]$Version,
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$OutputDirectory,
    [string]$PublishedExecutable,
    [string]$IsccPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot 'src\DuplicateFileFinder\DuplicateFileFinder.csproj'
$issPath = Join-Path $repoRoot 'installer\DuplicateFileFinder.iss'

if (-not $Version) {
    [xml]$projectXml = Get-Content -LiteralPath $projectPath -Raw
    $versionNodes = @($projectXml.SelectNodes("//*[local-name()='Version']"))
    if ($versionNodes.Count -ne 1) {
        throw 'Expected exactly one Version element in DuplicateFileFinder.csproj.'
    }
    $Version = $versionNodes[0].InnerText.Trim()
}

if ($Version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
    throw "Version '$Version' is not a plain X.Y.Z version."
}

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $repoRoot 'dist'
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

function Find-Iscc {
    if ($IsccPath) {
        if (-not (Test-Path -LiteralPath $IsccPath -PathType Leaf)) {
            throw "ISCC.exe was not found at '$IsccPath'."
        }
        return (Resolve-Path -LiteralPath $IsccPath).Path
    }

    $command = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    $roots = @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs')) | Where-Object { $_ }
    foreach ($root in $roots) {
        foreach ($folder in @('Inno Setup 6', 'Inno Setup 7')) {
            $candidate = Join-Path $root "$folder\ISCC.exe"
            if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                return $candidate
            }
        }
    }

    throw 'Inno Setup was not found. Install it (for example: winget install JRSoftware.InnoSetup) or pass -IsccPath.'
}

$tempPublish = $null
try {
    if ($PublishedExecutable) {
        $exePath = [System.IO.Path]::GetFullPath($PublishedExecutable)
        if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
            throw "Published executable was not found at '$exePath'."
        }
    }
    else {
        $tempPublish = Join-Path ([System.IO.Path]::GetTempPath()) ("DuplicateFileFinder-installer-publish-" + [guid]::NewGuid().ToString('N'))
        & dotnet publish $projectPath -c $Configuration -r $Runtime --self-contained true `
            -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $tempPublish | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish failed with exit code $LASTEXITCODE."
        }
        $exePath = Join-Path $tempPublish 'DuplicateFileFinder.exe'
        if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
            throw 'The published executable was not found.'
        }
    }

    $iscc = Find-Iscc
    & $iscc "/DMyAppVersion=$Version" "/DSourceExe=$exePath" "/DOutputDir=$OutputDirectory" $issPath | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup compiler failed with exit code $LASTEXITCODE."
    }
}
finally {
    if ($tempPublish -and (Test-Path -LiteralPath $tempPublish)) {
        Remove-Item -LiteralPath $tempPublish -Recurse -Force
    }
}

$setupPath = Join-Path $OutputDirectory "DuplicateFileFinder-Setup-v$Version-win-x64.exe"
if (-not (Test-Path -LiteralPath $setupPath -PathType Leaf)) {
    throw "The installer was not created at '$setupPath'."
}
if ((Get-Item -LiteralPath $setupPath).Length -le 0) {
    throw 'The installer is empty.'
}

$fileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($setupPath).FileVersion.Trim()
if ($fileVersion -notmatch "^$([regex]::Escape($Version))(\.0)?$") {
    throw "Installer file version '$fileVersion' does not match '$Version'."
}

Write-Host "Built installer: $setupPath"
Write-Output $setupPath
