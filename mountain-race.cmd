@echo off
call "%~dp0mountain-pass.cmd" --race %*
exit /b %errorlevel%
