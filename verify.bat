@echo off
setlocal
cd /d "%~dp0"
set "TEST_EXE=%~dp0bin\Release\net48\WiseScadaMCPServer.exe"
set "BUILD_ARGS="
if /i "%~1"=="--alternate" (
  set "BUILD_ARGS=-p:OutputPath=bin\TagRelease"
  set "TEST_EXE=%~dp0bin\TagRelease\WiseScadaMCPServer.exe"
  set "WISE_TEST_EXE=%~dp0bin\TagRelease\WiseScadaMCPServer.exe"
)
dotnet build WiseScadaMCPServer.csproj -c Release --warnaserror %BUILD_ARGS%
if errorlevel 1 exit /b 1
start "" /wait "%TEST_EXE%" --self-test
if errorlevel 1 exit /b 1
if not exist ".venv\Scripts\python.exe" (
  echo Test client missing. Run uv sync --locked.
  exit /b 1
)
".venv\Scripts\python.exe" -X utf8 Tests\smoke.py --bat
exit /b %errorlevel%
