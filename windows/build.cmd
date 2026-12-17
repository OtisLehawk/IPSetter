@echo off
rem Builds bin\IPSetter.exe with the C# compiler that ships with Windows. No SDK needed.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist bin mkdir bin
"%CSC%" /nologo /target:winexe /optimize+ /warn:4 /out:bin\IPSetter.exe /win32icon:IPSetter.ico /win32manifest:app.manifest /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Xml.Linq.dll *.cs
if errorlevel 1 exit /b 1
echo Built %~dp0bin\IPSetter.exe
