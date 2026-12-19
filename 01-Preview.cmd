@echo off
chcp 65001 >nul
cd /d E:\miew || exit /b 1
call :stop
if errorlevel 1 exit /b 1
echo 已设为预览。过夜后重新打开日志查看结果。
if exist preview.txt (start "" notepad.exe preview.txt) else (echo 尚无实机记录。)
goto :done
:stop
if exist AUTO del /q AUTO
if exist AUTO (echo 停止失败，请退出游戏。 & exit /b 1)
exit /b 0
:done
pause

