@echo off
rem Builds MBHelper.
rem   build.cmd        -> bin-portable\MBHelper.exe  (DEFAULT: TRUE single-file portable EXE, WinUI 3 settings embedded)
rem   build.cmd slim   -> bin\                       (small: MBHelper.exe + settings\ folder, uses installed .NET 10)
setlocal
cd /d "%~dp0"
set OUT=bin-portable
set PORTABLE=1
if /i "%~1"=="slim" (
  set OUT=bin
  set PORTABLE=0
)

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo csc.exe not found: %CSC%
  exit /b 1
)
if not exist "%OUT%" mkdir "%OUT%"

set DOTNET_EXE=
for /f "delims=" %%i in ('where dotnet 2^>nul') do if not defined DOTNET_EXE set "DOTNET_EXE=%%i"
if not defined DOTNET_EXE goto try_local_dotnet
"%DOTNET_EXE%" --list-sdks 2>nul | findstr /r "." >nul
if errorlevel 1 set DOTNET_EXE=
if defined DOTNET_EXE goto dotnet_ready

:try_local_dotnet
if not exist "%USERPROFILE%\.dotnet\dotnet.exe" goto dotnet_ready
"%USERPROFILE%\.dotnet\dotnet.exe" --list-sdks 2>nul | findstr /r "." >nul
if errorlevel 1 goto dotnet_ready
set "DOTNET_EXE=%USERPROFILE%\.dotnet\dotnet.exe"
set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
set "PATH=%USERPROFILE%\.dotnet;%PATH%"

:dotnet_ready

if "%PORTABLE%"=="0" goto build_slim

:build_portable
if not defined DOTNET_EXE (
  echo .NET 10 SDK not found - building tray-only MBHelper.exe.
  "%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:%OUT%\MBHelper.exe /win32manifest:src\app.manifest /win32icon:src\MBHelper.ico ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll ^
    src\*.cs
  if errorlevel 1 exit /b 1
  echo Built %OUT%\MBHelper.exe - tray-only
  exit /b 0
)

set "STAGE=%TEMP%\MBHelperSettingsStage"
set "PAYLOAD=%TEMP%\MBHelperSettingsPayload.gz"
if exist "%STAGE%" rmdir /s /q "%STAGE%"
"%DOTNET_EXE%" publish settings\MBHelper.Settings.csproj -c Release -p:Portable=true -o "%STAGE%" -nologo -v:q
if errorlevel 1 exit /b 1

powershell -NoProfile -Command "$in=[System.IO.File]::OpenRead('%STAGE%\MBHelper.Settings.exe'); $out=[System.IO.File]::Create('%PAYLOAD%'); $gz=New-Object System.IO.Compression.GZipStream($out,[System.IO.Compression.CompressionLevel]::Optimal); $in.CopyTo($gz); $gz.Dispose(); $out.Dispose(); $in.Dispose();"
if errorlevel 1 exit /b 1

if exist "%OUT%\settings" rmdir /s /q "%OUT%\settings"
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:%OUT%\MBHelper.exe /win32manifest:src\app.manifest /win32icon:src\MBHelper.ico ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll ^
  /resource:"%PAYLOAD%",SettingsPayload.gz ^
  src\*.cs
if errorlevel 1 exit /b 1

del /q "%PAYLOAD%" >nul 2>&1
rmdir /s /q "%STAGE%" >nul 2>&1
echo Built single-file %OUT%\MBHelper.exe
exit /b 0

:build_slim
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:%OUT%\MBHelper.exe /win32manifest:src\app.manifest /win32icon:src\MBHelper.ico ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll ^
  src\*.cs
if errorlevel 1 exit /b 1
echo Built %OUT%\MBHelper.exe
if not defined DOTNET_EXE (
  echo .NET SDK not found - skipping the WinUI settings window.
  exit /b 0
)
"%DOTNET_EXE%" build settings\MBHelper.Settings.csproj -c Release -o %OUT%\settings -nologo -v:q
if errorlevel 1 exit /b 1
echo Built %OUT%\settings\MBHelper.Settings.exe
