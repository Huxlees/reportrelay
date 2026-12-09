@echo off
setlocal
cd /d "%~dp0"
set "ASPNETCORE_URLS=http://127.0.0.1:5077"
set "Relay__DataPath=%~dp0data"
set "Relay__Node=%~dp0node.exe"
set "Relay__OcrPath=%~dp0tools\recognize.mjs"
echo ReportRelay runs at http://127.0.0.1:5077
echo Keep this window open during use.
ReportRelay.exe
if errorlevel 1 pause
