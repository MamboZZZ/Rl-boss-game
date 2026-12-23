@echo off
setlocal
if not exist "%~dp0Builds\Arena\ArenaRL.exe" (
    echo ArenaRL.exe is missing. In Unity choose ArenaRL ^> Build Windows Player.
    echo See README.md for setup.
    pause
    exit /b 1
)
start "" /D "%~dp0Builds\Arena" "%~dp0Builds\Arena\ArenaRL.exe" %*
exit /b %errorlevel%
