@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if not exist "bin\Release\net8.0\CardLab.dll" call build.cmd
if errorlevel 1 goto fail
if not exist ".venv\Scripts\python.exe" goto missing
set "OMP_NUM_THREADS=1"
set "MKL_NUM_THREADS=1"
echo CardLab - AI 构筑独立运行，请在构筑窗口暂停或退出，并保留本窗口。
".venv\Scripts\python.exe" -B -u -X utf8 python\build_ui.py
if errorlevel 1 goto fail
exit /b 0
:missing
echo 本机缺少 AI 运行环境，请先配置 CardLab 的 Python 3.11 与 AI 依赖。
:fail
echo 暂时无法启动 AI 构筑，请检查上方提示。
pause
exit /b 1
