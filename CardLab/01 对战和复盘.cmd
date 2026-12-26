@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if not exist "bin\Release\net8.0\CardLab.dll" call build.cmd
if errorlevel 1 goto fail
echo CardLab - 请保留本窗口，关闭窗口会停止本机服务。
set "CARDLAB_PYTHON=python"
if exist ".venv\Scripts\python.exe" set "CARDLAB_PYTHON=.venv\Scripts\python.exe"
"%CARDLAB_PYTHON%" -B -X utf8 python\web.py --desktop --port 18766
if errorlevel 1 goto fail
exit /b 0
:fail
echo 启动失败，请检查上方提示。需要 .NET 8 和 Python 3.11。
pause
exit /b 1
