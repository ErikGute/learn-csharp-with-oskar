# =========================================================================
#  Installerar Kursappen som ett vanligt program med ikon i Start-menyn
#  och på skrivbordet.
#
#  Du behöver inte köra den här filen direkt. Dubbelklicka i stället på:
#    installera.cmd      installerar eller uppdaterar Kursappen
#    avinstallera.cmd    tar bort Kursappen
#
#  Kör installationen igen när läraren har uppdaterat appen.
# =========================================================================
param([switch]$Avinstallera)

$ErrorActionPreference = 'Stop'
$App = 'Kursappen'
$repo = Split-Path $PSScriptRoot -Parent
$namn = 'Kursappen'
$programmapp = Join-Path $env:LOCALAPPDATA "$App\app"
$genvagar = @(
    (Join-Path ([Environment]::GetFolderPath('Programs')) "$namn.lnk"),
    (Join-Path ([Environment]::GetFolderPath('Desktop')) "$namn.lnk")
)

function Stoppa-App {
    $igang = Get-Process -Name $App -ErrorAction SilentlyContinue
    $igang += Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like "*$App.dll*" } |
        ForEach-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }
    if ($igang) {
        Write-Host "Stänger $namn som är igång ..."
        $igang | Stop-Process -Force
        Start-Sleep -Seconds 1
    }
}

Write-Host ""
if ($Avinstallera) {
    Stoppa-App
    $genvagar | Where-Object { Test-Path $_ } | Remove-Item
    if (Test-Path $programmapp) { Remove-Item $programmapp -Recurse -Force }
    Write-Host "$namn är avinstallerad." -ForegroundColor Green
    exit 0
}

# 1. Finns .NET SDK?
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Host "Hittar inte .NET. Installera .NET 10 SDK först:" -ForegroundColor Red
    Write-Host "  https://dotnet.microsoft.com/download"
    exit 1
}

# 2. Bygg appen till en egen mapp utanför repot
Stoppa-App
Write-Host "Bygger $namn (tar en liten stund första gången) ..."
if (Test-Path $programmapp) { Remove-Item $programmapp -Recurse -Force }
& $dotnet.Source publish (Join-Path $repo "verktyg\$App") -c Release -o $programmapp --nologo -v q
if ($LASTEXITCODE -ne 0) {
    Write-Host "Bygget misslyckades. Läs felet ovanför och fråga läraren." -ForegroundColor Red
    exit 1
}
$dll = Join-Path $programmapp "$App.dll"
# så att appen kan säga till när läraren har uppdaterat den
& $dotnet.Source $dll skriv-version --repo $repo

# 3. Genvägar. dotnet.exe är signerad av Microsoft, så skolans säkerhetsregler stoppar den inte.
$skal = New-Object -ComObject WScript.Shell
foreach ($fil in $genvagar) {
    New-Item -ItemType Directory -Force -Path (Split-Path $fil) | Out-Null
    $genvag = $skal.CreateShortcut($fil)
    $genvag.TargetPath = $dotnet.Source
    $genvag.Arguments = "`"$dll`" --repo `"$repo`""
    $genvag.WorkingDirectory = $programmapp
    $genvag.WindowStyle = 7   # starta minimerad
    $genvag.Description = 'Kursappen: din progression i C#-kursen'
    $genvag.Save()
}

Write-Host ""
Write-Host "Klart! $namn finns nu i Start-menyn och på skrivbordet." -ForegroundColor Green
Write-Host "Startar $namn ..."
Start-Process -FilePath $dotnet.Source -ArgumentList "`"$dll`"", '--repo', "`"$repo`"" -WorkingDirectory $programmapp -WindowStyle Minimized
