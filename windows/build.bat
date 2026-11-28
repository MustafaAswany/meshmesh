@echo off
rem Builds Meshmesh.exe from Meshmesh.cs with the C# compiler that ships with Windows.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /win32icon:icon.ico /out:Meshmesh.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll Meshmesh.cs
if errorlevel 1 (echo Build failed. & pause) else (echo Done: Meshmesh.exe)
