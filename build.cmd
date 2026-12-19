@echo off
setlocal
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /out:Jump.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll Jump.cs Vision.cs Landing.cs
exit /b %errorlevel%
