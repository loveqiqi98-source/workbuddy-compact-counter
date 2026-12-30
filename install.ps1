param([switch]$NoStartup, [switch]$NoStart)
$ErrorActionPreference = 'Stop'
$Repo = Split-Path -Parent $MyInvocation.MyCommand.Path
$Dest = Join-Path $env:LOCALAPPDATA 'Programs\WorkBuddyCompactCounter'
$Data = Join-Path $env:LOCALAPPDATA 'WorkBuddyCompactCounter'

function Find-Python {
    $candidates = New-Object System.Collections.Generic.List[string]
    $py = Get-Command py.exe -ErrorAction SilentlyContinue
    if ($py) {
        foreach ($line in (& py.exe -0p 2>$null)) {
            if ($line -match '([A-Za-z]:\\[^\r\n]+\.exe)\s*$') {
                $candidates.Add((Join-Path (Split-Path $Matches[1]) 'pythonw.exe'))
            }
        }
    }
    $pw = Get-Command pythonw.exe -ErrorAction SilentlyContinue
    if ($pw) { $candidates.Add($pw.Source) }
    $roots = @((Join-Path $env:LOCALAPPDATA 'Python'), (Join-Path $env:ProgramFiles 'Python'))
    foreach ($r in $roots) {
        if (Test-Path $r) {
            Get-ChildItem -Path $r -Directory -ErrorAction SilentlyContinue | ForEach-Object {
                $p = Join-Path $_.FullName 'pythonw.exe'
                if (Test-Path $p) { $candidates.Add($p) }
            }
        }
    }
    $seen = @{}
    $unique = @()
    foreach ($p in $candidates) {
        if ((Test-Path $p) -and -not $seen.ContainsKey($p)) {
            $seen[$p] = $true
            $unique += $p
        }
    }
    foreach ($p in $unique) {
        $exe = Join-Path (Split-Path $p) 'python.exe'
        if (Test-Path $exe) {
            & $exe -c 'import PIL' 2>$null
            if ($LASTEXITCODE -eq 0) { return $p }
        }
    }
    if (-not $unique) { throw 'No pythonw.exe found. Install Python 3.9+ from https://www.python.org/downloads/ (check "Add Python to PATH").' }
    foreach ($p in $unique) {
        $exe = Join-Path (Split-Path $p) 'python.exe'
        if (Test-Path $exe) {
            Write-Host "Installing Pillow for $exe ..."
            & $exe -m pip install --user Pillow
            if ($LASTEXITCODE -eq 0) { return $p }
        }
    }
    throw 'Pillow could not be installed. Run: python -m pip install Pillow'
}

$Pythonw = Find-Python
$Script = Join-Path $Dest 'WorkBuddyCompactCounter.py'
New-Item -ItemType Directory -Path $Dest -Force | Out-Null
New-Item -ItemType Directory -Path $Data -Force | Out-Null

# Stop only the previously installed counter, verified by its PID file and command line.
$pidFile = Join-Path $Data 'counter.pid'
if (Test-Path $pidFile) {
    $oldPid = 0
    if ([int]::TryParse((Get-Content $pidFile -Raw).Trim(), [ref]$oldPid)) {
        $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$oldPid AND Name='pythonw.exe'" -ErrorAction SilentlyContinue
        if ($proc -and $proc.CommandLine -like '*WorkBuddyCompactCounter.py*') {
            Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 400
        }
    }
}

Copy-Item -LiteralPath (Join-Path $Repo 'src\WorkBuddyCompactCounter.py') -Destination $Script -Force
Copy-Item -LiteralPath (Join-Path $Repo 'src\card_ui.py') -Destination (Join-Path $Dest 'card_ui.py') -Force
$cfg = Join-Path $Dest 'config.json'
if (-not (Test-Path $cfg)) { Copy-Item -LiteralPath (Join-Path $Repo 'config.json') -Destination $cfg -Force }

if (-not $NoStartup) {
    $startupFile = Join-Path ([Environment]::GetFolderPath('Startup')) 'WorkBuddy Compact Counter.cmd'
    $cmd = '@echo off' + [Environment]::NewLine +
           'start "" /B "' + $Pythonw + '" "' + $Script + '"' + [Environment]::NewLine
    [System.IO.File]::WriteAllText($startupFile, $cmd, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "Startup entry: $startupFile"
}

if (-not $NoStart) {
    $p = Start-Process -FilePath $Pythonw -ArgumentList ('"' + $Script + '"') -WorkingDirectory $Dest -WindowStyle Hidden -PassThru
    $p.WaitForInputIdle(5000) | Out-Null
    Write-Host "Started PID: $($p.Id)"
}
Write-Host "Installed to: $Dest"
Write-Host "Python:       $Pythonw"
Write-Host "Config:       $cfg"
