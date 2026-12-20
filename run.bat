@echo off
setlocal
cd /d "%~dp0"

echo ==================================================
echo   Lang Nghe - Clean-Room Full-Stack Launcher
echo ==================================================

where dotnet >nul 2>&1
if errorlevel 1 (
    echo [ERROR] .NET SDK not found in PATH. Please install .NET 10 SDK.
    pause
    exit /b 1
)

echo Building solution...
dotnet build src/LangNghe.Server/LangNghe.Server.csproj -c Release --nologo
if errorlevel 1 (
    echo [ERROR] Build failed.
    pause
    exit /b 1
)

echo Starting LangNghe.Server at http://127.0.0.1:5000 ...
start "" cmd /c "timeout /t 2 /nobreak >nul && start http://127.0.0.1:5000"
dotnet run --project src/LangNghe.Server/LangNghe.Server.csproj -c Release --no-build --urls http://127.0.0.1:5000

endlocal
