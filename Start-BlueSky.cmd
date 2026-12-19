@echo off
setlocal
cd /d "%~dp0" || goto failed
echo KEEPER - HotelBlueSkyDev on this PC
echo Opening books is persistent. Only use builds that understand Pause after activation.
powershell.exe -NoProfile -Command "if ((Get-Process RazorPagesMovie -ErrorAction SilentlyContinue) -or (Get-NetTCPConnection -LocalPort 5299 -State Listen -ErrorAction SilentlyContinue)) {Write-Host 'Stop the running app first.'; exit 1}"
if errorlevel 1 goto failed
:build
set "DOTNET_ENVIRONMENT=Development"
set "ASPNETCORE_ENVIRONMENT=Development"
set "ConnectionStrings__RazorPagesMovieContext=Server=(localdb)\MSSQLLocalDB;Database=HotelBlueSkyDev;Integrated Security=True;TrustServerCertificate=True"
set "Finance__AllowOpening=false"
set "Finance__BlueSkyLocal=true"
set "Orchid__Shell=true"
set "Orchid__CalendarNavigation=true"
if not exist orchid\node_modules\.bin\esbuild.cmd call npm.cmd --prefix orchid ci
if errorlevel 1 goto failed
call npm.cmd --prefix orchid run build
if errorlevel 1 goto failed
dotnet build RazorPagesMovie\RazorPagesMovie.csproj || goto failed
echo Open http://localhost:5299/Finance when the app starts.
start "" /b powershell.exe -NoProfile -Command "for($i=0;$i -lt 90;$i++){Start-Sleep -Seconds 1;try{$r=Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:5299/Finance' -TimeoutSec 3;if($r.StatusCode -eq 200){Start-Process 'http://localhost:5299/Finance';break}}catch{}}"
dotnet run --project RazorPagesMovie\RazorPagesMovie.csproj --no-launch-profile --no-build --urls http://localhost:5299
if errorlevel 1 goto failed
exit /b 0
:failed
echo Launch stopped. Review the errors above.
pause
exit /b 1
