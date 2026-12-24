@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\tallygrid.ps1" restart
pause
