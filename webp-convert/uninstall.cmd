@echo off
rem Double-click to remove the "Convert to PNG / JPG" right-click entries.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1"
pause
