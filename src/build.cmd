@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%FX%\csc.exe" /nologo /out:PackFonts.exe PackFonts.cs
if errorlevel 1 exit /b 1
if /I "%1"=="restore" (
  PackFonts.exe "%~2"
  if errorlevel 1 exit /b 1
  exit /b 0
)
if not exist "Glyph.ico" goto icons
if not exist "Talk-To.ico" goto icons
if not exist "Shell.ico" goto icons
if not exist "Tray.ico" goto icons
if /I not "%1"=="icons" goto pack
:icons
(
  "%FX%\csc.exe" /nologo /codepage:65001 /r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:System.Xaml.dll MakeIcon.cs
  if errorlevel 1 exit /b 1
  MakeIcon.exe
  if errorlevel 1 exit /b 1
)
:pack
PackFonts.exe
if errorlevel 1 exit /b 1
set "SRC=Picker.cs Reorder.cs Library.cs TrayMenu.cs WindowBridge.cs Ui.cs"
set "LICENSE=..\LICENSE"
if exist "LICENSE" set "LICENSE=LICENSE"
set "TYPE=winexe"
set "EXE=Talk-To.exe"
if /I "%1"=="test" (
  set "TYPE=exe"
  set "SRC=%SRC% Check.cs /main:TalkTo.Check"
  set "EXE=Check.exe"
)
"%FX%\csc.exe" /nologo /target:%TYPE% /out:"%EXE%" /platform:x64 /optimize+ /codepage:65001 /win32icon:Shell.ico /resource:"%LICENSE%",LICENSE /resource:Fonts.resources,%EXE:~0,-4%.g.resources /resource:Window.xaml.gz,Window.xaml.gz /resource:Talk-To.ico.gz,Talk-To.ico.gz /resource:Glyph.ico.gz,Glyph.ico.gz /resource:Tray.ico.gz,Tray.ico.gz /r:"%FX%\WPF\PresentationFramework.dll" /r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.dll /r:System.Runtime.Serialization.dll %SRC%
exit /b %errorlevel%
