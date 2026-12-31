@echo off
rem Builds SalatWidget.exe with the C# compiler that comes with Windows.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize /codepage:65001 /out:SalatWidget.exe /win32icon:app.ico /resource:app.ico,app.ico /resource:NotoKufiArabic-Regular.ttf,NotoKufiArabic-Regular.ttf /resource:NotoKufiArabic-Bold.ttf,NotoKufiArabic-Bold.ttf /resource:help-day-ar.png,help-day-ar.png /resource:help-day-en.png,help-day-en.png /resource:help-settings-ar.png,help-settings-ar.png /resource:help-settings-en.png,help-settings-en.png /resource:help-strip-ar.png,help-strip-ar.png /resource:help-strip-en.png,help-strip-en.png /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll App.cs Core.cs Web.cs Widget.cs Settings.cs Windows.cs Taskbar.cs
pause
