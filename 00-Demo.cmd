@echo off
chcp 65001 >nul
cd /d E:\miew || exit /b 1
SelfTest.exe
pause

