@echo off
setlocal
cd /d "%~dp0"
set "testexe=%TEMP%\JumpChecks-%RANDOM%.exe"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /out:"%testexe%" /r:System.Drawing.dll Tests.cs Vision.cs Landing.cs
if errorlevel 1 exit /b 1
"%testexe%" %*
exit /b %errorlevel%
