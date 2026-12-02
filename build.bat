@echo off
setlocal enabledelayedexpansion

set "CONFIG=Debug"
set "FIRST_ARG=%~1"
set "SKIP_FIRST=0"
if not "!FIRST_ARG!"=="" (
    if not "!FIRST_ARG:~0,1!"=="-" if not "!FIRST_ARG:~0,1!"=="/" (
        set "CONFIG=!FIRST_ARG!"
        set "SKIP_FIRST=1"
    )
)
if "!SKIP_FIRST!"=="1" shift

set "EXTRA_ARGS="
:collect_args
if "%~1"=="" goto :args_done
set "EXTRA_ARGS=!EXTRA_ARGS! %1"
shift
goto :collect_args
:args_done

set "SCRIPT_DIR=%~dp0"
set "PROJECT_PATH=%SCRIPT_DIR%STARGAZER custom chart\STARGAZER custom chart.csproj"
set "DEFAULT_GAME_PATH=H:\steam\steamapps\common\Sixtar Gate STARGAZER"

if not defined GAME_PATH (
    if exist "%DEFAULT_GAME_PATH%" (
        set "GAME_PATH=%DEFAULT_GAME_PATH%"
    )
)

:strip_game_slash
if defined GAME_PATH (
    if "!GAME_PATH:~-1!"=="\" (
        set "GAME_PATH=!GAME_PATH:~0,-1!"
        goto :strip_game_slash
    )
    if "!GAME_PATH:~-1!"=="/" (
        set "GAME_PATH=!GAME_PATH:~0,-1!"
        goto :strip_game_slash
    )
)

echo [INFO] Configuration: %CONFIG%
if defined GAME_PATH echo [INFO] GamePath: %GAME_PATH%

where dotnet >nul 2>&1
if %errorlevel%==0 (
    if defined GAME_PATH (
        dotnet build "%PROJECT_PATH%" -c "%CONFIG%" -p:GamePath="%GAME_PATH%"!EXTRA_ARGS!
    ) else (
        dotnet build "%PROJECT_PATH%" -c "%CONFIG%"!EXTRA_ARGS!
    )
    exit /b %errorlevel%
)

set "MSBUILD_PATH="
for %%d in ("C:\Program Files\Microsoft Visual Studio" "C:\Program Files (x86)\Microsoft Visual Studio") do (
    for %%v in (18 2026 2022 2019) do (
        for %%e in (Community Professional Enterprise BuildTools) do (
            if exist "%%~d\%%v\%%e\MSBuild\Current\Bin\MSBuild.exe" (
                set "MSBUILD_PATH=%%~d\%%v\%%e\MSBuild\Current\Bin\MSBuild.exe"
                goto :found
            )
        )
    )
)

:found
if "!MSBUILD_PATH!"=="" (
    echo [ERROR] Neither dotnet nor MSBuild was found.
    exit /b 1
)

if defined GAME_PATH (
    "!MSBUILD_PATH!" "%PROJECT_PATH%" /p:Configuration="%CONFIG%" /p:Platform="AnyCPU" /p:GamePath="%GAME_PATH%" /p:UseSharedCompilation=false /nr:false /t:Restore;Build /v:minimal /nologo!EXTRA_ARGS!
) else (
    "!MSBUILD_PATH!" "%PROJECT_PATH%" /p:Configuration="%CONFIG%" /p:Platform="AnyCPU" /p:UseSharedCompilation=false /nr:false /t:Restore;Build /v:minimal /nologo!EXTRA_ARGS!
)
exit /b %errorlevel%
