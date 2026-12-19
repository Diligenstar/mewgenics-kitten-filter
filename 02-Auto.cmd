@echo off
chcp 65001 >nul
cd /d E:\miew || exit /b 1
echo 仅供独立测试存档。移除活猫的效果未经过实机验证，可能不可逆或导致崩溃。
echo 确认已核对预览，且本次游戏进程不会切换到正式存档。
powershell.exe -NoProfile -Command "if((Read-Host '输入 AUTO 启用，其他输入取消') -cne 'AUTO'){exit 1}; $ErrorActionPreference='Stop'; $p=@(Get-Process -Name Mewgenics); if($p.Count -ne 1){throw 'Expected one game process'}; $t=$p[0].StartTime.ToFileTimeUtc(); [IO.File]::WriteAllText('E:\miew\AUTO',('AUTO-{0}-{1}-{2}' -f $p[0].Id,($t -shr 32),($t -band 4294967295L)))"
if not errorlevel 1 echo 已为当前游戏进程设置自动标记，下次过夜起生效。
pause

