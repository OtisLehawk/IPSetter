@echo off
rem Builds bin\IPSetter.exe with the C# compiler that ships with Windows. No SDK needed.
rem APP_VERSION (such as v1.3.0) is set by the release build. Without it the app calls itself "dev".
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist bin mkdir bin
if not defined APP_VERSION set "APP_VERSION=0.0.0"
set "APP_VERSION=%APP_VERSION:v=%"
> bin\Version.cs echo [assembly: System.Reflection.AssemblyVersion("%APP_VERSION%")]
>> bin\Version.cs echo [assembly: System.Reflection.AssemblyFileVersion("%APP_VERSION%")]
>> bin\Version.cs echo [assembly: System.Reflection.AssemblyTitle("Lehawk's IPSetter")]
>> bin\Version.cs echo [assembly: System.Reflection.AssemblyProduct("IPSetter")]
"%CSC%" /nologo /target:winexe /optimize+ /warn:4 /out:bin\IPSetter.exe /win32icon:IPSetter.ico /win32manifest:app.manifest /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Xml.Linq.dll *.cs bin\Version.cs
if errorlevel 1 exit /b 1
echo Built %~dp0bin\IPSetter.exe
