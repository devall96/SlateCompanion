@echo off
setlocal
cd /d "%~dp0"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "AVALONIA_TELEMETRY_OPTOUT=1"
where dotnet >nul 2>nul
if errorlevel 1 goto missing
set "SDK_OK="
for /f "tokens=1" %%V in ('dotnet --list-sdks ^| findstr /b "10."') do set "SDK_OK=1"
if not defined SDK_OK goto missing
set "OUT=%CD%\dist\zh-win-x64"
echo Building the unofficial Chinese source edition for Windows x64...
echo This downloads the project dependencies from NuGet if needed.
dotnet publish "src\SlateCompanion\SlateCompanion.csproj" -c Release -r win-x64 --self-contained true -p:DebugType=none -o "%OUT%" -nologo
if errorlevel 1 goto failed
if not exist "%OUT%\SlateCompanion.exe" goto failed
if not exist "%OUT%\Data\ui-zh-CN.json" goto failed
echo.
echo Build completed: "%OUT%\SlateCompanion.exe"
echo Keep the entire folder together. The original installation has not been changed.
start "" "%OUT%"
pause
exit /b 0
:missing
echo .NET 10 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/10.0
echo Or run: winget install --id Microsoft.DotNet.SDK.10 --exact
pause
exit /b 1
:failed
echo Build failed. Please copy the error messages above.
pause
exit /b 1
