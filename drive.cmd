@echo off
setlocal
cd /d "%~dp0"
call forest.cmd %* --drive
exit /b %errorlevel%
