# Exercise setup only on a disposable x64 Windows runner.
$ErrorActionPreference = 'Stop'
if ($env:NOTES_TEST_RUNNER -ne 'github-hosted') { throw 'Use a disposable GitHub-hosted Windows runner.' }
$installer = Join-Path $PSScriptRoot '..\dist\installers\Notes-for-Windows-x64-Setup.exe'
$folder = Join-Path $env:RUNNER_TEMP 'Notes installation test'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Notes for Windows.lnk'
if ((Test-Path $folder) -or (Test-Path $shortcut)) { throw 'An installation already exists.' }

$flags = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
$install = Start-Process $installer -ArgumentList ($flags + "/DIR=`"$folder`"") -PassThru -Wait
if ($install.ExitCode -ne 0) { throw "Install failed with code $($install.ExitCode)" }
$exe = Join-Path $folder 'Notes.exe'
$target = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath
if ($target -ne $exe) { throw "Unexpected Start menu target $target" }
$app = Start-Process $exe -ArgumentList '--demo','--smoke' -PassThru -WorkingDirectory $PWD
$exited = $app.WaitForExit(60000)
if (Test-Path smoke-log.txt) { Get-Content smoke-log.txt }
if (!$exited) { throw 'Installed app smoke test timed out.' }
if ($app.ExitCode -ne 0) { throw "Installed app failed with exit code $($app.ExitCode)" }

$remove = Start-Process (Join-Path $folder 'unins000.exe') -ArgumentList $flags -PassThru -Wait
if ($remove.ExitCode -ne 0 -or (Test-Path $exe) -or (Test-Path $shortcut)) {
    throw 'Uninstall failed to remove the installed application or its shortcut.'
}
