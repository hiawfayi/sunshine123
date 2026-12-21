@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" goto missing
set "WPF=%FW%\WPF"
if not exist "%WPF%\WindowsBase.dll" set "WPF=%FW%"
set "TESTDIR=%TEMP%\RocketDesk-security-%RANDOM%-%RANDOM%-%RANDOM%"
mkdir "%TESTDIR%" 2>nul
if errorlevel 1 goto failed
set "TESTEXE=%TESTDIR%\SecurityTests.exe"
"%FW%\csc.exe" /nologo /noconfig /target:exe /main:RocketSkillDesk.SecurityTests /platform:x64 /codepage:65001 /out:"%TESTEXE%" /reference:"%FW%\System.dll" /reference:"%FW%\System.Core.dll" /reference:"%FW%\System.Drawing.dll" /reference:"%FW%\System.Windows.Forms.dll" /reference:"%FW%\System.Web.Extensions.dll" /reference:"%FW%\System.Xaml.dll" /reference:"%FW%\System.IO.Compression.dll" /reference:"%FW%\System.IO.Compression.FileSystem.dll" /reference:"%WPF%\WindowsBase.dll" /reference:"%WPF%\PresentationCore.dll" "%~dp0RocketSkillDesk.cs" "%~dp0UpdateChecker.cs" "%~dp0HolidayRibbon.cs" "%~dp0Vault.cs" "%~dp0SecurityTests.cs"
if errorlevel 1 goto testfailed
"%TESTEXE%"
set "RESULT=%ERRORLEVEL%"
del "%TESTEXE%"
rd "%TESTDIR%"
if not "%RESULT%"=="0" goto failed
pause
exit /b 0
:missing
echo .NET Framework compiler not found.
pause
exit /b 1
:testfailed
if exist "%TESTEXE%" del "%TESTEXE%"
rd "%TESTDIR%"
:failed
echo Build or test failed. Copy the compiler or test message.
pause
exit /b 1
