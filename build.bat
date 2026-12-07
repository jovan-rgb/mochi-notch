@echo off
pushd "%~dp0"
echo Mengompilasi MochiNotch.exe ...
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /utf8output /win32icon:mochi.ico /out:MochiNotch.exe /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll MochiNotch.cs
if %ERRORLEVEL% EQU 0 (
    echo Berhasil! MochiNotch.exe siap dijalankan.
) else (
    echo Gagal kompilasi.
    pause
)
popd
