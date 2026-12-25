@echo off
rem Cuts the background out of images copied in Explorer (or a copied picture, or files dragged onto this .bat)
rem using Photoshop's Select Subject. Extra options also work, e.g.  CutoutClipboard.bat --trim --close
where py >nul 2>nul
if %errorlevel%==0 (
    py "%~dp0clipboard_cutout.py" %*
) else (
    python "%~dp0clipboard_cutout.py" %*
)
pause
 