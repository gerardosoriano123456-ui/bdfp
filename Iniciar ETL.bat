@echo off
setlocal
cd /d "%~dp0"

dotnet build ".\src\OpinionEtl.Desktop\OpinionEtl.Desktop.csproj" --configuration Release
if errorlevel 1 (
    echo.
    echo No se pudo compilar el programa. Revisa los errores anteriores.
    pause
    exit /b 1
)

start "" ".\src\OpinionEtl.Desktop\bin\Release\net8.0-windows\OpinionEtl.Desktop.exe"
