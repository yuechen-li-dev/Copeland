@echo off
setlocal
cd /d "%~dp0"
set "proof=tools\Aurelian.GraphicsProof\bin\Release\net10.0\Aurelian.GraphicsProof.dll"
set "project=tools\Aurelian.GraphicsProof"
for %%A in (%*) do if /i "%%~A"=="--mountain-pass" (
    set "project=Games\MountainPass"
    set "proof=Games\MountainPass\bin\Release\net10.0\MountainPass.dll"
)
if not exist "%proof%" (
    dotnet build "%project%" -c Release
    if errorlevel 1 exit /b 1
)
set "assets=artifacts\local\forest\assets"
set "prepare="
if not exist "%assets%\leaves_arm.jpg" set "prepare=1"
if not exist "%assets%\assets.toml" set "prepare=1"
if defined prepare (
    echo Preparing the forest with Midori and Poly Haven assets...
    python tools\aurelian-forest\prepare.py "%proof%"
    if errorlevel 1 exit /b 1
)
for %%A in (%*) do if /i "%%~A"=="--drive" if not exist "%assets%\drive.toml" (
    echo Preparing rally car and gravel...
    python tools\aurelian-forest\drive.py
    if errorlevel 1 exit /b 1
)
for %%A in (%*) do if /i "%%~A"=="--mixed" (
    python tools\aurelian-forest\sources.py --surfaces
    if errorlevel 1 exit /b 1
)
if "%project%"=="Games\MountainPass" (
    for %%A in (%*) do if /i "%%~A"=="--dev" goto watch
)
echo Loading forest and preparing Vulkan shaders...
if /i "%~1"=="--capture" (
    dotnet "%proof%" --forest %*
) else (
    dotnet "%proof%" --forest --play %*
)
exit /b %errorlevel%

:watch
set "MountainPassDev=true"
dotnet watch --project "%project%" --configuration Release -- %*
exit /b %errorlevel%
