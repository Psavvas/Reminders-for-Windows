[CmdletBinding()]
param(
    [ValidateSet('x64', 'ARM64')] [string]$Architecture = 'x64',
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$arch = $Architecture.ToLowerInvariant()
$source = Join-Path $root "dist\win-$arch"
$output = Join-Path $root 'dist\installers'
$compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (!$compiler) {
    $compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    if (!(Test-Path -LiteralPath $compiler)) {
        throw 'Install Inno Setup 6.3 or later, or add ISCC.exe to PATH.'
    }
}
if (!$SkipBuild) {
    & (Join-Path $PSScriptRoot 'build-windows.ps1') -Architecture $Architecture
}
foreach ($file in 'Notes.exe', 'Notes.Core.dll', 'Notes.pri', 'Assets\Notes.ico') {
    if (!(Test-Path -LiteralPath (Join-Path $source $file))) { throw "Missing $file in $source" }
}
[xml]$project = Get-Content -Raw (Join-Path $root 'src\Notes.WinUI\Notes.WinUI.csproj')
$version = [version]$project.Project.PropertyGroup.Version
New-Item -ItemType Directory -Force -Path $output | Out-Null
& $compiler /Qp "/DAppVersion=$version" "/DArch=$arch" "/DSourceDir=$source" "/DOutputDir=$output" (Join-Path $PSScriptRoot 'installer\notes.iss')
if ($LASTEXITCODE) { throw "Inno Setup exited with code $LASTEXITCODE." }
$installer = Get-Item -LiteralPath (Join-Path $output "Notes-for-Windows-$arch-Setup.exe")
Write-Host "Unsigned installer at $($installer.FullName)"
Get-FileHash -Algorithm SHA256 -LiteralPath $installer.FullName
