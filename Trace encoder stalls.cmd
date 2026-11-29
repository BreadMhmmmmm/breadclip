@echo off
setlocal
echo Run this file with right-click, Run as administrator.
echo Close EA FC and fully exit the EA app, including its tray icon, first.
echo This records one desktop frame and profiles 80 short
echo encoder sessions, with GPU/thread tracing for up to three minutes.
echo Logs and the local ETL trace remain in gameplay-validation.
echo No GPU reset or driver changes are performed.
echo.
"C:\Users\ashas\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File "%~dp0Verification\TraceEncoderSetup.ps1"
set "REPLAY_TRACE_EXIT=%ERRORLEVEL%"
echo.
pause
exit /b %REPLAY_TRACE_EXIT%
