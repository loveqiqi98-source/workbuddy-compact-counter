param([switch]$Test,[switch]$Package,[string]$ISCC)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $framework 'csc.exe'
$refs=@('PresentationCore','PresentationFramework','WindowsBase','UIAutomationClient','UIAutomationTypes') | ForEach-Object { '/r:'+(Join-Path $framework "WPF\$_.dll") }
$refs+=@('/r:System.Drawing.dll','/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/resource:config.json,defaults.json')
$sources=Get-ChildItem -LiteralPath 'src' -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName
New-Item -ItemType Directory -Path dist -Force | Out-Null
& $compiler /nologo /r:System.Drawing.dll /out:dist\IconMaker.exe assets\Icon.cs
if($LASTEXITCODE){throw 'Icon build failed'}
& .\dist\IconMaker.exe
if($LASTEXITCODE){throw 'Icon creation failed'}
& $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /target:winexe /win32icon:dist\counter.ico /out:dist\WorkBuddyCompactCounter.exe $refs $sources
if($LASTEXITCODE){throw 'Build failed'}
Copy-Item -LiteralPath config.json -Destination dist -Force
if($Test){
    & $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /main:Checks /out:dist\Checks.exe $refs $sources tests\Checks.cs
    if($LASTEXITCODE){throw 'Test build failed'}
    & .\dist\Checks.exe
    if($LASTEXITCODE){throw 'Tests failed'}
}
if($Package){
    if(!$ISCC){$ISCC=Join-Path $([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'}
    & $ISCC /Qp .\setup.iss
    if($LASTEXITCODE){throw 'Setup build failed'}
    $setup=Get-Item .\dist\WorkBuddyCompactCounter-Setup.exe
    (Get-FileHash $setup.FullName).Hash.ToLowerInvariant()+'  '+$setup.Name | Set-Content -Encoding Ascii .\dist\SHA256.txt
}
