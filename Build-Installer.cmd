@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Installer.ps1" %*
set "RESULT=%ERRORLEVEL%"
echo.
if not "%RESULT%"=="0" (
  echo ScreenSparrow installer build FAILED. See the error above.
) else (
  echo ScreenSparrow installer build completed. Find the EXE in dist\installer.
)
echo.
pause
exit /b %RESULT%
