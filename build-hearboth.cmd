@echo off
rem Builds HearBoth.exe, the standalone "hear iPhone and PC at once" test, with the C# compiler that ships with Windows.
cd /d "%~dp0"
set F=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set W=%WINDIR%\System32\WinMetadata
"%F%\csc.exe" /nologo /nowarn:1701,1702 /target:exe /platform:x64 /optimize /out:HearBoth.exe ^
 /r:"%F%\System.Core.dll" /r:"%W%\Windows.Foundation.winmd" /r:"%W%\Windows.Devices.winmd" /r:"%W%\Windows.Media.winmd" ^
 /r:"%F%\System.Runtime.WindowsRuntime.dll" /r:"%F%\System.Runtime.dll" /r:"%F%\System.Runtime.InteropServices.WindowsRuntime.dll" ^
 tests\HearBoth.cs
exit /b %ERRORLEVEL%
