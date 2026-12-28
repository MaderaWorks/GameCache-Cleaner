@echo off
rem Rebuilds GameCacheCleaner.exe with the compiler that is already part of Windows. Nothing to install.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:icon.ico /win32manifest:app.manifest /out:..\GameCacheCleaner.exe /r:System.Management.dll Engine.cs WindowsInfo.cs Program.cs
if errorlevel 1 (echo Build failed.) else (echo Built GameCacheCleaner.exe in the folder above.)
pause
