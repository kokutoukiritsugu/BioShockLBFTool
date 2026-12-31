@echo off
setlocal
cd /d "%~dp0"
gcc -std=c11 -Wall -Wextra -Wpedantic -O2 main.c lbf.c -lshell32 -o "..\lbf_tool.exe"
if errorlevel 1 (
    echo Build failed!
    exit /b 1
)
echo Built ..\lbf_tool.exe successfully.
