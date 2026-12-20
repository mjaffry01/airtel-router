@echo off
cd /d "%~dp0"
dotnet run --project "%~dp0Desktop\RouterDesktop.csproj"
echo.
pause
