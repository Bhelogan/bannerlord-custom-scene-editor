@echo off
setlocal

set PROJ=%~dp0CustomSceneCreator\CustomSceneCreator.csproj
set DIST=%~dp0Dist\CustomSceneCreator
set GAME=F:\SteamLibrary\steamapps\common\Mount ^& Blade II Bannerlord\Modules\CustomSceneCreator

echo Building Custom Bannerlord Scene Creator...
"C:\Program Files\dotnet\dotnet.exe" build "%PROJ%" -c Release -p:Platform=x64
if %ERRORLEVEL% neq 0 (
    echo.
    echo Build FAILED. Aborting.
    exit /b %ERRORLEVEL%
)

rem The user-facing tools, and only those, beside the module in Dist. Rebuilt every time so it never drifts
rem from tools\. Everything else in tools\ (tests, navmesh dev scripts, manual graphics, packaging) stays out.
set TOOLS_SRC=%~dp0tools
set TOOLS_DIST=%~dp0Dist\tools
if exist "%TOOLS_DIST%" rmdir /s /q "%TOOLS_DIST%"
mkdir "%TOOLS_DIST%\regenerate"
for %%F in (README_TOOLS.txt check_scene_folders.py bake_scene.py bake_config.json README_BAKE.md) do copy /y "%TOOLS_SRC%\%%F" "%TOOLS_DIST%\" >nul
for %%F in (README_REGENERATE.md build_asset_dump.ps1 build_scene_catalog.ps1 build_script_catalog.ps1) do copy /y "%TOOLS_SRC%\%%F" "%TOOLS_DIST%\regenerate\" >nul
echo User tools refreshed in "%TOOLS_DIST%".

echo.
set /p COPY_TO_GAME="Build succeeded. Deploy to game Modules folder? (y/n): "
if /i not "%COPY_TO_GAME%"=="y" goto :done

echo Deploying to "%GAME%" ...
if not exist "%GAME%" mkdir "%GAME%"
xcopy /e /y /i "%DIST%\*" "%GAME%\"
if %ERRORLEVEL% neq 0 (
    echo Deploy FAILED.
    exit /b %ERRORLEVEL%
)
echo Deployed.

:done
echo.
echo Done.
pause
endlocal
