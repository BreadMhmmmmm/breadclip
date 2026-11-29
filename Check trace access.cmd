@echo off
setlocal
echo Close EA FC and the EA app first, then run this file as administrator.
echo This checks Windows trace access without recording or requiring game focus.
echo It saves token and ETW permission details; it changes no security settings.
echo.
"C:\Users\ashas\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File "%~dp0Verification\InspectTraceAccess.ps1"
set "REPLAY_TRACE_EXIT=%ERRORLEVEL%"
echo.
pause
exit /b %REPLAY_TRACE_EXIT%
