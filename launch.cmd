@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" goto missing
set "WPF=%FW%\WPF"
if not exist "%WPF%\WindowsBase.dll" set "WPF=%FW%"
set "EXE=%~dp0RocketSkillDesk_v1.4.2.exe"
if exist "%EXE%" goto run
echo Building Rocket Skill Desk v1.4.2, first launch only...
"%FW%\csc.exe" /nologo /noconfig /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:"%~dp0RocketSkillDesk.ico" /out:"%EXE%" /reference:"%FW%\System.dll" /reference:"%FW%\System.Core.dll" /reference:"%FW%\System.Drawing.dll" /reference:"%FW%\System.Windows.Forms.dll" /reference:"%FW%\System.Web.Extensions.dll" /reference:"%FW%\System.Xaml.dll" /reference:"%FW%\System.IO.Compression.dll" /reference:"%FW%\System.IO.Compression.FileSystem.dll" /reference:"%WPF%\WindowsBase.dll" /reference:"%WPF%\PresentationCore.dll" "%~dp0RocketSkillDesk.cs" "%~dp0UpdateChecker.cs" "%~dp0HolidayRibbon.cs" "%~dp0Vault.cs"
if errorlevel 1 goto failed
:run
start "" "%EXE%"
exit /b 0
:missing
echo .NET Framework compiler not found.
pause
exit /b 1
:failed
echo Build or test failed. Copy the compiler or test message.
pause
exit /b 1
