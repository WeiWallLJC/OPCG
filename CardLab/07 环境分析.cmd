@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
set "report=runs\环境分析\环境分析.html"
if not exist ".venv\Scripts\python.exe" goto cached
set "OMP_NUM_THREADS=1"
set "MKL_NUM_THREADS=1"
echo 正在读取自对弈和换边记录，不会开始新的训练。
".venv\Scripts\python.exe" -B -u -X utf8 python\meta_report.py %*
if errorlevel 1 goto failed
:cached
if not exist "%report%" goto empty
start "" "%report%"
exit /b 0
:failed
echo 刷新失败。若已有报告，将保留上一次的快照，请核对时间。
pause
if exist "%report%" goto cached
exit /b 1
:empty
echo 暂时没有分析记录，请先使用 04 AI训练 完成一批自对弈。
pause
exit /b 1
