@echo off
rem Tar bort Kursappen (genvagar och programmet). Din kod och dina commits rors inte.
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0verktyg\installera.ps1" -App Kursappen -Avinstallera
pause
