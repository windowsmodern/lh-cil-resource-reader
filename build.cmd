@echo off
setlocal
set "ROOT=%~dp0"
set "MSBUILD=%ProgramFiles(x86)%\MSBuild\14.0\Bin\MSBuild.exe"

if exist "%MSBUILD%" goto build
set "MSBUILD=msbuild"

:build
echo Using MSBuild: %MSBUILD%
"%MSBUILD%" "%ROOT%ResourceReader.sln" /t:Rebuild /p:Configuration=Release /v:minimal
if errorlevel 1 (
    echo.
    echo Build failed.
    exit /b 1
)

echo.
echo Running tests...
"%ROOT%tests\Longhorn.ResourceReader.Tests\bin\Release\ResourceReader.Tests.exe"
if errorlevel 1 (
    echo.
    echo Tests failed.
    exit /b 1
)

echo.
echo Build and tests succeeded.
exit /b 0
