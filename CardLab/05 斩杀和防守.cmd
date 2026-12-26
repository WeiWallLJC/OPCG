@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if not exist "bin\Release\net8.0\CardLab.dll" call build.cmd
if errorlevel 1 goto fail
if not exist ".venv\Scripts\python.exe" goto missing
if "%~1"=="" goto interactive
".venv\Scripts\python.exe" -B -u -X utf8 python\drill_train.py %*
exit /b %errorlevel%
:interactive
echo 将从上次通过验证的版本继续练斩杀和防守。仅在小测、盲测及整局换边都通过后增加新模型。
".venv\Scripts\python.exe" -B -u -X utf8 python\drill_train.py --next
if errorlevel 1 goto fail
pause
exit /b 0
:missing
echo 请先用 04 AI训练 建立基础网络。
:fail
echo 专项任务未完成，详见上方信息。已有模型不会被覆盖。
pause
exit /b 1
