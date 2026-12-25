@echo off
rem Builds app\Spigot.exe and release\Spigot-1.0.0.zip. Quit Spigot first.
cd /d "%~dp0"
dotnet build src -c Release -o app || exit /b 1
if not exist release mkdir release
powershell -NoProfile -Command "Compress-Archive -Force app\Spigot.exe release\Spigot-1.0.0.zip" || exit /b 1
