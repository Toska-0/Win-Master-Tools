@echo off
chcp 65001 >nul
echo [1/2] Сборка Win11MasterTools.exe...
dotnet publish Win11Master.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
if %errorlevel% neq 0 (
    echo Ошибка сборки основного приложения!
    pause
    exit /b 1
)

echo [2/2] Сборка установщика Win11MasterTools_Setup_v1.5.3.exe...
dotnet publish installer\Win11MasterTools.Setup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=true -p:TrimMode=partial -o dist
if %errorlevel% neq 0 (
    echo Ошибка сборки установщика!
    pause
    exit /b 1
)

echo.
echo Готово! Файлы в папке dist\:
echo   - dist\Win11MasterTools.exe
echo   - dist\Win11MasterTools_Setup_v1.5.3.exe
pause
