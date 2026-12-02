@echo off
rem Builds UIVault.exe using the C# compiler that ships with Windows (.NET Framework 4.x).
rem Nothing to install. Output goes to the "dist" folder.
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Couldn't find csc.exe from .NET Framework 4.x.
  exit /b 1
)

if not exist dist mkdir dist

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu ^
  /win32icon:src\UIVault.ico /resource:src\UIVault.ico,UIVault.ico ^
  /out:dist\UIVault.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  /r:System.Web.Extensions.dll /r:System.Core.dll ^
  src\*.cs
if errorlevel 1 exit /b 1

if /i "%~1"=="test" (
  "%CSC%" /nologo /target:exe /out:dist\Tests.exe ^
    /r:dist\UIVault.exe /r:System.Windows.Forms.dll /r:System.IO.Compression.dll ^
    /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll /r:System.Core.dll ^
    tests\Tests.cs
  if errorlevel 1 exit /b 1
  dist\Tests.exe
  if errorlevel 1 exit /b 1
)

copy /y scripts\Sign-UIVault.ps1 dist\ >nul
copy /y scripts\Sign-UIVault.cmd dist\ >nul
echo.
echo Built dist\UIVault.exe
