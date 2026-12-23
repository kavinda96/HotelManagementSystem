@echo off
setlocal
set "KEEPER_SIMULATOR_ALIAS=1"
call "%~dp0Start-BlueSky.cmd"
exit /b %errorlevel%
