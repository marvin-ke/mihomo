@echo off
setlocal
cd /d "%~dp0"

set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo [ERROR] .NET Framework csc.exe not found.
  exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /utf8output ^
  /win32icon:AppIcon.ico ^
  /out:MihomoPanel.exe ^
  /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Web.Extensions.dll ^
  MihomoPanel.cs

if errorlevel 1 (
  echo [ERROR] Build failed.
  exit /b 1
)

echo Built: MihomoPanel.exe
