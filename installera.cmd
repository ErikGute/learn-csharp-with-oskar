@echo off
rem Installerar Kursappen: ikon i Start-menyn och pa skrivbordet.
rem Kor den igen nar lararen har uppdaterat appen.
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0verktyg\installera.ps1" -App Kursappen
pause
