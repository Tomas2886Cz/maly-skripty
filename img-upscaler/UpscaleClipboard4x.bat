@echo off
rem Upscales images copied in Explorer (or files dragged onto this .bat).
rem Extra options also work, e.g.  UpscaleClipboard.bat --scale 4 --method lanczos
where py >nul 2>nul
if %errorlevel%==0 (
    py "%~dp0clipboard_upscale.py" --scale 4 %*
) else (
    python "%~dp0clipboard_upscale.py" --scale 4 %*
)
pause