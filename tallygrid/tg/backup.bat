@echo off
cd /d "%~dp0"
call npx tsx scripts/db.ts backup
pause
