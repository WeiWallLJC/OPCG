@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0CardLab"
if errorlevel 1 goto fail
if not exist "python\launcher.py" goto fail
set "APP_PY=python"
if exist ".venv\Scripts\python.exe" set "APP_PY=.venv\Scripts\python.exe"
"%APP_PY%" -B -X utf8 -c "import tkinter"
if errorlevel 1 goto fail
if exist ".venv\Scripts\pythonw.exe" (
    start "" ".venv\Scripts\pythonw.exe" -B -X utf8 python\launcher.py
) else (
    start "" "%APP_PY%" -B -X utf8 python\launcher.py
)
if not errorlevel 1 exit /b 0
:fail
echo 主界面未能打开。请确认 CardLab 目录完整，并安装带 Tcl/Tk 的 Python 3.11。
pause
exit /b 1
