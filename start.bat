@echo off
rem CoiPlanner launcher: update from GitHub, build if needed, start the site, open the browser.
rem Double-click to run. Close this window to stop the site.
setlocal EnableExtensions
chcp 65001 >nul
cd /d "%~dp0"

set "BRANCH=feature/domain-model"
set "PORT=5062"
set "STAMP=.launcher\last-build.txt"

where git >nul 2>&1
if errorlevel 1 (
  echo [ERROR] git was not found. Install Git for Windows first.
  pause
  exit /b 1
)
where dotnet >nul 2>&1
if errorlevel 1 (
  echo [ERROR] dotnet was not found. Install the .NET 8 SDK first.
  pause
  exit /b 1
)

echo === Checking for updates on GitHub ===
git fetch origin %BRANCH% >nul 2>&1
if errorlevel 1 (
  echo Could not reach GitHub. Skipping the update.
  goto :afterupdate
)
set "CUR="
for /f %%b in ('git rev-parse --abbrev-ref HEAD') do set "CUR=%%b"
if /i not "%CUR%"=="%BRANCH%" (
  echo Current branch is "%CUR%", not "%BRANCH%". Skipping the update.
  goto :afterupdate
)
git pull --ff-only origin %BRANCH%
if errorlevel 1 (
  echo Update failed ^(local changes or diverged history^). Starting the current version.
)

:afterupdate
set "HEAD="
for /f %%h in ('git rev-parse HEAD') do set "HEAD=%%h"
set "LAST="
if exist "%STAMP%" set /p LAST=<"%STAMP%"
set "DIRTY="
for /f "delims=" %%s in ('git status --porcelain') do set "DIRTY=1"

set "NEEDBUILD="
if not "%HEAD%"=="%LAST%" set "NEEDBUILD=1"
if defined DIRTY set "NEEDBUILD=1"
if not exist "bin\Release" set "NEEDBUILD=1"
if not defined NEEDBUILD (
  echo Already built for this version. Skipping the build.
  goto :findport
)

echo === Building ^(takes about 30 seconds^) ===
dotnet build CoiPlanner.csproj -c Release -nologo -v q
if errorlevel 1 (
  echo [ERROR] Build failed.
  pause
  exit /b 1
)
if not exist ".launcher" mkdir ".launcher"
>"%STAMP%" echo %HEAD%

:findport
netstat -ano | findstr /R /C:":%PORT% .*LISTENING" >nul
if not errorlevel 1 (
  set /a PORT+=1
  if %PORT% GTR 5100 (
    echo [ERROR] No free port between 5062 and 5100.
    pause
    exit /b 1
  )
  goto :findport
)

echo === Starting http://localhost:%PORT% ^(close this window to stop^) ===
start "" /min cmd /c "ping -n 8 127.0.0.1 >nul & start http://localhost:%PORT%"
dotnet run --project CoiPlanner.csproj -c Release --no-build --no-launch-profile --urls http://localhost:%PORT%
pause
