@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if not exist "bin\Release\net8.0\CardLab.dll" call build.cmd
if errorlevel 1 goto fail
dotnet bin\Release\net8.0\CardLab.dll test
if errorlevel 1 goto fail
python -B -X utf8 python\selftest.py
if errorlevel 1 goto fail
python -B -X utf8 python\test_web.py
if errorlevel 1 goto fail
python -B -X utf8 python\test_decks.py
if errorlevel 1 goto fail
python -B -X utf8 python\test_training.py
if errorlevel 1 goto fail
dotnet bin\Release\net8.0\CardLab.dll bench 100 blue
if errorlevel 1 goto fail
echo 检查通过。以上为模拟器验证，未训练新的模型。
if not "%1"=="--auto" pause
exit /b 0
:fail
echo 检查失败，请查看上方提示。
if not "%1"=="--auto" pause
exit /b 1
