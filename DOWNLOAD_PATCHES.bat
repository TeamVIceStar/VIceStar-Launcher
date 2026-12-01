@echo off
setlocal
cd /d "%~dp0"

echo ViceStar - download and extract patch archives
echo Source: https://www.mediafire.com/file/g5owahzjid1xe96/Patches.rar/file
echo Target: RockstarGamesLauncher\Resources\Patches
echo.

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\DownloadPatches.ps1" %*
set "RESULT=%ERRORLEVEL%"

echo.
if not "%RESULT%"=="0" (
    echo Patch download or extraction failed with exit code %RESULT%.
) else (
    echo Patch download and extraction completed.
)
pause
exit /b %RESULT%
