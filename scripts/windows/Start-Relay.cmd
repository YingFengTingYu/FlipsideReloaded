@echo off
setlocal
cd /d "%~dp0"
echo Starting Flipside relay on port 5088.
echo Leave this window open while playing. Press Ctrl+C to stop the relay.
"%~dp0Flipside.Server.exe" --urls "http://0.0.0.0:5088"
exit /b %ERRORLEVEL%
