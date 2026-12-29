# Generates src/DuplicateFileFinder/Resources/Icons.xaml from Bootstrap Icons SVG files (MIT License).
# Usage: powershell -File tools/generate-icons.ps1 -IconDir <folder with svg files>
param([Parameter(Mandatory = $true)][string]$IconDir)
$ErrorActionPreference = 'Stop'
$outFile = Join-Path $PSScriptRoot '..\src\DuplicateFileFinder\Resources\Icons.xaml'
New-Item -ItemType Directory -Force -Path (Split-Path $outFile) | Out-Null

function ConvertTo-Pascal([string]$name) {
    $parts = $name -split '[-_]'
    ($parts | ForEach-Object { if ($_.Length -gt 0) { $_.Substring(0, 1).ToUpper() + $_.Substring(1) } }) -join ''
}

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"')
[void]$sb.AppendLine('                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">')
[void]$sb.AppendLine('    <!-- Vector icons derived from Bootstrap Icons v1.11.3, MIT License. -->')

Get-ChildItem $IconDir -Filter *.svg | Sort-Object Name | ForEach-Object {
    $raw = Get-Content $_.FullName -Raw
    $evenOdd = $raw -match 'fill-rule="evenodd"'
    $paths = [regex]::Matches($raw, '<path[^>]*\sd="([^"]+)"') | ForEach-Object { $_.Groups[1].Value }
    if ($paths.Count -eq 0) { return }
    $data = ($paths -join ' ')
    if ($evenOdd) { $data = 'F0 ' + $data }
    $key = 'Ico' + (ConvertTo-Pascal $_.BaseName)
    [void]$sb.AppendLine("    <Geometry x:Key=`"$key`">$data</Geometry>")
}
[void]$sb.AppendLine('</ResourceDictionary>')
[System.IO.File]::WriteAllText((Join-Path (Split-Path $outFile) (Split-Path $outFile -Leaf)), $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Generated $outFile"
