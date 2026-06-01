@echo off
cd /d "%~dp0"
echo Building HEALPix-indexed Gaia cache from _gaia\*.ecsv ...
echo This is a one-time operation (~3-5 minutes, ~3 GB output).
echo.
python build_gaia_cache.py
pause
