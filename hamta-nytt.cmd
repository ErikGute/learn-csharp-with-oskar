@echo off
rem Hamtar nytt fran lararen: sparar ditt arbete, hamtar, loser konflikter och pushar.
chcp 65001 >nul
cd /d "%~dp0"
echo Startar (forsta gangen tar det en halv minut)...
dotnet run --project verktyg\HamtaNytt -v q -- "%~dp0."
echo.
pause
