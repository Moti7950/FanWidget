@echo off
rem Builds FanWidget with the C# compiler that ships with Windows (.NET Framework 4.x).
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo .NET Framework 4.x compiler not found. & exit /b 1)
if not exist build mkdir build
"%CSC%" /nologo /codepage:65001 /r:System.Management.dll /main:T /out:build\tests.exe src\*.cs tests\*.cs || exit /b 1
build\tests.exe || exit /b 1
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /r:System.Management.dll /win32icon:installer\fan.ico /out:build\FanWidget.exe src\*.cs || exit /b 1
echo Built build\FanWidget.exe
where makensis >nul 2>&1 && makensis /V2 installer\setup.nsi
