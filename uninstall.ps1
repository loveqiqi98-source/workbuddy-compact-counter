$ErrorActionPreference='Stop'
$dir=Join-Path $env:LOCALAPPDATA 'Programs\WorkBuddyCompactCounter'
$uninstaller=Get-ChildItem -LiteralPath $dir -Filter 'unins*.exe' -File -ErrorAction SilentlyContinue | Select-Object -First 1
if(!$uninstaller){throw 'Native installation not found. Use Windows Settings > Apps.'}
Start-Process -FilePath $uninstaller.FullName -WindowStyle Normal
