param([string]$Installer=(Join-Path $PSScriptRoot '..\dist\WorkBuddyCompactCounter-Setup.exe'))
$ErrorActionPreference='Stop'
$installerPath=(Resolve-Path $Installer).Path
$root=Join-Path $env:TEMP ('BuddySetup-'+[Guid]::NewGuid().ToString('N'))
$dest=Join-Path $root '中文路径 WorkBuddy'
New-Item -ItemType Directory -Path $root -Force | Out-Null
$arguments='/ISOLATED=1 /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR="'+$dest+'"'
function Invoke-CheckedInstaller([string]$file,[string]$params){
    $proc=Start-Process -FilePath $file -ArgumentList $params -WindowStyle Hidden -PassThru -Wait
    if($proc.ExitCode -ne 0){throw "unexpected exit code $($proc.ExitCode)"}
}
Invoke-CheckedInstaller $installerPath $arguments
$exe=Join-Path $dest 'WorkBuddyCompactCounter.exe'
$config=Join-Path $dest 'config.json'
if(!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath $config)){throw 'missing files'}
$hash=(Get-FileHash $exe).Hash
Write-Host "PASS fresh install $hash"
$custom='{"rates":{"test-model":[123,456,7]}}'
[IO.File]::WriteAllText($config,$custom)
Invoke-CheckedInstaller $installerPath $arguments
if([IO.File]::ReadAllText($config) -ne $custom -or (Get-FileHash $exe).Hash -ne $hash){throw 'upgrade failed'}
Write-Host 'PASS reinstall preserves custom config'
$uninstaller=Get-ChildItem $dest -Filter 'unins*.exe' | Select-Object -First 1
Invoke-CheckedInstaller $uninstaller.FullName '/ISOLATED=1 /VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
if((Test-Path $exe) -or [IO.File]::ReadAllText($config) -ne $custom){throw 'uninstall failed'}
Write-Host 'PASS uninstall leaves only user preferences'
Remove-Item -LiteralPath $config -Force
if((Get-ChildItem -Force -LiteralPath $dest | Measure-Object).Count -eq 0){Remove-Item -LiteralPath $dest}
if((Get-ChildItem -Force -LiteralPath $root | Measure-Object).Count -eq 0){Remove-Item -LiteralPath $root}
