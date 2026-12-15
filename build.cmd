@echo off
setlocal EnableExtensions
pushd "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Missing .NET Framework x64 compiler. Use the included GitHub Actions workflow.
  goto :failed
)
if not exist "bin\Local" mkdir "bin\Local"
if not exist "bin\Local" goto :failed
set "COMMON=/nologo /noconfig /codepage:65001 /optimize+ /platform:x64 /reference:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Xml.dll,Accessibility.dll"
echo Building BrightnessTray...
"%CSC%" %COMMON% /target:winexe /out:bin\Local\BrightnessTray.exe /reference:System.Management.dll /win32icon:assets\App.ico /win32manifest:app.manifest /resource:assets\White.ico,Sun.White.ico /resource:assets\Black.ico,Sun.Black.ico src\*.cs
if errorlevel 1 goto :failed
"%CSC%" %COMMON% /target:exe /out:bin\Local\BrightnessTray.Tests.exe /reference:bin\Local\BrightnessTray.exe tests\Tests.cs
if errorlevel 1 goto :failed
"bin\Local\BrightnessTray.Tests.exe"
if errorlevel 1 goto :failed
echo Ready: bin\Local\BrightnessTray.exe
if /i not "%~1"=="--no-pause" pause
popd
exit /b 0
:failed
echo Build or tests failed. Check the messages above.
if /i not "%~1"=="--no-pause" pause
popd
exit /b 1
