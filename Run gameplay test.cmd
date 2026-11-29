@echo off
setlocal
set "REPLAY_TEST_ROOT=%~dp0"
set "REPLAY_TEST_OUTPUT=%REPLAY_TEST_ROOT%gameplay-validation\manual-admin-%RANDOM%-%RANDOM%-fc27-144-frame-times"
echo EA FC 27 must be running before starting this test.
echo This file must be started with right-click, Run as administrator.
echo Trace access is checked first. Then keep the same EA FC scene focused for about four minutes.
echo.
"C:\Users\ashas\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File "%REPLAY_TEST_ROOT%gameplay-validation\20261020-run-admin-comparison.ps1" -OutputDirectory "%REPLAY_TEST_OUTPUT%"
set "REPLAY_TEST_EXIT=%ERRORLEVEL%"
echo.
echo Evidence and status: %REPLAY_TEST_OUTPUT%
if not "%REPLAY_TEST_EXIT%"=="0" echo Test stopped. The reason is printed above and saved in "%REPLAY_TEST_OUTPUT%.failure.txt".
pause
exit /b %REPLAY_TEST_EXIT%
