@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
 echo csc.exe not found
 exit /b 1
)
set "OUT_DIR=out"
if not "%~2"=="" set "OUT_DIR=%~2"
if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"
powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-icon.ps1
if errorlevel 1 exit /b 1
"%FW%\csc.exe" /nologo /langversion:5 /codepage:65001 /target:winexe /optimize+ /platform:anycpu /out:"%OUT_DIR%\MdView.exe" /win32manifest:src\app.manifest /win32icon:assets\app.ico /resource:assets\app.ico,app.ico /resource:assets\document.css,document.css /resource:assets\document.js,document.js /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll src\*.cs
if errorlevel 1 exit /b 1
if /i "%~1"=="test" (
 "%FW%\csc.exe" /nologo /langversion:5 /codepage:65001 /target:exe /out:"%OUT_DIR%\MdView.Tests.exe" /main:MdView.Tests /resource:assets\app.ico,app.ico /resource:assets\document.css,document.css /resource:assets\document.js,document.js /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll src\*.cs tests\Tests.cs
 if errorlevel 1 exit /b 1
 "%OUT_DIR%\MdView.Tests.exe" "%OUT_DIR%\MdView.exe"
 if errorlevel 1 exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package.ps1 "%OUT_DIR%"
if errorlevel 1 exit /b 1
for %%f in ("%OUT_DIR%\MdView.exe") do echo 성공: %%f (%%~zf 바이트)
exit /b 0
