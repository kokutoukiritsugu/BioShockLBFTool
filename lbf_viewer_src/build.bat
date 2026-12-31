@echo off
setlocal
cd /d "%~dp0"
set CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo .NET Framework 4.x csc.exe not found!
    exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /warn:4 /win32manifest:app.manifest /out:"..\lbf_viewer.exe" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll Program.cs MainForm.cs LbfArchive.cs JpnParser.cs CsvHelper.cs TagValidator.cs
if errorlevel 1 (
    echo Build failed!
    exit /b 1
)
echo Built ..\lbf_viewer.exe successfully.
