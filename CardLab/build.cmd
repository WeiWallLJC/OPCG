@echo off
setlocal
cd /d "%~dp0"
set "DOTNET_CLI_HOME=%CD%"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
set "DOTNET_GENERATE_ASPNET_CERTIFICATE=false"
set "DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=0"
dotnet build CardLab.csproj -c Release -p:UseSharedCompilation=false -v:q
exit /b %errorlevel%
