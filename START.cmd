@echo off
cd /d "%~dp0"
dotnet run --project "%~dp0RouterConsole.csproj"
echo.
pause
