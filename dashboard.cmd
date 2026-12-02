@echo off
rem Startar Kursappen utan att installera den (fungerar utan internet).
rem Vill du ha en ikon i Start-menyn? Dubbelklicka pa installera.cmd i stallet.
chcp 65001 >nul
cd /d "%~dp0"
dotnet run --project verktyg\Kursappen -- %*
pause
