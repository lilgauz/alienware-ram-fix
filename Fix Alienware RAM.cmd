@echo off
rem Builds fix.cs with the C# compiler that comes with Windows, then runs it.
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%~dp0fix.cs" (
  echo fix.cs is missing. If you opened this inside the ZIP, extract the whole ZIP first.
  pause
  exit /b 1
)
if not exist "%CSC%" (
  echo The .NET Framework compiler was not found at "%CSC%".
  pause
  exit /b 1
)
"%CSC%" /nologo /platform:x64 /out:"%~dp0alienware-ram-fix.exe" "%~dp0fix.cs"
if errorlevel 1 (
  pause
  exit /b 1
)
"%~dp0alienware-ram-fix.exe" %*
