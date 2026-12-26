@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if not exist "bin\Release\net8.0\CardLab.dll" call build.cmd
if errorlevel 1 goto fail
if not exist ".venv\Scripts\python.exe" goto missing
if "%~1"=="" goto interactive
".venv\Scripts\python.exe" -B -u -X utf8 python\turn_train.py %*
exit /b %errorlevel%
:interactive
echo 开始回合进攻和防守训练。自动接续未完成任务，通过验证后才更新默认对手。
".venv\Scripts\python.exe" -B -u -X utf8 python\turn_train.py
if errorlevel 1 goto fail
pause
exit /b 0
:missing
echo 请先运行 04 AI训练 和 05 斩杀和防守。
:fail
echo 回合训练未完成，请查看上方错误。修复后再次打开可接续已有进度。
pause
exit /b 1
