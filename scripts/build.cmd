@echo off
rem Builds dist\UIVault.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
rem Most people should double-click "Build UI Vault.cmd" in the main folder instead.
rem   build.cmd        build only
rem   build.cmd test   build and run the tests
setlocal
cd /d "%~dp0.."

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" goto :nocsc

if not exist dist mkdir dist
if exist dist\UIVault.exe del /f /q dist\UIVault.exe 2>nul
if exist dist\UIVault.exe goto :locked

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /win32icon:src\UIVault.ico /resource:src\UIVault.ico,UIVault.ico /out:dist\UIVault.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll /r:System.Core.dll src\*.cs
if errorlevel 1 exit /b 1

if /i not "%~1"=="test" goto :copyscripts
"%CSC%" /nologo /target:exe /out:dist\Tests.exe /r:dist\UIVault.exe /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll /r:System.Core.dll tests\Tests.cs
if errorlevel 1 exit /b 1
dist\Tests.exe
if errorlevel 1 exit /b 1

:copyscripts
copy /y scripts\Sign-UIVault.ps1 dist\ >nul
copy /y scripts\Sign-UIVault.cmd dist\ >nul
echo Built dist\UIVault.exe
exit /b 0

:nocsc
echo Couldn't find the C# compiler that normally comes with Windows (.NET Framework 4.x).
echo Make sure Windows Update is up to date, or turn on ".NET Framework 4.8 Advanced Services"
echo under Control Panel ^> Programs ^> Turn Windows features on or off.
exit /b 2

:locked
echo dist\UIVault.exe is in use, so it can't be replaced.
echo Close UI Vault first. If it's in the system tray, right-click its icon and choose Exit.
exit /b 3
