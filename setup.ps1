#Requires -Version 5.1
[CmdletBinding()]
param(
    [switch]$Install,
    [string]$PythonExe = 'python.exe',
    [string]$CodexExe = 'codex.exe',
    [string]$BuildDirectory = (Join-Path $PSScriptRoot 'build')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
$src = Join-Path $PSScriptRoot 'src'
$taskName = 'CodexQuotaAutoResume'
function Resolve-Program([string]$Name) {
    $app = Get-Command -Name $Name -CommandType Application -ErrorAction Stop | Select-Object -First 1
    if ([IO.Path]::GetExtension($app.Source) -ne '.exe') { throw "Expected an executable: $Name" }
    return $app.Source
}
if ($Install) {
    $out = Join-Path $env:LOCALAPPDATA $taskName
    $existing = Get-ScheduledTask -ErrorAction Stop | Where-Object { $_.TaskName -in @($taskName,'CodexQuotaResume') }
    if ($existing -or (Get-Process -Name CodexQuotaResume,CodexWindowLink -ErrorAction SilentlyContinue)) {
        throw 'An existing companion or task was detected. No installation performed.'
    }
    $python = Resolve-Program $PythonExe
    $cli = Resolve-Program $CodexExe
    & $python -I -B -c 'import sys,sqlite3;sys.exit(int(sys.version_info < (3,11)))'
    if ($LASTEXITCODE -ne 0) { throw 'Python 3.11+ with sqlite3 is required.' }
    $helpText = & $cli exec -s workspace-write resume --help 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0 -or $helpText -notmatch '--skip-git-repo-check') {
        throw 'Check the Codex CLI executable and its exec resume options.'
    }
} else {
    $out = [IO.Path]::GetFullPath($BuildDirectory)
}
if (Test-Path -LiteralPath $out) { throw "Choose a new directory. Already exists: $out" }
if (!(Test-Path -LiteralPath $csc)) { throw 'Missing .NET Framework x64 C# compiler.' }
New-Item -ItemType Directory -Path $out -ErrorAction Stop | Out-Null
$link = Join-Path $out 'CodexWindowLink.exe'
$tray = Join-Path $out 'CodexQuotaResume.exe'
$common = @('/nologo','/codepage:65001','/target:winexe','/optimize+')
$refs = @("/reference:$fx\WPF\UIAutomationClient.dll","/reference:$fx\WPF\UIAutomationTypes.dll","/reference:$fx\WPF\WindowsBase.dll")
& $csc @common @refs "/out:$tray" /main:Tray "$src\Tray.cs" "$src\Orb.cs" "$src\Link.cs"
if ($LASTEXITCODE -ne 0) { throw 'Companion compilation failed.' }
& $csc @common "/out:$link" "$src\Link.cs"
if ($LASTEXITCODE -ne 0) { throw 'Window watcher compilation failed.' }
Copy-Item -LiteralPath "$src\watch.py" -Destination $out
if (!$Install) {
    Write-Output "Build only. No runtime paths or scheduled task created. Output: $out"
    return
}
[IO.File]::WriteAllText((Join-Path $out 'python.path'), $python)
[IO.File]::WriteAllText((Join-Path $out 'codex.path'), $cli)
$user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$action = New-ScheduledTaskAction -Execute $link -WorkingDirectory $out
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description 'Codex quota companion for opted-in local turns.' | Out-Null
Start-ScheduledTask -TaskName $taskName
Start-Sleep -Seconds 3
if ((Get-ScheduledTask -TaskName $taskName).State -ne 'Running') {
    throw 'The task was registered but did not stay running. See README troubleshooting.'
}
Write-Output "Started $taskName. Open the desktop app to see the companion."
