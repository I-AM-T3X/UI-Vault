@echo off
setlocal
title UI Vault Setup
cd /d "%~dp0"

echo ============================================================
echo   UI Vault Setup
echo ============================================================
echo.
echo   This will:
echo     1. Build UIVault.exe from the code in this folder
echo     2. Sign it with your own certificate (optional)
echo     3. Put the finished UIVault.exe in this folder:
echo        %~dp0
echo.
echo   Nothing gets installed, and this window won't close on its own.
echo.
pause
echo.

rem ---------------------------------------------------------------
rem  Check: are we in the right folder (not inside a zip)?
rem ---------------------------------------------------------------
if exist "src\MainForm.cs" goto :folder_ok
echo ------------------------------------------------------------
echo   PROBLEM: I can't find UI Vault's code next to this file.
echo ------------------------------------------------------------
echo.
echo   This usually means one of these:
echo.
echo   * You opened this file from INSIDE the zip without extracting it.
echo     Fix: close this window, right-click the zip, choose "Extract All...",
echo     then open the extracted folder and run "Build UI Vault.cmd" from there.
echo.
echo   * You moved "Build UI Vault.cmd" out of its folder.
echo     Fix: put it back in the main UI Vault folder (the one with "src" in it).
echo.
goto :fail
:folder_ok

rem ---------------------------------------------------------------
rem  Check: is UI Vault running? (A running exe can't be replaced.)
rem ---------------------------------------------------------------
:check_running
tasklist /fi "imagename eq UIVault.exe" /nh 2>nul | find /i "UIVault.exe" >nul
if errorlevel 1 goto :not_running
echo ------------------------------------------------------------
echo   UI Vault is running right now, so it can't be replaced.
echo ------------------------------------------------------------
echo.
echo   Close it first. If it's down by the clock in the system tray,
echo   right-click its icon and choose Exit.
echo.
echo   Then come back here and press any key to check again.
pause >nul
echo.
goto :check_running
:not_running

rem ---------------------------------------------------------------
rem  Step 1: build
rem ---------------------------------------------------------------
echo [Step 1 of 3] Building UIVault.exe...
echo.
call "scripts\build.cmd"
if errorlevel 1 goto :build_failed
echo.
echo   Build OK.
echo.

rem ---------------------------------------------------------------
rem  Step 2: sign (optional)
rem ---------------------------------------------------------------
echo [Step 2 of 3] Sign it? (optional)
echo.
echo   Signing puts your name on the exe and lets Windows tell you if the
echo   file is ever changed. It's only trusted on THIS PC.
echo   Windows will pop up a security warning asking if you trust the
echo   certificate. Click YES on that, or signing won't work.
echo.
echo   You can skip this. UI Vault works the same either way.
echo.
choice /c YN /n /m "  Sign UIVault.exe now? [Y/N] "
if errorlevel 2 goto :skip_sign
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "scripts\Sign-UIVault.ps1" -Path "%~dp0dist\UIVault.exe" -NoPause
if errorlevel 1 goto :sign_failed
echo.
goto :copy

:sign_failed
echo.
echo ------------------------------------------------------------
echo   Signing didn't work (the reason is in red above).
echo ------------------------------------------------------------
echo.
echo   That's OK. UI Vault still works fine without it.
echo   The most common cause is clicking "No" on the Windows security popup.
echo   You can run "Build UI Vault.cmd" again any time to retry.
echo.
choice /c YN /n /m "  Keep going without signing? [Y/N] "
if errorlevel 2 goto :fail
echo.
goto :copy

:skip_sign
echo.
echo   Skipped signing.
echo.

rem ---------------------------------------------------------------
rem  Step 3: copy the finished exe into this folder
rem ---------------------------------------------------------------
:copy
echo [Step 3 of 3] Putting UIVault.exe in this folder...
copy /y "dist\UIVault.exe" "UIVault.exe" >nul
if errorlevel 1 goto :copy_failed
echo.
echo ============================================================
echo   ALL DONE!
echo ============================================================
echo.
echo   Your app is here:
echo     %~dp0UIVault.exe
echo.
echo   Tip: right-click UIVault.exe and choose Send to ^> Desktop
echo   (create shortcut), or Pin to Start, so it's easy to find.
echo.
choice /c YN /n /m "  Open UI Vault now? [Y/N] "
if errorlevel 2 goto :end
start "" "%~dp0UIVault.exe"
goto :end

:copy_failed
echo.
echo ------------------------------------------------------------
echo   PROBLEM: couldn't copy UIVault.exe into this folder.
echo ------------------------------------------------------------
echo.
echo   * If UI Vault is open, close it (tray icon ^> Exit) and run this again.
echo   * If this folder is somewhere protected like Program Files, move the
echo     whole UI Vault folder to your Desktop or Documents and try again.
echo.
echo   The built app is still here if you need it:
echo     %~dp0dist\UIVault.exe
echo.
goto :fail

:build_failed
echo.
echo ------------------------------------------------------------
echo   PROBLEM: the build failed (details above).
echo ------------------------------------------------------------
echo.
echo   * If it says the file is in use: close UI Vault (tray icon ^> Exit) and retry.
echo   * If this folder is somewhere protected like Program Files, move the
echo     whole UI Vault folder to your Desktop or Documents and try again.
echo   * Otherwise, please open an issue on GitHub and paste everything
echo     in this window: https://github.com/I-AM-T3X/UI-Vault/issues
echo.
goto :fail

:fail
echo Setup did not finish.
echo.
echo Press any key to close this window.
pause >nul
exit /b 1

:end
echo.
echo Press any key to close this window.
pause >nul
exit /b 0
