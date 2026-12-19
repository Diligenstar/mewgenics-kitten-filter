$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$cc=[Environment]::GetEnvironmentVariable('CC')
if(!$cc){$cc='gcc'}
& $cc -std=c11 -O2 -Wall -Wextra -shared Miew.c -o Miew.dll -ladvapi32 -static-libgcc
if($LASTEXITCODE){throw 'DLL build failed'}
& $cc -std=c11 -O2 -Wall -DTEST Miew.c -o SelfTest.exe -static-libgcc
if($LASTEXITCODE){throw 'test build failed'}
.\SelfTest.exe
if($LASTEXITCODE){throw 'test failed'}

