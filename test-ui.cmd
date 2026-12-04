@echo off
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "TEST_OUT=out"
if not "%MDVIEW_BUILD_DIR%"=="" set "TEST_OUT=%MDVIEW_BUILD_DIR%"
if not exist "%TEST_OUT%" mkdir "%TEST_OUT%"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
"%FW%\csc.exe" /nologo /langversion:5 /codepage:65001 /target:exe /out:"%TEST_OUT%\MdView.Integration.exe" /main:MdView.Integration /resource:assets\app.ico,app.ico /resource:assets\document.css,document.css /resource:assets\document.js,document.js /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll src\*.cs tests\Integration.cs
if errorlevel 1 exit /b 1
"%TEST_OUT%\MdView.Integration.exe" %*
exit /b %errorlevel%
