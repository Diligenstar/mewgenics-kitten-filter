@echo off
chcp 65001 >nul
cd /d E:\miew || exit /b 1
if exist AUTO del /q AUTO
if exist AUTO (echo 停止失败，请退出游戏。) else (echo 自动模式已关闭，后续仅预览。)
pause

