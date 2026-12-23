@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4.8 x64 compiler not found.
  echo Windows 11 normally includes it. Please send a screenshot of this message.
  if not defined CI pause
  exit /b 1
)
echo Building GameSwitch from local source files...
"%CSC%" /nologo /target:winexe /platform:x64 /langversion:5 /optimize+ /codepage:65001 /out:GameSwitch.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /win32manifest:app.manifest /win32icon:GameSwitch.ico /resource:CHANGELOG.md,GameSwitch.Changelog /resource:ThirdParty\ViGEmClient.dll,GameSwitch.ViGEmClient /resource:ThirdParty\ViGEm-LICENSE.txt,GameSwitch.ViGEmLicense NativeHidInventory.cs IsolationSystem.cs Isolation.cs DevNext.cs DisplayModes.cs Dev5.cs Dev4.cs UiControls.cs Extras.cs Program.cs Native.cs Discovery.cs Controllers.cs SetupDialog.cs SelfTests.cs MainForm.cs Updates.cs VersionInfo.cs
if errorlevel 1 (
  echo Build failed. Please send a screenshot of the compiler output.
  if not defined CI pause
  exit /b 1
)
echo Build completed.
exit /b 0

