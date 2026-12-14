@echo off
rem LaserLayer build - uses only the C# compiler that ships with Windows (.NET Framework 4.x).
rem   build.bat          build bin\LaserLayer.exe and bin\LaserLayerTests.exe
rem   build.bat test     build, then run the self-tests (sample images in _exampleinputs, if present)
rem   build.bat shots    build, then run the self-tests and save UI screenshots to bin\shots
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Could not find csc.exe from .NET Framework 4. & exit /b 1
)
if not exist bin mkdir bin
set "REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.VisualBasic.dll /r:System.Xml.dll"
set "ICON="
if exist assets\LaserLayer.ico set "ICON=/win32icon:assets\LaserLayer.ico"

"%CSC%" /nologo /target:winexe /optimize+ /warn:4 %ICON% %REFS% /out:bin\LaserLayer.exe /recurse:src\*.cs
if errorlevel 1 ( echo BUILD FAILED: app & exit /b 1 )

"%CSC%" /nologo /target:exe /warn:4 %REFS% /main:LaserLayer.Tests.TestMain /out:bin\LaserLayerTests.exe /recurse:src\*.cs /recurse:tests\*.cs
if errorlevel 1 ( echo BUILD FAILED: tests & exit /b 1 )

echo Build OK: bin\LaserLayer.exe
if /i "%~1"=="test" bin\LaserLayerTests.exe _exampleinputs\original.jpg
if /i "%~1"=="shots" bin\LaserLayerTests.exe _exampleinputs\original.jpg --ui-shots
exit /b %errorlevel%
