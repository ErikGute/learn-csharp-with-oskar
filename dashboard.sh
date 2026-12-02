#!/bin/sh
# Startar Kursappen (fungerar utan internet).
cd "$(dirname "$0")"
dotnet run --project verktyg/Kursappen -- "$@"
