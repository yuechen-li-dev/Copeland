@echo off
setlocal
cd /d "%~dp0"
call forest.cmd %* --drive --mixed --mountain-pass
exit /b %errorlevel%
