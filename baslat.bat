@echo off
setlocal
cd /d "%~dp0"
set "EXE=%~dp0bin\Release\net48\WiseScadaMCPServer.exe"
rem MCP clients may omit the Windows program and NuGet configuration paths.
if not defined ProgramData set "ProgramData=%SystemDrive%\ProgramData"
if not defined ProgramFiles set "ProgramFiles=%SystemDrive%\Program Files"
if not defined ProgramW6432 set "ProgramW6432=%ProgramFiles%"
if "%ProgramFiles(x86)%"=="" set "ProgramFiles(x86)=%SystemDrive%\Program Files (x86)"
dotnet build "%~dp0WiseScadaMCPServer.csproj" -c Release -v:q --nologo 1>&2
if errorlevel 1 exit /b 1
"%EXE%" --auto %*
exit /b %errorlevel%
