# Exercise real installers with throwaway profiles only on a hosted x64 runner.
$ErrorActionPreference = 'Stop'
if ($env:TEST_RUNNER -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'Use a disposable GitHub-hosted Windows runner.'
}
$ids = @{
    Notes = '075828BB-E2D1-4714-AF41-13CE6405EAD8'
    Reminders = '7C4E1E2A-9F3B-4D5C-8A61-2B0E7F9C4A13'
}
$flags = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
function Get-Registration($app) {
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{$($ids[$app])}_is1"
}
function Get-Directory($app) {
    "$env:LOCALAPPDATA\Programs\$app for Windows"
}
function Invoke-Setup($path, $extra = '') {
    $process = Start-Process -FilePath $path -ArgumentList "$flags $extra" -PassThru -Wait
    if ($process.ExitCode) { throw "$path exited with $($process.ExitCode)" }
}
function Assert-Installed($app) {
    $path = Get-Directory $app
    if (!(Test-Path (Get-Registration $app))) { throw "Missing registration for $app" }
    foreach ($name in "$app.exe", "$app.Core.dll", 'unins000.exe') {
        if (!(Test-Path "$path\$name")) { throw "Missing $app file $name" }
    }
    $other = if ($app -eq 'Notes') { 'Reminders' } else { 'Notes' }
    if (Test-Path "$path\$other.exe") { throw "$app bundled $other" }
}
function Install-App($app) {
    $extra = if ($app -eq 'Reminders') { '/CURRENTUSER' } else { '' }
    Invoke-Setup "$PWD\artifacts\$app-for-Windows-x64-Setup.exe" $extra
    Assert-Installed $app
}
function Uninstall-App($app) {
    Assert-Installed $app
    $path = Get-Directory $app
    Invoke-Setup "$path\unins000.exe"
    if ((Test-Path "$path\$app.exe") -or (Test-Path (Get-Registration $app))) {
        throw "Failed to uninstall $app"
    }
}
foreach ($app in $ids.Keys) {
    if ((Test-Path (Get-Registration $app)) -or (Test-Path (Get-Directory $app))) {
        throw "$app already installed"
    }
}
Install-App Notes
Install-App Reminders
Assert-Installed Notes
Install-App Notes
Assert-Installed Reminders
Uninstall-App Notes
Assert-Installed Reminders
Install-App Notes
Uninstall-App Reminders
Assert-Installed Notes
Uninstall-App Notes
Write-Host 'Separate registrations, in-place repair and both removal orders passed.'
