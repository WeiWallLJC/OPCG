@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if not exist "bin\Release\net8.0\CardLab.dll" call build.cmd
if errorlevel 1 goto fail
python -B -X utf8 python\collect.py
if errorlevel 1 goto fail
pause
exit /b 0
:fail
echo 生成失败，已完成的整局记录仍保留。
pause
exit /b 1
