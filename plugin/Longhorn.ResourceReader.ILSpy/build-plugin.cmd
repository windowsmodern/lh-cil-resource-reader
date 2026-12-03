@echo off
setlocal
rem Keep the .NET CLI's first-run state inside the workspace.  A locked-down
rem profile can otherwise make dotnet fail before MSBuild starts.
set "DOTNET_CLI_HOME=%~dp0..\..\..\Temp\dotnet-home"
if not exist "%DOTNET_CLI_HOME%" mkdir "%DOTNET_CLI_HOME%"
set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"
set "DOTNET_NOLOGO=1"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"

dotnet build "%~dp0Longhorn.ResourceReader.ILSpy.csproj" -c Release
if errorlevel 1 exit /b 1
echo.
echo Output: %~dp0bin\Release\Longhorn.ResourceReader.ILSpy.Plugin.dll
exit /b 0
