@echo off
setlocal
cd /d "%~dp0" || goto failed
echo KEEPER - HotelBlueSkyDev on this PC
echo Opening books is persistent. Only use builds that understand Pause after activation.
powershell.exe -NoProfile -Command "if ((Get-Process RazorPagesMovie -ErrorAction SilentlyContinue) -or (Get-NetTCPConnection -LocalPort 5299,7218 -State Listen -ErrorAction SilentlyContinue)) {Write-Host 'Stop the running app first.'; exit 1}"
if errorlevel 1 goto failed
:build
set "DOTNET_ENVIRONMENT=Development"
set "ASPNETCORE_ENVIRONMENT=Development"
set "ConnectionStrings__RazorPagesMovieContext=Server=(localdb)\MSSQLLocalDB;Database=HotelBlueSkyDev;Integrated Security=True;TrustServerCertificate=True"
set "Finance__AllowOpening=false"
if not defined KEEPER_SIMULATOR_ALIAS set "Finance__BlueSkyLocal=true"
if defined KEEPER_SIMULATOR_ALIAS set "Finance__BlueSkyLocal=false"
if not defined Finance__NightAudit set "Finance__NightAudit=true"
set "EmailSettings__Enabled=false"
set "Direct__Dispatcher=false"
set "Direct__Simulator=true"
set "Direct__CustomerMail=true"
echo Local booking preview enabled. Requests and payments persist in HotelBlueSkyDev.
echo Customer booking emails follow this hotel's email settings.
echo After signing in, open https://localhost:7218/BookingRequests?customer=true
set "Orchid__Shell=true"
set "Orchid__CalendarNavigation=true"
if not exist orchid\node_modules\.bin\esbuild.cmd call npm.cmd --prefix orchid ci
if errorlevel 1 goto failed
call npm.cmd --prefix orchid run build
if errorlevel 1 goto failed
dotnet build RazorPagesMovie\RazorPagesMovie.csproj || goto failed
echo Open https://localhost:7218/Homepage when the app starts.
start "" /b powershell.exe -NoProfile -Command "for($i=0;$i -lt 90;$i++){Start-Sleep -Seconds 1;try{$r=Invoke-WebRequest -UseBasicParsing -Uri 'https://localhost:7218/Homepage' -TimeoutSec 3;if($r.StatusCode -eq 200){Start-Process 'https://localhost:7218/Homepage';break}}catch{}}"
dotnet run --project RazorPagesMovie\RazorPagesMovie.csproj --no-launch-profile --no-build --urls "https://localhost:7218;http://localhost:5299"
if errorlevel 1 goto failed
exit /b 0
:failed
echo Launch stopped. Review the errors above.
pause
exit /b 1
