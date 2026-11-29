@echo off
setlocal
pushd "%~dp0"
echo This observes graphics recovery; it does not reset the GPU automatically.
echo No administrator access is required. Save work and close games first.
echo Follow the prompts here so the action occurs while recording is active.
echo.
"%USERPROFILE%\.dotnet\dotnet.exe" "%~dp0Verification\bin\Release\net8.0-windows10.0.22621.0\win-x64\BufferChecks.dll" device-loss-interactive
set "REPLAY_GPU_TEST_EXIT=%ERRORLEVEL%"
echo.
popd
pause
exit /b %REPLAY_GPU_TEST_EXIT%
