@echo off
pushd "%~dp0"
set NETDIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319

echo [1/2] Mengompilasi MochiNotch.exe ...
"%NETDIR%\csc.exe" /nologo /target:winexe /optimize+ /utf8output /win32manifest:app.manifest /win32icon:mochi.ico /out:MochiNotch.exe "/lib:%NETDIR%\WPF" /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll,WindowsBase.dll,UIAutomationClient.dll,UIAutomationTypes.dll MochiNotch.cs
set ERR=%ERRORLEVEL%
if %ERR% NEQ 0 (
    echo Gagal kompilasi MochiNotch.exe.
    if not defined CI pause
    popd
    exit /b %ERR%
)

echo [2/2] Mengompilasi Installer MochiNotchSetup.exe ...
"%NETDIR%\csc.exe" /nologo /target:winexe /optimize+ /utf8output /win32manifest:app.manifest /win32icon:mochi.ico /resource:MochiNotch.exe,MochiNotch.exe /resource:mochi.ico,mochi.ico /out:MochiNotchSetup.exe /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll MochiNotchSetup.cs
set ERR=%ERRORLEVEL%
if %ERR% EQU 0 (
    echo Berhasil! MochiNotchSetup.exe dan MochiNotch.exe siap digunakan.
) else (
    echo Gagal kompilasi MochiNotchSetup.exe.
    if not defined CI pause
)
popd
exit /b %ERR%
