@echo off
setlocal
cd /d "%~dp0"

echo ViceStar - install build prerequisites and build Release
echo This may download Visual Studio workloads, .NET, CMake, Rust, and source dependencies.
echo Discord RPC works with the bundled helper. The separate SDK is optional.
echo.

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\InstallAndBuild.ps1"
set "RESULT=%ERRORLEVEL%"

echo.
if not "%RESULT%"=="0" (
    echo Setup or build failed with exit code %RESULT%.
) else (
    echo Setup and Release build completed.
)
pause
exit /b %RESULT%
