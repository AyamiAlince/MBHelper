@echo off
rem Builds MBHelper.
rem   build.cmd            -> bin\           small: the window uses the installed .NET 10 and Windows App Runtime 2.6
rem   build.cmd portable   -> bin-portable\  two exe files, nothing to install (.NET 10 + Windows App SDK packed into the window exe)
rem
rem   MBHelper.exe (tray core) is built with csc.exe that ships with Windows (.NET Framework 4.8).
rem   settings\MBHelper.Settings.exe (WinUI 3 window) needs the .NET 10 SDK: winget install Microsoft.DotNet.SDK.10
setlocal
cd /d "%~dp0"
set OUT=bin
set PORTABLE=0
if /i "%~1"=="portable" (
  set OUT=bin-portable
  set PORTABLE=1
)

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo csc.exe not found: %CSC%
  exit /b 1
)
if not exist %OUT% mkdir %OUT%
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:%OUT%\MBHelper.exe /win32manifest:src\app.manifest /win32icon:src\MBHelper.ico ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll ^
  src\*.cs
if errorlevel 1 exit /b 1
echo Built %OUT%\MBHelper.exe

set DOTNET_EXE=
for /f "delims=" %%i in ('where dotnet 2^>nul') do if not defined DOTNET_EXE set "DOTNET_EXE=%%i"
if defined DOTNET_EXE (
  "%DOTNET_EXE%" --list-sdks 2>nul | findstr /r "." >nul
  if errorlevel 1 set DOTNET_EXE=
)
if not defined DOTNET_EXE if exist "%USERPROFILE%\.dotnet\dotnet.exe" (
  "%USERPROFILE%\.dotnet\dotnet.exe" --list-sdks 2>nul | findstr /r "." >nul
  if not errorlevel 1 (
    set "DOTNET_EXE=%USERPROFILE%\.dotnet\dotnet.exe"
    set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
    set "PATH=%USERPROFILE%\.dotnet;%PATH%"
  )
)
if not defined DOTNET_EXE (
  echo .NET SDK not found - skipping the WinUI settings window. The tray menu still works.
  exit /b 0
)
if "%PORTABLE%"=="1" (
  "%DOTNET_EXE%" publish settings\MBHelper.Settings.csproj -c Release -p:Portable=true -o %OUT%\settings -nologo -v:q
) else (
  "%DOTNET_EXE%" build settings\MBHelper.Settings.csproj -c Release -o %OUT%\settings -nologo -v:q
)
if errorlevel 1 exit /b 1
echo Built %OUT%\settings\MBHelper.Settings.exe
