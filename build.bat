@echo off
pushd "%~dp0"
echo Mengompilasi MochiNotch.exe ...
set NETDIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
"%NETDIR%\csc.exe" /nologo /target:winexe /optimize+ /utf8output /win32icon:mochi.ico /out:MochiNotch.exe "/lib:%NETDIR%\WPF" /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll,WindowsBase.dll,UIAutomationClient.dll,UIAutomationTypes.dll MochiNotch.cs
set ERR=%ERRORLEVEL%
if %ERR% EQU 0 (
    echo Berhasil! MochiNotch.exe siap dijalankan.
) else (
    echo Gagal kompilasi.
    if not defined CI pause
)
popd
exit /b %ERR%
