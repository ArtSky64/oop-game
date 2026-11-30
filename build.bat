@echo off
chcp 65001 >nul
set CSC="C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist build mkdir build

echo [1/2] Compiling Object17.exe ...
%CSC% /nologo /target:winexe /optimize+ /unsafe /codepage:65001 /utf8output ^
  /out:build\Object17.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /recurse:src\*.cs

if errorlevel 1 (
  echo BUILD FAILED: Object17.exe
  exit /b 1
)

echo [2/2] Compiling Object17.Tests.exe ...
%CSC% /nologo /target:exe /codepage:65001 /utf8output ^
  /out:build\Object17.Tests.exe ^
  /r:System.dll /r:System.Core.dll ^
  src\Core\Math\*.cs ^
  src\Core\Interfaces\*.cs ^
  src\Core\Patterns\*.cs ^
  src\Core\Items\*.cs ^
  src\Core\World\*.cs ^
  src\Core\Entities\*.cs ^
  src\Core\Simulation\*.cs ^
  tests\TestRunner.cs

if errorlevel 1 (
  echo BUILD FAILED: Object17.Tests.exe
  exit /b 1
)

echo Build successful! Output in build\
