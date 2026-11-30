@echo off
chcp 65001 >nul
call "%~dp0build.bat"
if errorlevel 1 exit /b 1
"%~dp0build\Object17.Tests.exe"
