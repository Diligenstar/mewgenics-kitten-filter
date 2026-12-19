param(
    [Parameter(Mandatory=$true)] [string]$Current,
    [Parameter(Mandatory=$true)] [string]$Older,
    [Parameter(Mandatory=$true)] [string]$Newer
)
# Pass copies from the same campaign. The second and third files must be adjacent
# days with at least one confirmed newborn. Keep the scratch directory private.
# For Tink tests use two vanilla 1.2beta days with Tink accepting kittens, at
# least three confirmed newborns and a consistent donation history. A fully
# unlocked repeating reward stage starting at 0/10 with at least 81 earlier
# donations exercises the 8+2 coin boundary in a separate synthetic copy.
$ErrorActionPreference='Stop'
$paths=@($Current,$Older,$Newer) | ForEach-Object {(Resolve-Path -LiteralPath $_).Path}
Set-Location (Split-Path $PSScriptRoot -Parent)
if(!(Test-Path Miew.exe)){ & .\build-desktop.ps1 }
$null=New-Item -ItemType Directory -Force work\ui
Copy-Item Miew.exe work\ui\Miew.exe -Force
$cc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $cc /nologo /utf8output /optimize+ /target:exe /platform:x64 /r:Miew.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:work\ui\DesktopChecks.exe tests\DesktopChecks.cs
if($LASTEXITCODE){throw 'test build failed'}
.\work\ui\DesktopChecks.exe @paths
if($LASTEXITCODE){throw 'UI test failed'}
