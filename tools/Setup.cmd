@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install.ps1" -Action Menu -PluginSource "%~dp0Payload\Plugin\SwarmQueenMultiplayer.dll" -NoPause
set result=%errorlevel%
if not "%result%"=="0" echo Installer failed. See the PowerShell error above.
pause
exit /b %result%
