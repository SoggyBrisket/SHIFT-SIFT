@echo off
rem Builds ShiftKey from the src folder with the C# compiler that comes with Windows, then starts it.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Windows' built-in C# compiler was not found, so ShiftKey cannot be built.
  pause
  exit /b 1
)
"%CSC%" /nologo /optimize /target:winexe /out:ShiftKey.new.exe /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 (
  echo.
  echo The build failed. Send the text above to Claude.
  pause
  exit /b 1
)
rem The move fails harmlessly while ShiftKey is already running.
move /y ShiftKey.new.exe ShiftKey.exe >nul 2>nul || del ShiftKey.new.exe
start "" "%~dp0ShiftKey.exe"
