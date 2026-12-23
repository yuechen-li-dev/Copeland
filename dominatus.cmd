@echo off
cd /d "%~dp0"
dotnet run --project Games/Dominatus/Dominatus.Game -c Release -- %*
