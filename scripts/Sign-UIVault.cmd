@echo off
rem Double-click this to self-sign UIVault.exe (it sits next to this file).
rem Runs Sign-UIVault.ps1 without changing your PowerShell execution policy.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Sign-UIVault.ps1" %*
echo.
pause
