@echo off
setlocal
echo Run this file with right-click, Run as administrator.
echo It checks native video-write and replay-export failures on a temporary
echo 64 MiB virtual disk, verifies cleanup and export retry, then deletes the disk.
echo Diagnostic logs and an earlier video segment remain in gameplay-validation.
echo.
"C:\Users\ashas\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File "%~dp0Verification\TestNativeDiskFull.ps1"
set "REPLAY_DISK_TEST_EXIT=%ERRORLEVEL%"
echo.
pause
exit /b %REPLAY_DISK_TEST_EXIT%
