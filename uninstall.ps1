param([switch]$PurgeData)
$ErrorActionPreference = 'Stop'
$Dest = Join-Path $env:LOCALAPPDATA 'Programs\WorkBuddyCompactCounter'
$Data = Join-Path $env:LOCALAPPDATA 'WorkBuddyCompactCounter'
$pidFile = Join-Path $Data 'counter.pid'

if (Test-Path $pidFile) {
    $oldPid = 0
    if ([int]::TryParse((Get-Content $pidFile -Raw).Trim(), [ref]$oldPid)) {
        $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$oldPid AND Name='pythonw.exe'" -ErrorAction SilentlyContinue
        if ($proc -and $proc.CommandLine -like '*WorkBuddyCompactCounter.py*') {
            Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue
            Write-Host "Stopped counter PID $oldPid"
        }
    }
}
$startupFile = Join-Path ([Environment]::GetFolderPath('Startup')) 'WorkBuddy Compact Counter.cmd'
if (Test-Path $startupFile) { Remove-Item -LiteralPath $startupFile -Force; Write-Host "Removed startup entry" }
if (Test-Path $Dest) { Remove-Item -LiteralPath $Dest -Recurse -Force; Write-Host "Removed $Dest" }
if ($PurgeData -and (Test-Path $Data)) { Remove-Item -LiteralPath $Data -Recurse -Force; Write-Host "Removed $Data" }
Write-Host 'Uninstalled.'
