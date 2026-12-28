[CmdletBinding()]
param([ValidateSet('x64','ARM64')] [string]$Architecture = 'x64')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/Notes.WinUI/Notes.WinUI.csproj'
$runtime = 'win-' + $Architecture.ToLowerInvariant()
$output = Join-Path $root "dist/$runtime"
dotnet restore $project -r $runtime "-p:Platform=$Architecture" --locked-mode
if ($LASTEXITCODE) { throw 'Restore failed.' }
dotnet publish $project -c Release --no-restore -r $runtime "-p:Platform=$Architecture" --self-contained true -o $output
if ($LASTEXITCODE) { throw 'Publish failed.' }
foreach ($file in 'Notes.exe', 'Notes.Core.dll', 'Notes.pri', 'MainWindow.xbf', 'Theme.xbf', 'Assets/Notes.ico') {
    if (!(Test-Path (Join-Path $output $file))) { throw "Publish missing $file" }
}
Write-Host "Portable build in $output"
