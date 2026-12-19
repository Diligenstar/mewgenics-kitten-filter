$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $compiler)) {throw 'Requires Windows x64 with .NET Framework 4.8'}
$null=New-Item -ItemType Directory -Force work\ui
& $compiler /nologo /nowarn:0649 /target:exe /platform:x64 /out:work\ui\IconBuilder.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll desktop\Style.cs tools\IconBuilder.cs
if($LASTEXITCODE){throw 'Icon build failed'}
.\work\ui\IconBuilder.exe
if($LASTEXITCODE){throw 'Icon generation failed'}
& $compiler /nologo /utf8output /optimize+ /platform:x64 /target:winexe /out:Miew.exe /win32icon:work\ui\cat.ico /win32manifest:desktop\app.manifest /r:System.Drawing.dll /r:System.Windows.Forms.dll desktop\*.cs
if($LASTEXITCODE){throw 'Desktop build failed'}
Get-FileHash Miew.exe

