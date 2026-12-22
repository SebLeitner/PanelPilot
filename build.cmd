@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul || (
  echo Zum Bauen wird das .NET 10 SDK benoetigt.
  exit /b 1
)
dotnet run --project tests -c Release || exit /b 1
set "KEEP="
set "OUT=out\win-x64"
if exist "%OUT%\panels.json" (
  echo Die bestehende panels.json bleibt erhalten.
  set "KEEP=1"
)
dotnet publish src\PanelPilot.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o out\publish || exit /b 1
if not exist "%OUT%" mkdir "%OUT%" || exit /b 1
copy /y "out\publish\PanelPilot.exe" "%OUT%\" >nul || exit /b 1
if not defined KEEP copy /y panels.example.json "%OUT%\panels.json" >nul || exit /b 1
copy /y "README.md" "%OUT%\" >nul || exit /b 1
copy /y "SimBrief-einrichten.cmd" "%OUT%\" >nul || exit /b 1
copy /y "panels.simbrief.json" "%OUT%\" >nul || exit /b 1
copy /y "Navigraph-einrichten.cmd" "%OUT%\" >nul || exit /b 1
copy /y "Passwoerter-verwalten.cmd" "%OUT%\" >nul || exit /b 1
copy /y "panels.navigraph.json" "%OUT%\" >nul || exit /b 1
echo Fertig: %OUT%\PanelPilot.exe
