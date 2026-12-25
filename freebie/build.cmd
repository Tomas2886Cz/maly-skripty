@echo off
rem Builds app\Freebie.exe and release\Freebie-1.0.0.zip. Quit Freebie first.
cd /d "%~dp0"
dotnet build src -c Release -o app || exit /b 1
if not exist release mkdir release
powershell -NoProfile -Command "Compress-Archive -Force app\Freebie.exe release\Freebie-1.0.0.zip" || exit /b 1
