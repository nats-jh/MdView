@echo off
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
"%FW%\csc.exe" /nologo /langversion:5 /codepage:65001 /target:exe /out:out\MdView.Integration.exe /main:MdView.Integration /resource:assets\app.ico,app.ico /resource:assets\document.css,document.css /resource:assets\document.js,document.js /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll src\*.cs tests\Integration.cs
if errorlevel 1 exit /b 1
out\MdView.Integration.exe %*
exit /b %errorlevel%
