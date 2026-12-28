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
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%OUT%\Tasten" mkdir "%OUT%\Tasten" || exit /b 1
"%CSC%" /nologo /target:exe /out:"%OUT%\PanelPilotCtl.exe" remote\Control.cs || exit /b 1
"%CSC%" /nologo /target:winexe /out:"%OUT%\Tasten\01 Borduhr.exe" remote\Control.cs || exit /b 1
for %%N in ("02 SkyView" "03 CheckList" "04 OVH PNL" "05 MCDU" "06 ControlPilot" "07 GSX" "08 Navigraph") do (
  copy /y "%OUT%\Tasten\01 Borduhr.exe" "%OUT%\Tasten\%%~N.exe" >nul || exit /b 1
)
copy /y "Fernsteuerung.md" "%OUT%\" >nul || exit /b 1
echo Fertig: %OUT%\PanelPilot.exe
