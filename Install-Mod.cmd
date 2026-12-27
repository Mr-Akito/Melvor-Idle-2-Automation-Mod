@echo off
setlocal
echo Melvor Idle 2 Automation Mod Installer
echo.
where pwsh >nul 2>nul
if %errorlevel%==0 (
    pwsh -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-Melvor2Mod.ps1" %*
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-Melvor2Mod.ps1" %*
)
set "rc=%errorlevel%"
echo.
if %rc%==0 (
    echo Done. Launch Melvor Idle 2 through Steam; the Melvor Automation HUD appears in-game once a character loads.
) else (
    echo Installer finished with error code %rc%.
)
if "%MELVOR2_NO_PAUSE%"=="" pause
exit /b %rc%
