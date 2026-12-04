@echo off
call "%~dp0test-ui.cmd" --associations
exit /b %errorlevel%
