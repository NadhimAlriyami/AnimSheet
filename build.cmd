@echo off
rem ============================================================
rem  AnimSheet - Designed by Nadhim Al.riyami
rem  Builds AnimSheet.exe with the C# compiler that ships inside
rem  Windows (.NET Framework 4.x). Nothing needs to be installed.
rem ============================================================
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" ( echo Could not find csc.exe in %FW% & pause & exit /b 1 )
taskkill /im AnimSheet.exe /f >nul 2>&1
"%FW%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /nowarn:0649,0169 ^
  /out:AnimSheet.exe /win32icon:src\app.ico /win32manifest:src\app.manifest ^
  /resource:src\theme.xaml,theme.xaml /resource:src\logo.png,logo.png /resource:src\mascot.png,mascot.png ^
  /lib:"%FW%\WPF" ^
  /r:System.dll /r:System.Core.dll /r:System.Xml.dll /r:System.Xaml.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll ^
  src\*.cs > build.log 2>&1
if errorlevel 1 ( echo BUILD FAILED - see build.log & type build.log & pause & exit /b 1 )
echo BUILD OK  -^>  %~dp0AnimSheet.exe
if /i not "%~1"=="nostart" start "" "AnimSheet.exe"
