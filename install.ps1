$ErrorActionPreference='Stop'
$setup=Join-Path $PSScriptRoot 'dist\WorkBuddyCompactCounter-Setup.exe'
if(Test-Path -LiteralPath $setup){
    Start-Process -FilePath $setup -WindowStyle Normal
} else {
    Write-Host 'Download WorkBuddyCompactCounter-Setup.exe from the official release and open it.'
    Start-Process 'https://github.com/loveqiqi98-source/workbuddy-compact-counter/releases/latest/download/WorkBuddyCompactCounter-Setup.exe'
}
