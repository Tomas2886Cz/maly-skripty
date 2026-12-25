@echo off
chcp 65001 >nul
python "%~dp0yt_clip.py" %*
if errorlevel 1 (
    pause
) else (
    timeout /t 5 >nul
)
