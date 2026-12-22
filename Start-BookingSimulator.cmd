@echo off
setlocal
cd /d "%~dp0" || exit /b 1
echo KEEPER - LOCAL TEST ONLY. Confirmed stays and payments persist in HotelBlueSkyDev.
echo Stop the existing Blue Sky app first. Customer booking email follows the hotel Email settings switch.
powershell.exe -NoProfile -Command "if ((Get-Process RazorPagesMovie -ErrorAction SilentlyContinue) -or (Get-NetTCPConnection -LocalPort 7218 -State Listen -ErrorAction SilentlyContinue)) {exit 1}"
if errorlevel 1 exit /b 1
set "DOTNET_ENVIRONMENT=Development"
set "ASPNETCORE_ENVIRONMENT=Development"
set "ConnectionStrings__RazorPagesMovieContext=Server=(localdb)\MSSQLLocalDB;Database=HotelBlueSkyDev;Integrated Security=True;TrustServerCertificate=True"
set "EmailSettings__Enabled=false"
set "Direct__Dispatcher=false"
set "Direct__Simulator=true"
set "Direct__CustomerMail=true"
set "Finance__NightAudit=false"
set "Finance__AllowOpening=false"
set "Finance__BlueSkyLocal=false"
set "Orchid__Shell=true"
set "Orchid__CalendarNavigation=true"
if not exist orchid\node_modules\.bin\esbuild.cmd call npm.cmd --prefix orchid ci
if errorlevel 1 exit /b 1
call npm.cmd --prefix orchid run build
if errorlevel 1 exit /b 1
echo Sign in then open https://localhost:7218/BookingRequests?simulator=true
dotnet run --project RazorPagesMovie\RazorPagesMovie.csproj --no-launch-profile --urls https://localhost:7218
exit /b %errorlevel%
