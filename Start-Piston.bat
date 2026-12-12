@echo off
rem Double-click to start Piston: API + web app, then open the browser.
cd /d "%~dp0"
start "Piston API" cmd /k dotnet run --project src/Piston.Api --launch-profile http
start "Piston Web" cmd /k dotnet run --project src/Piston.Web --launch-profile http
timeout /t 25 /nobreak >nul
start http://localhost:5090
