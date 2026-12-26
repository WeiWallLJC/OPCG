@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if not exist "bin\Release\net8.0\CardLab.dll" call build.cmd
if errorlevel 1 goto fail
if not exist ".venv\Scripts\python.exe" python -m venv .venv
if errorlevel 1 goto fail
set "AI_PYTHON=.venv\Scripts\python.exe"
"%AI_PYTHON%" -B -c "import numpy, torch" >nul 2>nul
if errorlevel 1 call :install
if errorlevel 1 goto fail
if "%~1"=="" goto interactive
"%AI_PYTHON%" -B -u -X utf8 python\training_job.py %*
if errorlevel 1 exit /b 1
exit /b 0
:interactive
"%AI_PYTHON%" -B -u -X utf8 python\training_job.py
if errorlevel 1 goto fail
pause
exit /b 0
:install
echo 请稍候，首次配置本地 AI 需要下载 PyTorch 和 NumPy。
"%AI_PYTHON%" -m pip install -r python\requirements-ai.txt
if errorlevel 1 exit /b 1
exit /b 0
:fail
echo 训练未正常完成。已完成的批次保存在 runs 下，详情见上方提示。
pause
exit /b 1
