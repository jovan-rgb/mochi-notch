using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MochiNotch - Cute Windows Notch")]
[assembly: AssemblyDescription("Cute Dynamic Island, Kawaii Pet, Synced Lyrics, File Shelf & OTA Widget for Windows")]
[assembly: AssemblyProduct("MochiNotch")]
[assembly: AssemblyVersion("1.12.19.0")]

namespace MochiNotch
{
    internal static class NativeMethods
    {
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const int WS_CAPTION = 0x00C00000;
        public const int DWMWA_CLOAKED = 14;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public const int ULW_ALPHA = 0x00000002;
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;

        public const byte VK_VOLUME_MUTE = 0xAD;
        public const byte VK_VOLUME_DOWN = 0xAE;
        public const byte VK_VOLUME_UP = 0xAF;
        public const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        public const byte VK_MEDIA_PREV_TRACK = 0xB1;
        public const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int cx;
            public int cy;
            public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
            public ulong ToUInt64()
            {
                return ((ulong)dwHighDateTime << 32) | dwLowDateTime;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey,
            ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool DeleteObject(IntPtr hObject);

        // ---- Reusable 32bpp DIBSection for UpdateLayeredWindow (v1.12.14 RAM fix) ----
        // Previously PushBitmapToLayeredWindow called bmp.GetHbitmap() + CreateCompatibleDC()
        // on EVERY 16ms frame, copying the whole 508x264 ARGB surface (~0.5MB) through the GDI
        // heap 60x/sec. That churn fragmented the native heap and inflated the working set.
        // Now one compatible DC + one top-down DIBSection are created once and reused; each
        // frame only blits surfaceBmp into it (Clear + DrawImage) before UpdateLayeredWindow.
        public const int BI_RGB = 0;
        public const uint DIB_RGB_COLORS = 0;

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader; // no color table needed for 32bpp BI_RGB
        }

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr CreateDIBSection(
            IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage,
            out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(
            out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS sps);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        public const int WM_DROPFILES = 0x0233;
        public const int WM_COPYDATA = 0x004A;
        public const int WM_COPYGLOBALDATA = 0x0049;
        public const int WM_POWERBROADCAST = 0x0218;
        public const int PBT_APMPOWERSTATUSCHANGE = 0x000A;
        public const int WM_CLOSE = 0x0010;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_CLOSE = 0xF060;
        public const int WM_DEVICECHANGE = 0x0219;
        public const uint MSGFLT_ALLOW = 1;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr changeFilterStruct);

        [DllImport("shell32.dll")]
        public static extern void DragAcceptFiles(IntPtr hWnd, bool fAccept);

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        public static extern uint DragQueryFile(IntPtr hDrop, uint iFile, StringBuilder lpszFile, int cch);

        [DllImport("shell32.dll")]
        public static extern void DragFinish(IntPtr hDrop);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        // ---- Native Windows GPU Monitoring (PDH WDDM 2.0+ Universal NVIDIA/AMD/Intel + Optional NVML Temp) ----
        public const uint PDH_FMT_DOUBLE = 0x00000200;
        public const uint PDH_MORE_DATA = 0x800007D2;

        [StructLayout(LayoutKind.Sequential)]
        public struct PDH_FMT_COUNTERVALUE_DOUBLE
        {
            public uint CStatus;
            public double doubleValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PDH_FMT_COUNTERVALUE_ITEM_W
        {
            public IntPtr szName;
            public PDH_FMT_COUNTERVALUE_DOUBLE FmtValue;
        }

        [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        public static extern uint PdhOpenQueryW(string szDataSource, IntPtr dwUserData, out IntPtr phQuery);

        [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        public static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll", ExactSpelling = true)]
        public static extern uint PdhCollectQueryData(IntPtr hQuery);

        [DllImport("pdh.dll", ExactSpelling = true)]
        public static extern uint PdhGetFormattedCounterArrayW(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, out uint lpdwItemCount, IntPtr ItemBuffer);

        [DllImport("pdh.dll", ExactSpelling = true)]
        public static extern uint PdhCloseQuery(IntPtr hQuery);

        [StructLayout(LayoutKind.Sequential)]
        public struct NVML_UTILIZATION
        {
            public uint gpu;
            public uint memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct NVML_MEMORY
        {
            public ulong total;
            public ulong free;
            public ulong used;
        }

        [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2", ExactSpelling = true)]
        public static extern int NvmlInit();

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2", ExactSpelling = true)]
        public static extern int NvmlDeviceGetHandleByIndex(uint index, out IntPtr device);

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates", ExactSpelling = true)]
        public static extern int NvmlDeviceGetUtilizationRates(IntPtr device, out NVML_UTILIZATION utilization);

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature", ExactSpelling = true)]
        public static extern int NvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo", ExactSpelling = true)]
        public static extern int NvmlDeviceGetMemoryInfo(IntPtr device, out NVML_MEMORY memory);

        // ---- Native Windows Wi-Fi (wlanapi.dll) & Bluetooth Classic/BLE (bthprops.cpl + setupapi.dll) ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WLAN_INTERFACE_INFO
        {
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strInterfaceDescription;
            public int isState; // 1 = wlan_interface_state_connected
        }

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        public static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        public static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        public static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        public static extern uint WlanQueryInterface(IntPtr hClientHandle, ref Guid pInterfaceGuid, int OpCode, IntPtr pReserved, out uint pdwDataSize, out IntPtr ppData, IntPtr pWlanOpcodeValueType);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        public static extern void WlanFreeMemory(IntPtr pMemory);

        [StructLayout(LayoutKind.Sequential)]
        public struct BLUETOOTH_FIND_RADIO_PARAMS
        {
            public uint dwSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            public uint dwSize;
            public int fReturnAuthenticated;
            public int fReturnRemembered;
            public int fReturnUnknown;
            public int fReturnConnected;
            public int fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEMTIME_BT
        {
            public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct BLUETOOTH_DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            public int fConnected;
            public int fRemembered;
            public int fAuthenticated;
            public SYSTEMTIME_BT stLastSeen;
            public SYSTEMTIME_BT stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
            public string szName;
        }

        [DllImport("bthprops.cpl", ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS pbtfrp, out IntPtr phRadio);

        [DllImport("bthprops.cpl", ExactSpelling = true, SetLastError = true)]
        public static extern bool BluetoothFindRadioClose(IntPtr hFind);

        [DllImport("bthprops.cpl", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("bthprops.cpl", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("bthprops.cpl", ExactSpelling = true, SetLastError = true)]
        public static extern bool BluetoothFindDeviceClose(IntPtr hFind);

        public const uint DIGCF_PRESENT = 0x00000002;
        public const uint DIGCF_DEVICEINTERFACE = 0x00000010;
        public const uint SPDRP_FRIENDLYNAME = 0x0000000C;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevsW(ref Guid ClassGuid, string Enumerator, IntPtr hwndParent, uint Flags);

        [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInfo(IntPtr DeviceInfoSet, uint MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, uint Property, out uint PropertyRegDataType, StringBuilder PropertyBuffer, uint PropertyBufferSize, out uint RequiredSize);

        [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        // ---- Windows Core Audio Peak Meter (real-time system playback detection, zero external DLLs) ----
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        public class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);

            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);

            [PreserveSig]
            int RegisterEndpointNotificationCallback(IntPtr pClient);

            [PreserveSig]
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

            [PreserveSig]
            int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);

            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);

            [PreserveSig]
            int GetState(out int pdwState);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioMeterInformation
        {
            [PreserveSig]
            int GetPeakValue(out float pfPeak);

            [PreserveSig]
            int GetMeteringChannelCount(out int pnChannelCount);

            [PreserveSig]
            int GetChannelsPeakValues(int u32ChannelCount, [Out, MarshalAs(UnmanagedType.LPArray)] float[] afPeakValues);

            [PreserveSig]
            int QueryHardwareSupport(out int pdwHardwareSupportMask);
        }

        // ---- Reliable global media keys (Spotify, YouTube/Chrome/Edge, VLC, etc.) ----
        public const uint INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const int WM_APPCOMMAND = 0x0319;
        public const int APPCOMMAND_MEDIA_NEXTTRACK = 11;
        public const int APPCOMMAND_MEDIA_PREVIOUSTRACK = 12;
        public const int APPCOMMAND_MEDIA_PLAY_PAUSE = 14;
        public const int APPCOMMAND_VOLUME_DOWN = 9;
        public const int APPCOMMAND_VOLUME_UP = 10;

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        public static void TapKey(byte vk)
        {
            TapKey(vk, IntPtr.Zero);
        }

        public static void TapKey(byte vk, IntPtr ownerHwnd)
        {
            ushort scan = (ushort)MapVirtualKey(vk, 0);
            INPUT[] inputs = new INPUT[2];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].U.ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = KEYEVENTF_EXTENDEDKEY, time = 0, dwExtraInfo = IntPtr.Zero };
            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].U.ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, time = 0, dwExtraInfo = IntPtr.Zero };

            uint sent = SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
            if (sent == 2) return;

            // Fallback: WM_APPCOMMAND bubbles via DefWindowProc to the shell hook,
            // which routes it to the active media session (Spotify / browser / etc.)
            int cmd = 0;
            switch (vk)
            {
                case VK_MEDIA_NEXT_TRACK: cmd = APPCOMMAND_MEDIA_NEXTTRACK; break;
                case VK_MEDIA_PREV_TRACK: cmd = APPCOMMAND_MEDIA_PREVIOUSTRACK; break;
                case VK_MEDIA_PLAY_PAUSE: cmd = APPCOMMAND_MEDIA_PLAY_PAUSE; break;
                case VK_VOLUME_DOWN: cmd = APPCOMMAND_VOLUME_DOWN; break;
                case VK_VOLUME_UP: cmd = APPCOMMAND_VOLUME_UP; break;
            }
            if (cmd != 0 && ownerHwnd != IntPtr.Zero)
            {
                SendMessage(ownerHwnd, WM_APPCOMMAND, ownerHwnd, (IntPtr)(cmd << 16));
            }
            else
            {
                keybd_event(vk, (byte)scan, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
                keybd_event(vk, (byte)scan, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
        }
    }

    internal sealed class NotchTheme
    {
        public string Name;
        public Color BgTop;
        public Color BgBottom;
        public Color BorderGlow;
        public Color Accent;
        public Color AccentSoft;
        public Color TextPrimary;
        public Color TextSecondary;
        public Color CardBg;
        public Color CardHover;
    }

    internal sealed class FloatingParticle
    {
        public float X;
        public float Y;
        public float VX;
        public float VY;
        public float Life;
        public float MaxLife;
        public string Symbol;
        public Color Color;
        public float Size;
    }

    internal sealed class HitZone
    {
        public string Id;
        public RectangleF Rect;
        public HitZone(string id, RectangleF rect)
        {
            Id = id;
            Rect = rect;
        }
    }

    internal enum HardwareEventKind
    {
        None = 0,
        ChargerPlugged = 1,
        ChargerUnplugged = 2,
        WifiConnected = 3,
        WifiDisconnected = 4,
        BluetoothConnected = 5,
        BluetoothDisconnected = 6,
        CalendarReminder = 7,
        WeatherAlert = 8,
        BatteryLow = 9
    }

    internal sealed class CalendarActivity
    {
        public string Id;
        public string DateIso;      // "yyyy-MM-dd"
        public string TimeText;     // "" or "HH:mm"
        public string Title;
        public bool IsDone;
        public string NotifiedDay;  // "yyyy-MM-dd"
        public string NotifiedTime; // "yyyy-MM-dd HH:mm"
    }

    internal sealed class PendingHwEvent
    {
        public HardwareEventKind Kind;
        public string Detail;
    }

    internal sealed class DroppedFileItem : IDisposable
    {
        public string FilePath;
        public string DisplayName;
        public string SizeText;
        public bool IsDirectory;
        public Bitmap CachedIcon;

        public void Dispose()
        {
            if (CachedIcon != null)
            {
                CachedIcon.Dispose();
                CachedIcon = null;
            }
        }
    }

    internal sealed class LyricEntry
    {
        public double TimeSec;
        public string Text;
    }

    internal sealed class CachedLyricsData
    {
        public bool Found;
        public bool IsSynced;
        public bool IsInstrumental;
        public string SourceName = "";
        public List<LyricEntry> Lines = new List<LyricEntry>();
        public List<LyricEntry> RomaLines = new List<LyricEntry>();
    }

    internal static class Loc
    {
        public static readonly string[] LangCodes = { "ID", "EN", "JA", "KO" };
        public static readonly string[] LangNames =
        {
            "Bahasa Indonesia (ID)",
            "English (EN)",
            "日本語 (JA)",
            "한국어 (KO)"
        };

        public static string Pick(int lang, string id, string en, string ja, string ko)
        {
            switch (lang)
            {
                case 1: return en;
                case 2: return ja;
                case 3: return ko;
                default: return id;
            }
        }
    }

    public sealed class MochiNotchForm : Form
    {
        // UI Scale
        private readonly float S;
        private readonly int canvasW;
        private readonly int canvasH;
        private Bitmap surfaceBmp;

        // v1.12.14 RAM fix: reusable layered-window DC/DIBSection (see PushBitmapToLayeredWindow).
        private IntPtr layeredMemDc = IntPtr.Zero;
        private IntPtr layeredBitmap = IntPtr.Zero;
        private IntPtr layeredOldBitmap = IntPtr.Zero;
        private Graphics layeredGraphics = null;

        // v1.12.14 RAM fix: adaptive rasterisation counters (logic still ticks at 60Hz,
        // only the expensive GDI+ redraw + UpdateLayeredWindow push is skipped while idle).
        private int frameTickCount = 0;
        private bool hasRenderedFrame = false;
        private Point lastRenderedMousePt = new Point(int.MinValue, int.MinValue);

        // v1.12.14 RAM fix: compact clock strings only change once a minute; cache them
        // (and the per-language CultureInfo) instead of allocating/formatting every frame.
        private static readonly CultureInfo[] compactCultures = new CultureInfo[]
        {
            CultureInfo.GetCultureInfo("id-ID"),
            CultureInfo.GetCultureInfo("en-US"),
            CultureInfo.GetCultureInfo("ja-JP"),
            CultureInfo.GetCultureInfo("ko-KR")
        };
        private long cachedCompactClockKey = -1;
        private string cachedCompactTimeText = "";
        private string cachedCompactDateText = "";

        // v1.12.14 RAM fix: shared StringFormats. Drawing code previously allocated a new
        // StringFormat in ~26 draw sites per frame and (leak) never disposed most of them,
        // leaving GDI+ handles to the finalizer. These 6 configs cover every draw site;
        // DrawString never mutates the format, and all drawing happens on the UI thread.
        private static readonly StringFormat fmtCenterCenterEllipsisNoWrap = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private static readonly StringFormat fmtNearTopEllipsisNoWrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private static readonly StringFormat fmtNearCenterEllipsis = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        private static readonly StringFormat fmtNearCenterEllipsisNoWrap = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private static readonly StringFormat fmtCenterCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        private static readonly StringFormat fmtNearCenter = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };

        // Cached dashboard fonts (v1.12.4 smoothness fix): created ONCE instead of allocating/disposing
        // HFONTs every rendered frame (header + speech + 6 tabs). Per-frame font churn during tab
        // transitions (old+new content drawn together) caused visible hitching on weaker machines.
        private Font fontPetName;
        private Font fontPetLevel;
        private Font fontSpeech;
        private Font fontTabBar;

        // v1.12.14 RAM fix: UiFont() cache (family|size|style -> shared Font). UI-thread
        // only (all draw/dialog calls happen there), so no locking needed. Bounded: once the
        // cap is hit, further sizes (e.g. continuous random particle sizes) fall back to a
        // plain new Font that the caller's `using` disposes as before.
        private readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>(StringComparer.Ordinal);
        private const int FontCacheMaxEntries = 192;

        private void ClearFontCache()
        {
            foreach (Font f in fontCache.Values)
                f.Dispose();
            fontCache.Clear();
        }

        // Japanese UI font (v1.12.9): "Segoe UI" has no kanji glyphs, so Windows substituted
        // inconsistent fallback fonts for Japanese text. In Japanese mode use Meiryo
        // (clear at small sizes), falling back to Yu Gothic UI / MS PGothic / Segoe UI if unavailable.
        private static string japaneseFontFamilyCache = null;
        private static bool japaneseFontResolved = false;

        private static string ResolveJapaneseFontFamily()
        {
            if (japaneseFontResolved) return japaneseFontFamilyCache;
            japaneseFontResolved = true;
            japaneseFontFamilyCache = "Segoe UI";
            try
            {
                string[] preferred = new string[] { "Meiryo", "Yu Gothic UI", "MS PGothic", "MS Gothic" };
                foreach (FontFamily ff in FontFamily.Families)
                {
                    foreach (string pref in preferred)
                    {
                        if (string.Equals(ff.Name, pref, StringComparison.OrdinalIgnoreCase))
                        {
                            japaneseFontFamilyCache = ff.Name;
                            return japaneseFontFamilyCache;
                        }
                    }
                }
            }
            catch
            {
            }
            return japaneseFontFamilyCache;
        }

        private Font UiFont(float size)
        {
            return UiFont(size, FontStyle.Regular);
        }

        private Font UiFont(float size, FontStyle style)
        {
            string family = (langIndex == 2) ? ResolveJapaneseFontFamily() : "Segoe UI";

            // v1.12.14 RAM fix: reuse a shared Font per (family, size, style) instead of
            // `new Font(...)` + Dispose on every frame. Callers must NOT dispose the returned
            // font (draw sites declare it in a bare block; see UiFontOwned for owned fonts).
            // System.Drawing.Font is sealed, so sharing is done by caching instances directly.
            string key = family + "|" + size.ToString("R", CultureInfo.InvariantCulture) + "|" + ((int)style).ToString(CultureInfo.InvariantCulture);
            Font cached;
            if (fontCache.TryGetValue(key, out cached))
                return cached;
            if (fontCache.Count >= FontCacheMaxEntries)
                return new Font(family, size, style, GraphicsUnit.Point);
            cached = new Font(family, size, style, GraphicsUnit.Point);
            fontCache[key] = cached;
            return cached;
        }

        // Owned (non-cached) font for WinForms controls: the caller/control owns disposal,
        // so these must never be the shared cache instances returned by UiFont().
        private Font UiFontOwned(float size)
        {
            return UiFontOwned(size, FontStyle.Regular);
        }

        private Font UiFontOwned(float size, FontStyle style)
        {
            string family = (langIndex == 2) ? ResolveJapaneseFontFamily() : "Segoe UI";
            return new Font(family, size, style, GraphicsUnit.Point);
        }

        // Positioning
        private int screenIndex = 0;
        private int horizontalOffset = 0;
        private bool isDraggingNotch = false;
        private int dragStartMouseX = 0;
        private int dragStartOffset = 0;

        // Notch spring state
        private bool isExpanded = false;
        private bool isHovering = false;
        private bool isPinned = false;
        private bool isHiddenToTray = false;
        private volatile bool allowFormClose = false; // only tray Exit / OTA relaunch may truly close the form (Alt+F4 must not)
        private float curW, curH;
        private float velW, velH;
        private float expandBlend = 0f;
        private bool isSurfaceCleared = false;

        // Browser Tab Auto-Hide state
        // Modes: 0 = Auto (Touch or >=5 tabs), 1 = >=3 tabs, 2 = >=5 tabs, 3 = >=8 tabs, 4 = Touch Notch Only, -1 = Off
        private volatile int browserHideMode = 0;
        private volatile bool autoHideOnFullscreen = true; // v1.12.11: ON by default — fullscreen video/games tuck the notch away
        private volatile bool detectedBrowserAutoHide = false;
        private volatile bool detectedFullscreenHide = false; // true while the current tuck is caused by a true-fullscreen window
        private volatile int detectedBrowserTabCount = 0;
        private volatile int monTopScreen = 0;
        private Rectangle currentMonBounds = Rectangle.Empty;
        private volatile int notchScreenCenterX = 0;
        private volatile int notchCompactLeft = 0;
        private volatile int notchCompactRight = 0;
        private volatile IntPtr cachedSelfHwnd = IntPtr.Zero;
        private volatile bool scannerStopping = false;
        private bool wasBrowserTucked = false;
        private bool isBrowserPeekAwake = false;
        private float topPeekHoverTimer = 0f;
        private Thread browserScannerThread;

        private static readonly HashSet<string> KnownBrowserProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "brave", "firefox", "opera", "opera_gx", "vivaldi", "arc", "zen",
            "floorp", "waterfox", "librewolf", "thorium", "chromium", "whale", "yandex",
            "maxthon", "iridium", "centbrowser", "slimjet", "palemoon", "seamonkey",
            "duckduckgo", "sidekick", "epic", "dragon", "iron", "comet", "supermium",
            "mercury", "mullvadbrowser", "tor"
        };

        // Mascots & Themes
        private int mascotIndex = 0; // 0: Cat, 1: Bunny, 2: Bear, 3: Frog
        private readonly string[] mascotNames = { "Mochi Cat", "Sakura Bunny", "Boba Bear", "Matcha Frog" };
        private int themeIndex = 0;
        private readonly NotchTheme[] themes;

        // Tabs: 0 = Musik & Mood, 1 = Lirik Sinkron, 2 = Drop File Sementara, 3 = Fokus Timer, 4 = Kalender & Agenda, 5 = Sistem PC
        private const int TabMusic = 0;
        private const int TabLyrics = 1;
        private const int TabFiles = 2;
        private const int TabFocus = 3;
        private const int TabCalendar = 4;
        private const int TabSystem = 5;
        private int activeTab = TabMusic;

        // Dynamic Island-style tab transition (v1.12.1): sliding pill indicator,
        // outgoing/incoming content crossfade + directional slide morph (smooth glide, NO bounce/overshoot since v1.12.1)
        private int displayedTab = TabMusic;
        private int outgoingTab = -1;
        private float tabTransitionT = 1f; // 0..1 progress of the incoming tab morph (1 = idle)
        private float tabTransitionDir = 1f; // +1 moving right (next tabs), -1 moving left
        private float tabPillX = -1f; // animated pill indicator X (exponentially glides to the selected tab, no overshoot)
        private float tabPillVelX = 0f; // per-frame pill movement (drives the subtle liquid stretch in draw)
        private float tabPillW = 0f;
        private float tabPillVelW = 0f;
        private const float TabTransitionDurationSec = 0.42f; // v1.12.3: slightly longer for a gentler morph

        // Calendar & Daily Activity + Date Notification
        private readonly List<CalendarActivity> calendarActivities = new List<CalendarActivity>();
        private DateTime calDisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        private DateTime calSelectedDate = DateTime.Today;
        private int calListScroll = 0;
        private bool isShowingCalendarDialog = false;
        private DateTime lastCalendarCheckUtc = DateTime.MinValue;
        private string lastCheckedCalendarDay = "";

        // Temporary File Drop Shelf ("Kantong File Sementara") + Live Incoming Drop Preview
        private readonly List<DroppedFileItem> droppedFiles = new List<DroppedFileItem>();
        private readonly List<DroppedFileItem> incomingPreviewItems = new List<DroppedFileItem>();
        private int incomingTotalCount = 0;
        private string incomingTotalSizeText = "";
        private int shelfScrollRow = 0;
        private bool isDragOverShelf = false;
        private bool isPerformingFileDragOut = false;
        private bool isShowingFileDialog = false;
        private string pendingDragZoneId = null;
        private Point pendingDragStartPt = Point.Empty;

        // Global file/folder drag proximity detector (wakes & expands notch when dragging files/folders toward notch area)
        private bool wasGlobalLeftMouseDown = false;
        private bool mouseDownInsideNotch = false;
        private bool globalDragStartedInsideNotch = false;
        private Point globalMouseDownScreenPt = Point.Empty;
        private float externalDragWakeHoldTimer = 0f;
        private bool autoExpandedByDragApproach = false;
        private bool prePreviewQueriedThisDrag = false;

        // Multi-language (0 = ID, 1 = EN, 2 = JA, 3 = KO) & Windows Startup Auto-Run
        private int langIndex = 0;
        private const string SettingsRegKey = @"Software\MochiNotch";
        private const string WindowsRunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string WindowsRunValueName = "MochiNotch";
        private bool autoRunAtStartup = true;

        // GitHub Releases OTA Auto-Updater
        public const string AppVersionString = "1.12.19";
        private const string GitHubLatestApiUrl = "https://api.github.com/repos/jovan-rgb/mochi-notch/releases/latest";
        private const string GitHubFallbackExeUrl = "https://github.com/jovan-rgb/mochi-notch/releases/latest/download/MochiNotch.exe";
        private const string GitHubFallbackSetupUrl = "https://github.com/jovan-rgb/mochi-notch/releases/latest/download/MochiNotchSetup.exe";
        private volatile bool otaUpdateAvailable = false;
        private volatile string otaLatestVersion = "";
        private volatile string otaDownloadExeUrl = "";
        private volatile string otaDownloadSetupUrl = "";
        private volatile bool otaIsChecking = false;
        private volatile bool otaIsDownloading = false;
        private volatile int otaDownloadPercent = 0;
        private volatile bool otaCheckedOnce = false;
        private volatile string pendingUiSpeechFromBg = null;
        private volatile bool pendingRebuildMenuFromBg = false;

        // Live weather (v1.12.12): IP-based location + Open-Meteo (no API key), refreshed every 30 min.
        // Alerts fire once per day per kind (rain approaching / overcast) via pendingWeatherAlertDetail.
        private volatile bool weatherReady = false;
        private volatile bool weatherIsFetching = false;
        private volatile float weatherTempC = 0f;
        private volatile int weatherCode = -1;
        private volatile int weatherCloudCover = -1;
        private volatile int weatherRainProbNext3h = -1;
        private volatile bool weatherIsDay = true;
        private volatile string weatherCity = "";
        private volatile string weatherRegion = ""; // prefecture/state/province from IP geolocation (v1.12.13)
        private volatile string weatherCountry = "";
        private volatile string pendingWeatherAlertDetail = null;
        private double weatherLat = 0.0;
        private double weatherLon = 0.0;
        private bool weatherHasLocation = false;
        private string lastWeatherRainAlertDay = "";
        private string lastWeatherCloudAlertDay = "";
        private Thread weatherThread;
        private readonly bool launchedAfterOta;
        private Thread otaCheckerThread;

        // Live Now-Playing Media Detection (SMTC WinRT + Windows Core Audio Peak Meter + Win32 Window Title Fallback)
        private volatile string nowPlayingTitle = "";
        private volatile string nowPlayingArtist = "";
        private volatile bool nowPlayingActive = false;
        private volatile bool audioMeterAvailable = false;
        private volatile bool systemAudioPeakActive = false;
        private volatile float liveAudioPeak = 0f;
        private string lastAnnouncedTrack = "";
        private Thread mediaScannerThread;
        private object smtcSessionManager = null;
        private Type smtcManagerType = null;
        private Type winRtAsyncInfoType = null;
        private bool smtcInitTried = false;

        // Time-Synced Lyrics Engine (LRCLIB + SMTC Timeline + Mini Notch Karaoke)
        private readonly object timelineLock = new object();
        private bool smtcHasTimeline = false;
        private double smtcDurationSec = 0.0;
        private double smtcAnchorPosSec = 0.0;
        private DateTime smtcAnchorUtc = DateTime.UtcNow;
        private bool smtcIsPlayingState = false;
        private double lastRawSmtcPosSec = -1.0;
        private double fallbackTrackPosSec = 0.0;
        private DateTime fallbackLastUtc = DateTime.UtcNow;
        private string timelineTrackKey = "";
        private double lyricOffsetSec = 0.0;

        private readonly object lyricsLock = new object();
        private readonly Dictionary<string, CachedLyricsData> lyricsCache = new Dictionary<string, CachedLyricsData>(StringComparer.OrdinalIgnoreCase);
        private List<LyricEntry> activeLyricsList = new List<LyricEntry>();
        private List<LyricEntry> activeRomaLyricsList = new List<LyricEntry>();
        private string lyricsCurrentKey = "";
        private volatile string lyricsSourceName = "";
        private volatile bool lyricsIsFetching = false;
        private volatile bool lyricsIsSynced = false;
        private volatile bool lyricsIsInstrumental = false;
        private volatile bool lyricsNotFound = false;
        private int lyricsRequestGen = 0;
        private int currentLyricIndex = -1;
        private string prevLyricText = "";
        private string currentLyricText = "";
        private string currentOrigSubText = "";
        private string nextLyricText = "";
        private float lyricSlideAnim = 1f;
        private float lyricMarqueeTimer = 0f;
        private double liveDisplayPosSec = 0.0;
        private double liveDisplayDurSec = 0.0;
        private bool showCompactLyrics = true;
        private bool preferRomanizedLyrics = false;

        // Cute Pet animation states
        private float animTime = 0f;
        private float blinkTimer = 3.2f;
        private float blinkProgress = 0f; // >0 while blinking
        private float happyTimer = 0f;    // >0 when petted/fed
        private float snackAnimTimer = 0f;
        private int snackType = 0;        // 0: Strawberry, 1: Dango
        private float petSquash = 0f;     // spring bounce
        private float petSquashVel = 0f;
        private float idleSeconds = 0f;
        private int affectionPoints = 15; // 0..100
        private int affectionLevel = 1;
        private string speechText = "Halo! Klik aku buat buka notch yaa~ ♥";
        private float speechPop = 1f;
        private readonly Random rng = new Random();
        private readonly List<FloatingParticle> particles = new List<FloatingParticle>();

        // Music Visualizer state (strictly follows actual audio playback; calm mode optionally mutes animation)
        private bool visualizerCalmMode = false;
        private float smoothAudioLevel = 0f;
        private float vinylAngle = 0f;

        // Pomodoro Timer
        private bool pomoRunning = false;
        private int pomoTotalSec = 25 * 60;
        private int pomoRemainSec = 25 * 60;
        private string pomoLabel = "Fokus";
        private DateTime lastPomoTick = DateTime.UtcNow;

        // System Stats (CPU, GPU, RAM, Battery)
        private float cpuPercent = 12f;
        private volatile float gpuPercent = 0f;
        private volatile float gpuVramUsedGb = 0f;
        private volatile float gpuVramTotalGb = 0f;
        private volatile int gpuTempCelsius = 0;
        private Thread gpuMonitorThread;
        private float ramPercent = 45f;
        private float ramUsedGb = 7.2f;
        private float ramTotalGb = 16.0f;
        private int batteryPercent = 100;
        private bool batteryCharging = true;
        private bool hasBattery = false;
        private bool lowBatt20Notified = false; // v1.12.17: see EvaluateLowBatteryAlert()
        private bool lowBatt10Notified = false;
        private volatile string pendingLowBatteryDetail = null; // background -> UI thread balloon tip
        private int lastKnownAcLineStatus = -1;
        private ulong prevIdle = 0, prevKernel = 0, prevUser = 0;
        private DateTime lastStatsSample = DateTime.MinValue;

        // Hardware Status Event Toast Animation (Charging Plug/Unplug, Wi-Fi Connect/Disconnect, Bluetooth Connect/Disconnect)
        private readonly object hwEventQueueLock = new object();
        private readonly Queue<PendingHwEvent> pendingHwEvents = new Queue<PendingHwEvent>();
        private HardwareEventKind activeHwEventKind = HardwareEventKind.None;
        private string activeHwEventTitle = "";
        private string activeHwEventSub = "";
        private string activeHwEventBadge = "";
        private Color activeHwEventColor = Color.FromArgb(82, 238, 154);
        private float hwEventTimer = 0f;
        private float hwEventElapsed = 0f;
        private const float HwEventDurationSec = 3.6f;
        private volatile bool deviceChangeHint = false;
        private Thread connectivityWatcherThread;

        // Hit testing inside expanded/compact UI
        private readonly List<HitZone> hitZones = new List<HitZone>();
        private string hoveredZoneId = null;
        private PointF localMouse = PointF.Empty;

        // Timers & Tray
        private readonly System.Windows.Forms.Timer frameTimer;
        private readonly NotifyIcon trayIcon;
        private ContextMenuStrip contextMenu;
        private Icon appIcon;

        private bool IsAudioCurrentlyPlaying()
        {
            if (audioMeterAvailable)
                return systemAudioPeakActive;
            return nowPlayingActive;
        }

        private string GetRandomCuteQuote()
        {
            string[] idQ =
            {
                "Semangat kerjanya hari ini yaa! (^ω^) ♥",
                "Jangan lupa minum air putih dulu~ ♪",
                "Istirahatin mata sebentar yuk! (^o^)",
                "Kamu hebat banget hari ini! ♥",
                "Elus kepala aku kalau lagi pusing~ (>ω<)",
                "Tarik napas pelan... hembuskan~ ♪",
                "Mau kasih aku stroberi atau mochi? ♥",
                "Pelan-pelan aja, pasti beres kok! ♫"
            };
            string[] enQ =
            {
                "You're doing amazing today! (^ω^) ♥",
                "Don't forget to drink some water~ ♪",
                "Rest your eyes for a moment! (^o^)",
                "So proud of your hard work today! ♥",
                "Pet my head whenever you feel stressed~ (>ω<)",
                "Take a deep breath... and relax~ ♪",
                "Got a strawberry or mochi snack for me? ♥",
                "One step at a time, you've got this! ♫"
            };
            string[] jaQ =
            {
                "今日もお仕事がんばってね！ (^ω^) ♥",
                "お水を飲むのも忘れないでね~ ♪",
                "少し目を休めてリラックスしよう！ (^o^)",
                "今日もとってもえらいね！ ♥",
                "疲れたら頭をなでてね~ (>ω<)",
                "深呼吸して…ゆっくりいこう~ ♪",
                "いちごかお餅のおやつちょうだい？ ♥",
                "焦らずマイペースで大丈夫だよ！ ♫"
            };
            string[] koQ =
            {
                "오늘도 화이팅이에요! (^ω^) ♥",
                "물 한 잔 마시는 거 잊지 마세요~ ♪",
                "잠깐 눈도 쉬어 주세요! (^o^)",
                "오늘 정말 멋지게 잘하고 있어요! ♥",
                "힘들 땐 내 머리를 쓰다듬어 주세요~ (>ω<)",
                "깊게 숨을 들이쉬고... 후~ ♪",
                "딸기나 모찌 간식 줄래요? ♥",
                "천천히 하나씩 하면 다 잘 될 거예요! ♫"
            };
            string[] pool = (langIndex == 1) ? enQ : (langIndex == 2) ? jaQ : (langIndex == 3) ? koQ : idQ;
            return pool[rng.Next(pool.Length)];
        }

        public MochiNotchForm() : this(false)
        {
        }

        public MochiNotchForm(bool otaJustUpdated)
        {
            launchedAfterOta = otaJustUpdated;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                S = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            canvasW = PxI(508);
            canvasH = PxI(264);
            surfaceBmp = new Bitmap(canvasW, canvasH, PixelFormat.Format32bppArgb);
            // Cached dashboard fonts are created after LoadUserSettings() below, so Japanese
            // mode (langIndex == 2 from the registry) resolves to Meiryo correctly.

            themes = new NotchTheme[]
            {
                new NotchTheme
                {
                    Name = "Sakura Midnight",
                    BgTop = Color.FromArgb(250, 17, 14, 24),
                    BgBottom = Color.FromArgb(250, 29, 22, 40),
                    BorderGlow = Color.FromArgb(175, 255, 143, 188),
                    Accent = Color.FromArgb(255, 135, 183),
                    AccentSoft = Color.FromArgb(65, 255, 135, 183),
                    TextPrimary = Color.FromArgb(255, 246, 250),
                    TextSecondary = Color.FromArgb(195, 175, 192),
                    CardBg = Color.FromArgb(130, 255, 255, 255), // used with low alpha helper
                    CardHover = Color.FromArgb(58, 255, 155, 198)
                },
                new NotchTheme
                {
                    Name = "Matcha Forest",
                    BgTop = Color.FromArgb(250, 15, 22, 18),
                    BgBottom = Color.FromArgb(250, 24, 36, 29),
                    BorderGlow = Color.FromArgb(175, 140, 228, 170),
                    Accent = Color.FromArgb(134, 226, 165),
                    AccentSoft = Color.FromArgb(65, 134, 226, 165),
                    TextPrimary = Color.FromArgb(244, 255, 248),
                    TextSecondary = Color.FromArgb(170, 200, 180),
                    CardBg = Color.FromArgb(28, 255, 255, 255),
                    CardHover = Color.FromArgb(55, 134, 226, 165)
                },
                new NotchTheme
                {
                    Name = "Sky Cinnamoroll",
                    BgTop = Color.FromArgb(250, 14, 20, 32),
                    BgBottom = Color.FromArgb(250, 23, 34, 52),
                    BorderGlow = Color.FromArgb(180, 137, 207, 245),
                    Accent = Color.FromArgb(132, 206, 252),
                    AccentSoft = Color.FromArgb(65, 132, 206, 252),
                    TextPrimary = Color.FromArgb(245, 251, 255),
                    TextSecondary = Color.FromArgb(172, 196, 218),
                    CardBg = Color.FromArgb(28, 255, 255, 255),
                    CardHover = Color.FromArgb(55, 132, 206, 252)
                },
                new NotchTheme
                {
                    Name = "Strawberry Milk",
                    BgTop = Color.FromArgb(250, 255, 240, 246),
                    BgBottom = Color.FromArgb(250, 255, 226, 238),
                    BorderGlow = Color.FromArgb(210, 255, 138, 178),
                    Accent = Color.FromArgb(238, 92, 145),
                    AccentSoft = Color.FromArgb(55, 238, 92, 145),
                    TextPrimary = Color.FromArgb(78, 38, 56),
                    TextSecondary = Color.FromArgb(148, 92, 116),
                    CardBg = Color.FromArgb(145, 255, 255, 255),
                    CardHover = Color.FromArgb(65, 255, 130, 175)
                }
            };
            themes[0].CardBg = Color.FromArgb(26, 255, 240, 248);

            curW = Px(240);
            curH = Px(50); // v1.12.6: compact notch is taller to fit the date line under the clock

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            AllowDrop = true;
            StartPosition = FormStartPosition.Manual;
            Text = "MochiNotch";

            LoadUserSettings();
            fontPetName = UiFont(9.5f, FontStyle.Bold);
            fontPetLevel = UiFont(8.0f, FontStyle.Bold);
            fontSpeech = UiFont(8.3f, FontStyle.Regular);
            fontTabBar = UiFont(7.3f, FontStyle.Bold);
            SyncWindowsStartupRegistration();
            LoadCalendarActivities();
            LoadCustomIcon();
            PositionOnScreen();

            trayIcon = new NotifyIcon();
            trayIcon.Icon = appIcon ?? SystemIcons.Application;
            trayIcon.Visible = true;
            RebuildContextMenu();
            trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (isHiddenToTray)
                    {
                        isHiddenToTray = false;
                        Show();
                    }
                    isExpanded = !isExpanded;
                    TriggerPetBounce(0.28f);
                }
            };

            SampleSystemStats();
            if (launchedAfterOta)
            {
                happyTimer = 2.4f;
                isExpanded = true;
                SetSpeech(L(
                    "Yeay! Berhasil update OTA ke v" + AppVersionString + "~ (^ω^) ♥♥",
                    "Yay! Successfully updated via OTA to v" + AppVersionString + "~ (^ω^) ♥♥",
                    "やったー！ v" + AppVersionString + " へOTAアップデート完了~ (^ω^) ♥♥",
                    "야호! v" + AppVersionString + " OTA 업데이트 완료~ (^ω^) ♥♥"));
                SpawnHearts(12);
            }
            else
            {
                UpdateTimeGreeting();
            }
            StartBrowserTabScanner();
            StartMediaSessionScanner();
            StartGpuMonitorThread();
            StartConnectivityWatcherThread();
            StartOtaBackgroundChecker();
            StartWeatherBackgroundThread();

            frameTimer = new System.Windows.Forms.Timer();
            frameTimer.Interval = 16; // ~60 FPS smooth spring & eye tracking
            frameTimer.Tick += OnFrameTick;
            frameTimer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED |
                              NativeMethods.WS_EX_TOPMOST |
                              NativeMethods.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                // Allow WM_DROPFILES across UIPI even if user manually runs MochiNotch as Administrator!
                NativeMethods.DragAcceptFiles(Handle, true);
                NativeMethods.ChangeWindowMessageFilterEx(Handle, NativeMethods.WM_DROPFILES, NativeMethods.MSGFLT_ALLOW, IntPtr.Zero);
                NativeMethods.ChangeWindowMessageFilterEx(Handle, NativeMethods.WM_COPYDATA, NativeMethods.MSGFLT_ALLOW, IntPtr.Zero);
                NativeMethods.ChangeWindowMessageFilterEx(Handle, NativeMethods.WM_COPYGLOBALDATA, NativeMethods.MSGFLT_ALLOW, IntPtr.Zero);
            }
            catch
            {
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Alt+F4 must never close the notch (users hit Alt+F4 to close OTHER apps, e.g. before shutdown).
            // If expanded, Alt+F4 just collapses it like clicking outside; if compact, it is ignored entirely.
            if (keyData == (Keys.Alt | Keys.F4))
            {
                if (isExpanded)
                {
                    isExpanded = false;
                    isPinned = false;
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            // Swallow system close requests (Alt+F4 sends WM_CLOSE / SC_CLOSE to the active window).
            // Only the tray Exit menu and OTA relaunch set allowFormClose and may truly close the form.
            if (!allowFormClose && (m.Msg == NativeMethods.WM_CLOSE ||
                (m.Msg == NativeMethods.WM_SYSCOMMAND && (m.WParam.ToInt32() & 0xFFF0) == NativeMethods.SC_CLOSE)))
            {
                if (isExpanded)
                {
                    isExpanded = false;
                    isPinned = false;
                }
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == NativeMethods.WM_DROPFILES)
            {
                HandleWmDropFiles(m.WParam);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == NativeMethods.WM_POWERBROADCAST)
            {
                CheckPowerPlugTransition();
            }
            else if (m.Msg == NativeMethods.WM_DEVICECHANGE)
            {
                deviceChangeHint = true;
            }
            base.WndProc(ref m);
        }

        private void HandleWmDropFiles(IntPtr hDrop)
        {
            if (hDrop == IntPtr.Zero) return;
            try
            {
                uint count = NativeMethods.DragQueryFile(hDrop, 0xFFFFFFFF, null, 0);
                if (count > 0)
                {
                    List<string> paths = new List<string>((int)count);
                    StringBuilder sb = new StringBuilder(1024);
                    for (uint i = 0; i < count; i++)
                    {
                        sb.Length = 0;
                        if (NativeMethods.DragQueryFile(hDrop, i, sb, sb.Capacity) > 0)
                        {
                            paths.Add(sb.ToString());
                        }
                    }
                    if (paths.Count > 0)
                    {
                        isDragOverShelf = false;
                        autoExpandedByDragApproach = false;
                        ClearIncomingDropPreview();
                        AcceptDroppedPaths(paths.ToArray());
                    }
                }
            }
            catch
            {
            }
            finally
            {
                try { NativeMethods.DragFinish(hDrop); } catch { }
            }
        }

        private float Px(float v) { return v * S; }
        private int PxI(float v) { return (int)Math.Round(v * S); }

        private void LoadCustomIcon()
        {
            try
            {
                appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                appIcon = SystemIcons.Application;
            }
            if (appIcon != null)
            {
                Icon = appIcon;
            }
        }

        private void PositionOnScreen()
        {
            Screen[] screens = Screen.AllScreens;
            if (screenIndex < 0 || screenIndex >= screens.Length) screenIndex = 0;
            Rectangle bounds = screens[screenIndex].Bounds;
            int targetLeft = bounds.Left + (bounds.Width - canvasW) / 2 + horizontalOffset;
            int minLeft = bounds.Left - canvasW / 4;
            int maxLeft = bounds.Right - (canvasW * 3) / 4;
            if (targetLeft < minLeft) targetLeft = minLeft;
            if (targetLeft > maxLeft) targetLeft = maxLeft;

            Bounds = new Rectangle(targetLeft, bounds.Top, canvasW, canvasH);
            currentMonBounds = bounds;
            monTopScreen = bounds.Top;
            notchScreenCenterX = targetLeft + canvasW / 2;
            notchCompactLeft = notchScreenCenterX - PxI(124);
            notchCompactRight = notchScreenCenterX + PxI(124);
        }

        private string L(string id, string en, string ja, string ko)
        {
            return Loc.Pick(langIndex, id, en, ja, ko);
        }

        private void LoadUserSettings()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsRegKey, false))
                {
                    if (key != null)
                    {
                        object langVal = key.GetValue("Language");
                        if (langVal != null)
                            langIndex = Math.Max(0, Math.Min(3, Convert.ToInt32(langVal)));

                        object themeVal = key.GetValue("Theme");
                        if (themeVal != null)
                            themeIndex = Math.Max(0, Math.Min(themes.Length - 1, Convert.ToInt32(themeVal)));

                        object mascotVal = key.GetValue("Mascot");
                        if (mascotVal != null)
                            mascotIndex = Math.Max(0, Math.Min(3, Convert.ToInt32(mascotVal)));

                        object hideVal = key.GetValue("AutoHideMode");
                        if (hideVal != null)
                            browserHideMode = Math.Max(-1, Math.Min(4, Convert.ToInt32(hideVal)));

                        // v1.12.11 one-time migration: the legacy key is 0 for nearly every existing
                        // user (it was the old default and got saved automatically), so only the new
                        // V2 key counts as a deliberate choice. Absent V2 -> default ON (fullscreen tuck).
                        object fsHideV2Val = key.GetValue("AutoHideFullscreenV2");
                        if (fsHideV2Val != null)
                            autoHideOnFullscreen = (Convert.ToInt32(fsHideV2Val) != 0);
                        else
                            autoHideOnFullscreen = true;

                        object miniLyrVal = key.GetValue("ShowCompactLyrics");
                        if (miniLyrVal != null)
                            showCompactLyrics = (Convert.ToInt32(miniLyrVal) != 0);

                        object romaVal = key.GetValue("PreferRomanizedLyrics");
                        if (romaVal != null)
                            preferRomanizedLyrics = (Convert.ToInt32(romaVal) != 0);

                        object offVal = key.GetValue("HorizontalOffset");
                        if (offVal != null)
                            horizontalOffset = Convert.ToInt32(offVal);

                        object scrVal = key.GetValue("ScreenIndex");
                        if (scrVal != null)
                            screenIndex = Math.Max(0, Convert.ToInt32(scrVal));

                        object lvlVal = key.GetValue("AffectionLevel");
                        if (lvlVal != null)
                            affectionLevel = Math.Max(1, Math.Min(99, Convert.ToInt32(lvlVal)));

                        object ptsVal = key.GetValue("AffectionPoints");
                        if (ptsVal != null)
                            affectionPoints = Math.Max(0, Math.Min(99, Convert.ToInt32(ptsVal)));

                        object autoStartVal = key.GetValue("AutoStartEnabled");
                        if (autoStartVal != null)
                            autoRunAtStartup = (Convert.ToInt32(autoStartVal) != 0);
                        return;
                    }
                }
            }
            catch
            {
            }

            // First-run smart language detection (defaults to ID for ID/MS or UTC+7/+8/+9 Asia-Indonesia, JA for ja, KO for ko)
            try
            {
                string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                string reg = RegionInfo.CurrentRegion.TwoLetterISORegionName.ToUpperInvariant();
                if (iso == "ja" || reg == "JP") langIndex = 2;
                else if (iso == "ko" || reg == "KR") langIndex = 3;
                else if (iso == "id" || iso == "ms" || reg == "ID") langIndex = 0;
                else langIndex = 0;
            }
            catch
            {
                langIndex = 0;
            }
        }

        private void SaveUserSettings()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsRegKey))
                {
                    if (key != null)
                    {
                        key.SetValue("Language", langIndex, RegistryValueKind.DWord);
                        key.SetValue("Theme", themeIndex, RegistryValueKind.DWord);
                        key.SetValue("Mascot", mascotIndex, RegistryValueKind.DWord);
                        key.SetValue("AutoHideMode", browserHideMode, RegistryValueKind.DWord);
                        key.SetValue("AutoHideFullscreen", autoHideOnFullscreen ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("AutoHideFullscreenV2", autoHideOnFullscreen ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("ShowCompactLyrics", showCompactLyrics ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("PreferRomanizedLyrics", preferRomanizedLyrics ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("HorizontalOffset", horizontalOffset, RegistryValueKind.DWord);
                        key.SetValue("ScreenIndex", screenIndex, RegistryValueKind.DWord);
                        key.SetValue("AffectionLevel", affectionLevel, RegistryValueKind.DWord);
                        key.SetValue("AffectionPoints", affectionPoints, RegistryValueKind.DWord);
                        key.SetValue("AutoStartEnabled", autoRunAtStartup ? 1 : 0, RegistryValueKind.DWord);
                    }
                }
            }
            catch
            {
            }
        }

        private void SyncWindowsStartupRegistration()
        {
            try
            {
                if (autoRunAtStartup)
                {
                    string exePath = Path.GetFullPath(Application.ExecutablePath);
                    string tempDir = Path.GetFullPath(Path.GetTempPath());
                    if (!exePath.StartsWith(tempDir, StringComparison.OrdinalIgnoreCase))
                    {
                        using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(WindowsRunRegKey))
                        {
                            if (runKey != null)
                                runKey.SetValue(WindowsRunValueName, "\"" + exePath + "\"", RegistryValueKind.String);
                        }
                    }
                }
                else
                {
                    using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(WindowsRunRegKey, true))
                    {
                        if (runKey != null)
                            runKey.DeleteValue(WindowsRunValueName, false);
                    }
                }
            }
            catch
            {
            }
        }

        private void SetWindowsStartupEnabled(bool enabled)
        {
            autoRunAtStartup = enabled;
            SyncWindowsStartupRegistration();
            SaveUserSettings();
        }

        private void SwitchLanguage(int newLang)
        {
            langIndex = ((newLang % 4) + 4) % 4;
            SaveUserSettings();
            RebuildContextMenu();
            SpawnSparkles(6);
            TriggerPetBounce(0.28f);
            SetSpeech(L(
                "Bahasa diganti ke Bahasa Indonesia~ (^ω^) ♥",
                "Language switched to English~ (^ω^) ♥",
                "日本語に切り替えたよ~ (^ω^) ♥",
                "한국어로 변경했어요~ (^ω^) ♥"));
        }

        private void RebuildContextMenu()
        {
            ContextMenuStrip oldMenu = contextMenu;
            contextMenu = BuildContextMenu();
            if (trayIcon != null)
            {
                trayIcon.ContextMenuStrip = contextMenu;
                trayIcon.Text = L(
                    "MochiNotch - Notch Lucu Windows",
                    "MochiNotch - Cute Windows Notch",
                    "MochiNotch - かわいいWindowsノッチ",
                    "MochiNotch - 귀여운 Windows 노치");
            }
            if (oldMenu != null)
            {
                oldMenu.Dispose();
            }
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem itemToggle = new ToolStripMenuItem(L(
                "♥ Buka / Kecilkan Notch",
                "♥ Open / Collapse Notch",
                "♥ ノッチを開く / 閉じる",
                "♥ 노치 열기 / 접기"));
            itemToggle.Click += (s, e) =>
            {
                isHiddenToTray = false;
                Show();
                isExpanded = !isExpanded;
                TriggerPetBounce(0.28f);
            };
            menu.Items.Add(itemToggle);

            ToolStripMenuItem itemPin = new ToolStripMenuItem(L(
                "• Selalu Buka (Pin)",
                "• Keep Expanded (Pin)",
                "• 常に開く (ピン留め)",
                "• 항상 열기 (고정)"));
            itemPin.Checked = isPinned;
            itemPin.Click += (s, e) =>
            {
                isPinned = !isPinned;
                itemPin.Checked = isPinned;
                if (isPinned) isExpanded = true;
            };
            menu.Items.Add(itemPin);

            ToolStripMenuItem itemAutoRun = new ToolStripMenuItem(L(
                "• Jalankan Otomatis Saat Windows Menyala",
                "• Run Automatically at Windows Startup",
                "• Windows起動時に自動実行",
                "• Windows 시작 시 자동 실행"));
            itemAutoRun.Checked = autoRunAtStartup;
            itemAutoRun.Click += (s, e) =>
            {
                SetWindowsStartupEnabled(!autoRunAtStartup);
                itemAutoRun.Checked = autoRunAtStartup;
                SpawnSparkles(4);
                TriggerPetBounce(0.22f);
                SetSpeech(autoRunAtStartup
                    ? L("Siap! MochiNotch akan jalan otomatis saat Windows nyala~ (^ω^) ♥",
                        "Got it! MochiNotch will auto-start with Windows~ (^ω^) ♥",
                        "了解！Windows起動時に自動で起動するよ~ (^ω^) ♥",
                        "알겠어요! Windows 시작 시 자동으로 실행될게요~ (^ω^) ♥")
                    : L("Oke~ auto-run saat Windows nyala dimatikan ya (•ω•)",
                        "Okay~ Windows startup auto-run turned off (•ω•)",
                        "了解〜Windowsの自動起動をオフにしたよ (•ω•)",
                        "알겠어요~ Windows 자동 실행을 껐어요 (•ω•)"));
            };
            menu.Items.Add(itemAutoRun);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem langMenu = new ToolStripMenuItem(L(
                "• Bahasa / Language",
                "• Language / Bahasa",
                "• 言語 / Language",
                "• 언어 / Language"));
            for (int i = 0; i < Loc.LangNames.Length; i++)
            {
                int lIdx = i;
                ToolStripMenuItem lSub = new ToolStripMenuItem(Loc.LangNames[i]);
                lSub.Checked = (langIndex == lIdx);
                lSub.Click += (s, e) => SwitchLanguage(lIdx);
                langMenu.DropDownItems.Add(lSub);
            }
            menu.Items.Add(langMenu);

            ToolStripMenuItem petMenu = new ToolStripMenuItem(L(
                "♥ Ganti Karakter Lucu",
                "♥ Switch Cute Pet",
                "♥ キャラクター変更",
                "♥ 귀여운 캐릭터 변경"));
            string[] petLabels =
            {
                L("Kucing Mochi (^ω^)", "Mochi Cat (^ω^)", "もちネコ (^ω^)", "모찌 고양이 (^ω^)"),
                L("Kelinci Sakura (•ω•)", "Sakura Bunny (•ω•)", "さくらウサギ (•ω•)", "사쿠라 토끼 (•ω•)"),
                L("Beruang Boba (ᵔᴥᵔ)", "Boba Bear (ᵔᴥᵔ)", "ボバクマ (ᵔᴥᵔ)", "보바 곰돌이 (ᵔᴥᵔ)"),
                L("Kodok Matcha (^o^)", "Matcha Frog (^o^)", "抹茶カエル (^o^)", "말차 개구리 (^o^)")
            };
            for (int i = 0; i < petLabels.Length; i++)
            {
                int idx = i;
                ToolStripMenuItem sub = new ToolStripMenuItem(petLabels[i]);
                sub.Checked = (mascotIndex == idx);
                sub.Click += (s, e) => SwitchMascot(idx);
                petMenu.DropDownItems.Add(sub);
            }
            menu.Items.Add(petMenu);

            ToolStripMenuItem themeMenu = new ToolStripMenuItem(L(
                "♪ Ganti Tema Warna",
                "♪ Switch Color Theme",
                "♪ テーマカラー変更",
                "♪ 테마 색상 변경"));
            for (int i = 0; i < themes.Length; i++)
            {
                int idx = i;
                ToolStripMenuItem sub = new ToolStripMenuItem(themes[i].Name);
                sub.Checked = (themeIndex == idx);
                sub.Click += (s, e) =>
                {
                    themeIndex = idx;
                    SaveUserSettings();
                    RebuildContextMenu();
                    SpawnSparkles(6);
                };
                themeMenu.DropDownItems.Add(sub);
            }
            menu.Items.Add(themeMenu);

            ToolStripMenuItem miniLyricItem = new ToolStripMenuItem(L(
                "♫ Tampilkan Lirik Sinkron di Notch Mini",
                "♫ Show Synced Lyrics on Compact Notch",
                "♫ ミニノッチに同期歌詞を表示",
                "♫ 미니 노치에 싱크 가사 표시"));
            miniLyricItem.Checked = showCompactLyrics;
            miniLyricItem.Click += (s, e) =>
            {
                showCompactLyrics = !showCompactLyrics;
                miniLyricItem.Checked = showCompactLyrics;
                SaveUserSettings();
            };
            menu.Items.Add(miniLyricItem);

            ToolStripMenuItem romaLyricItem = new ToolStripMenuItem(L(
                "♫ Lirik Romaji / Latin (J-Pop & K-Pop)",
                "♫ Romaji / Romanized Lyrics (J-Pop & K-Pop)",
                "♫ ローマ字歌詞表示 (J-POP / K-POP)",
                "♫ 로마자 발음 가사 표시 (J-Pop / K-Pop)"));
            romaLyricItem.Checked = preferRomanizedLyrics;
            romaLyricItem.Click += (s, e) =>
            {
                preferRomanizedLyrics = !preferRomanizedLyrics;
                romaLyricItem.Checked = preferRomanizedLyrics;
                SaveUserSettings();
            };
            menu.Items.Add(romaLyricItem);

            ToolStripMenuItem animPreviewMenu = new ToolStripMenuItem(L(
                "✦ Tes Animasi Status (Charger / Wi-Fi / BT)",
                "✦ Preview Status Animations (Power / Wi-Fi / BT)",
                "✦ ステータス通知アニメをテスト",
                "✦ 상태 알림 애니메이션 미리보기"));
            ToolStripMenuItem prvPlug = new ToolStripMenuItem(L("⚡ Charger Dipasang (Plug In)", "⚡ Charger Plugged In", "⚡ 充電器を接続", "⚡ 충전기 연결됨"));
            prvPlug.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.ChargerPlugged, batteryPercent + "%");
            animPreviewMenu.DropDownItems.Add(prvPlug);

            ToolStripMenuItem prvUnplug = new ToolStripMenuItem(L("• Charger Dilepas (Unplug)", "• Charger Unplugged", "• 充電器を取り外し", "• 충전기 분리됨"));
            prvUnplug.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.ChargerUnplugged, batteryPercent + "%");
            animPreviewMenu.DropDownItems.Add(prvUnplug);

            ToolStripMenuItem prvWifiOn = new ToolStripMenuItem(L("• Wi-Fi Tersambung (Connect)", "• Wi-Fi Connected", "• Wi-Fi 接続", "• Wi-Fi 연결됨"));
            prvWifiOn.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.WifiConnected, "Wi-Fi 5G");
            animPreviewMenu.DropDownItems.Add(prvWifiOn);

            ToolStripMenuItem prvWifiOff = new ToolStripMenuItem(L("× Wi-Fi Terputus (Disconnect)", "× Wi-Fi Disconnected", "× Wi-Fi 切断", "× Wi-Fi 연결 끊김"));
            prvWifiOff.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.WifiDisconnected, "");
            animPreviewMenu.DropDownItems.Add(prvWifiOff);

            ToolStripMenuItem prvBtOn = new ToolStripMenuItem(L("• Bluetooth Tersambung (Connect)", "• Bluetooth Connected", "• Bluetooth 接続", "• Bluetooth 연결됨"));
            prvBtOn.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.BluetoothConnected, "Wireless Audio");
            animPreviewMenu.DropDownItems.Add(prvBtOn);

            ToolStripMenuItem prvBtOff = new ToolStripMenuItem(L("× Bluetooth Terputus (Disconnect)", "× Bluetooth Disconnected", "× Bluetooth 切断", "× Bluetooth 연결 해제"));
            prvBtOff.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.BluetoothDisconnected, "Wireless Audio");
            animPreviewMenu.DropDownItems.Add(prvBtOff);

            ToolStripMenuItem prvBatt20 = new ToolStripMenuItem(L("♥ Baterai Lemah (20%)", "♥ Low Battery (20%)", "♥ バッテリー残量低下 (20%)", "♥ 배터리 부족 (20%)"));
            prvBatt20.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.BatteryLow, "20");
            animPreviewMenu.DropDownItems.Add(prvBatt20);

            ToolStripMenuItem prvBatt10 = new ToolStripMenuItem(L("▲ Baterai Kritis (10%)", "! Critical Battery (10%)", "! バッテリー残量わずか (10%)", "! 배터리 매우 부족 (10%)"));
            prvBatt10.Click += (s, e) => TriggerHardwareEventToast(HardwareEventKind.BatteryLow, "10");
            animPreviewMenu.DropDownItems.Add(prvBatt10);

            menu.Items.Add(animPreviewMenu);

            ToolStripMenuItem browserMenu = new ToolStripMenuItem(L(
                "• Auto-Hide Saat Banyak Tab (Semua Aplikasi)",
                "• Auto-Hide on Many Tabs (All Apps)",
                "• タブが多い時に自動ミニ化 (全アプリ)",
                "• 탭이 많을 때 자동 숨김 (모든 앱)"));
            string[] modeNames =
            {
                L("Otomatis (Tab Menyentuh Notch / >= 5 Tab)", "Smart Auto (Tabs Reach Notch / >= 5 Tabs)", "自動 (ノッチ付近 / 5タブ以上)", "자동 (노치 근처 / 5탭 이상)"),
                L("Sensitif (Mulai >= 3 Tab)", "Sensitive (>= 3 Tabs)", "敏感 (3タブ以上)", "민감 (3탭 이상)"),
                L("Sedang (Mulai >= 5 Tab)", "Medium (>= 5 Tabs)", "標準 (5タブ以上)", "보통 (5탭 이상)"),
                L("Banyak (Mulai >= 8 Tab)", "Relaxed (>= 8 Tabs)", "多め (8タブ以上)", "여유 (8탭 이상)"),
                L("Hanya Saat Tab Menyentuh Area Notch", "Only When Tabs Touch Notch", "タブがノッチに触れた時のみ", "탭이 노치에 닿을 때만"),
                L("Matikan Auto-Hide Tab", "Disable Tab Auto-Hide", "自動ミニ化をオフ", "탭 자동 숨김 끄기")
            };
            int[] modeValues = { 0, 1, 2, 3, 4, -1 };
            List<ToolStripMenuItem> modeItems = new List<ToolStripMenuItem>();
            for (int i = 0; i < modeNames.Length; i++)
            {
                int mVal = modeValues[i];
                ToolStripMenuItem mItem = new ToolStripMenuItem(modeNames[i]);
                mItem.Checked = (browserHideMode == mVal);
                mItem.Click += (s, e) =>
                {
                    browserHideMode = mVal;
                    if (mVal == -1) detectedBrowserAutoHide = false;
                    SaveUserSettings();
                    foreach (ToolStripMenuItem it in modeItems) it.Checked = false;
                    mItem.Checked = true;
                };
                modeItems.Add(mItem);
                browserMenu.DropDownItems.Add(mItem);
            }
            browserMenu.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem fsHideItem = new ToolStripMenuItem(L(
                "Sembunyikan Juga Saat Fullscreen (Game / Film)",
                "Also Auto-Hide in Fullscreen (Games / Movies)",
                "フルスクリーン時も自動ミニ化 (ゲーム / 映画)",
                "전체 화면에서도 자동 숨김 (게임 / 영화)"));
            fsHideItem.Checked = autoHideOnFullscreen;
            fsHideItem.Click += (s, e) =>
            {
                autoHideOnFullscreen = !autoHideOnFullscreen;
                fsHideItem.Checked = autoHideOnFullscreen;
                if (!autoHideOnFullscreen) { detectedBrowserAutoHide = false; detectedFullscreenHide = false; }
                SaveUserSettings();
            };
            browserMenu.DropDownItems.Add(fsHideItem);
            menu.Items.Add(browserMenu);

            ToolStripMenuItem posMenu = new ToolStripMenuItem(L(
                "• Posisi & Layar",
                "• Position & Monitor",
                "• 位置とモニター",
                "• 위치 및 모니터"));
            ToolStripMenuItem resetPos = new ToolStripMenuItem(L(
                "Reset ke Tengah Atas",
                "Reset to Top Center",
                "上部中央にリセット",
                "상단 중앙으로 초기화"));
            resetPos.Click += (s, e) => { horizontalOffset = 0; PositionOnScreen(); SaveUserSettings(); };
            posMenu.DropDownItems.Add(resetPos);

            ToolStripMenuItem nextMon = new ToolStripMenuItem(L(
                "Pindah ke Monitor Berikutnya",
                "Move to Next Monitor",
                "次のモニターへ移動",
                "다음 모니터로 이동"));
            nextMon.Click += (s, e) =>
            {
                screenIndex = (screenIndex + 1) % Screen.AllScreens.Length;
                PositionOnScreen();
                SaveUserSettings();
            };
            posMenu.DropDownItems.Add(nextMon);
            menu.Items.Add(posMenu);

            ToolStripMenuItem hideItem = new ToolStripMenuItem(L(
                "• Sembunyikan ke Tray (Klik Icon Tray utk Muncul)",
                "• Hide to System Tray (Click Tray Icon to Show)",
                "• トレイに隠す (トレイアイコンで表示)",
                "• 트레이로 숨기기 (트레이 아이콘 클릭 시 표시)"));
            hideItem.Click += (s, e) =>
            {
                isHiddenToTray = !isHiddenToTray;
                if (isHiddenToTray) Hide(); else Show();
            };
            menu.Items.Add(hideItem);

            string otaMenuLabel = otaUpdateAvailable
                ? L("♥ Update Baru v" + otaLatestVersion + " Tersedia! (Klik Install OTA)",
                    "♥ New Update v" + otaLatestVersion + " Available! (Click to OTA Update)",
                    "♥ 新バージョン v" + otaLatestVersion + " あり！(クリックでOTA更新)",
                    "♥ 새 버전 v" + otaLatestVersion + " 출시! (클릭하여 OTA 업데이트)")
                : L("• Cek Update OTA GitHub (v" + AppVersionString + ")",
                    "• Check GitHub OTA Update (v" + AppVersionString + ")",
                    "• GitHub OTAアップデート確認 (v" + AppVersionString + ")",
                    "• GitHub OTA 업데이트 확인 (v" + AppVersionString + ")");
            ToolStripMenuItem otaItem = new ToolStripMenuItem(otaMenuLabel);
            otaItem.Click += (s, e) =>
            {
                isHiddenToTray = false;
                Show();
                isExpanded = true;
                activeTab = TabSystem;
                if (otaUpdateAvailable)
                    StartOtaDownloadAndApply();
                else
                    TriggerManualOtaCheck();
            };
            menu.Items.Add(otaItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem(L(
                "× Keluar (Exit)",
                "× Quit (Exit)",
                "× 終了 (Exit)",
                "× 종료 (Exit)"));
            exitItem.Click += (s, e) =>
            {
                SaveUserSettings();
                trayIcon.Visible = false;
                allowFormClose = true; // intentional exit from tray: permitted to close the form
                Application.Exit();
            };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void UpdateTimeGreeting()
        {
            int hr = DateTime.Now.Hour;
            if (hr >= 23 || hr < 4)
                speechText = L(
                    "Udah larut malam nih, jangan begadang terus yaa~ ♪",
                    "It's late at night~ don't stay up too late! ♪",
                    "もう夜遅いよ〜夜更かししすぎないでね♪",
                    "밤이 늦었어요~ 너무 늦게까지 무리하지 마세요♪");
            else if (hr < 11)
                speechText = L(
                    "Selamat pagi! Semangat mulai harinya yaa~ (^ω^) ♥",
                    "Good morning! Have a wonderful day~ (^ω^) ♥",
                    "おはよう！今日も元気にがんばろうね~ (^ω^) ♥",
                    "좋은 아침이에요! 오늘도 힘차게 시작해요~ (^ω^) ♥");
            else if (hr < 15)
                speechText = L(
                    "Selamat siang! Jangan lupa makan siang & minum~ ♥",
                    "Good afternoon! Don't forget lunch & water~ ♥",
                    "こんにちは！お昼ごはんと水分補給を忘れずにね~ ♥",
                    "좋은 오후예요! 점심과 물 마시는 거 잊지 마세요~ ♥");
            else if (hr < 19)
                speechText = L(
                    "Sore yang manis! Tetap semangat yaa~ (^o^) ♪",
                    "Lovely afternoon! Keep up the great spirit~ (^o^) ♪",
                    "いい夕方だね！あと少しがんばろう~ (^o^) ♪",
                    "기분 좋은 저녁이에요! 조금만 더 힘내요~ (^o^) ♪");
            else
                speechText = L(
                    "Selamat malam! Santai sejenak sambil denger musik yuk~ ♫",
                    "Good evening! Let's chill with some nice music~ ♫",
                    "こんばんは！音楽を聴きながらゆっくりしよう~ ♫",
                    "좋은 밤이에요! 음악 들으며 편안하게 쉬어요~ ♫");
        }

        private void SwitchMascot(int newIndex)
        {
            mascotIndex = ((newIndex % 4) + 4) % 4;
            SaveUserSettings();
            RebuildContextMenu();
            TriggerPetBounce(0.38f);
            happyTimer = 1.4f;
            SpawnHearts(6);
            string[] hellos =
            {
                L("Meow~ Aku Mochi siap nemenin kamu! (^ω^) ♥", "Meow~ I'm Mochi, ready to keep you company! (^ω^) ♥", "にゃー♪ もちネコがそばにいるよ！ (^ω^) ♥", "야옹~ 모찌 고양이가 함께할게요! (^ω^) ♥"),
                L("Pyon~ Kelinci Sakura hadir membawa hoki! ♥", "Pyon~ Sakura Bunny brings you good luck! ♥", "ぴょん♪ さくらウサギが幸運を届けるよ！ ♥", "깡총~ 사쿠라 토끼가 행운을 가져왔어요! ♥"),
                L("Rawr lembut~ Boba Bear siap jagain layar! (^o^)", "Cozy rawr~ Boba Bear is guarding your screen! (^o^)", "がおー♪ ボバクマが画面を見守るよ！ (^o^)", "어흥~ 보바 곰돌이가 화면을 지켜줄게요! (^o^)"),
                L("Kero kero~ Matcha Frog bikin adem hatimu! ♪", "Ribbit~ Matcha Frog brings calm vibes! ♪", "ケロケロ♪ 抹茶カエルでほっと一息！ ♪", "개굴개굴~ 말차 개구리와 힐링해요! ♪")
            };
            SetSpeech(hellos[mascotIndex]);
        }

        private void SetSpeech(string text)
        {
            speechText = text;
            speechPop = 0.2f;
        }

        private void TriggerPetBounce(float impulse)
        {
            petSquashVel -= impulse;
            idleSeconds = 0f;
        }

        private void PetMascot()
        {
            happyTimer = 1.8f;
            TriggerPetBounce(0.45f);
            affectionPoints += 12;
            if (affectionPoints >= 100)
            {
                affectionPoints -= 100;
                affectionLevel = Math.Min(99, affectionLevel + 1);
                SaveUserSettings();
                SetSpeech(L(
                    "Yeay!! Level sayang naik jadi Lv." + affectionLevel + "! Sayang kamu! ♥♥",
                    "Yay!! Love level up to Lv." + affectionLevel + "! Love you! ♥♥",
                    "やったー！仲良し度が Lv." + affectionLevel + " に上がったよ！大好き！ ♥♥",
                    "야호!! 호감도가 Lv." + affectionLevel + " 로 올랐어요! 사랑해요! ♥♥"));
                SpawnHearts(12);
            }
            else
            {
                SaveUserSettings();
                string[] purrs =
                {
                    L("Hehe geli tau dielus-elus~ (>ω<) ♥", "Hehe that tickles when you pet me~ (>ω<) ♥", "えへへ、なでられるとくすぐったいよ~ (>ω<) ♥", "헤헤 쓰다듬어 주니까 간지러워요~ (>ω<) ♥"),
                    L("Nyaa~ tangan kamu hangat banget! ♥", "Nyaa~ your hand feels so warm! ♥", "にゃー♪ あなたの手とっても温かいね！ ♥", "야옹~ 손이 정말 따뜻해요! ♥"),
                    L("Senangnya diperhatiin~ semangat terus ya! (^ω^)", "So happy you noticed me~ keep going! (^ω^)", "かまってもらえて嬉しいな~ がんばってね！ (^ω^)", "관심 가져줘서 행복해요~ 화이팅! (^ω^)"),
                    L("Elus lagi dong hehe~ (^o^) ♥", "Pet me some more hehe~ (^o^) ♥", "もっとなでて〜えへへ (^o^) ♥", "더 쓰다듬어 주세요 헤헤~ (^o^) ♥")
                };
                SetSpeech(purrs[rng.Next(purrs.Length)]);
                SpawnHearts(7);
            }
        }

        private void FeedMascot(int foodType)
        {
            snackType = foodType;
            snackAnimTimer = 1.3f;
            happyTimer = 2.0f;
            TriggerPetBounce(0.42f);
            affectionPoints += 18;
            if (affectionPoints >= 100)
            {
                affectionPoints -= 100;
                affectionLevel = Math.Min(99, affectionLevel + 1);
            }
            SaveUserSettings();
            SetSpeech(foodType == 0
                ? L("Nyam nyam! Stroberinya manis segar banget~ ♥", "Yum yum! Sweet & fresh strawberry~ ♥", "もぐもぐ！甘くて新鮮ないちごだね~ ♥", "냠냠! 새콤달콤 신선한 딸기예요~ ♥")
                : L("Mochi dango kenyal kesukaanku! Makasih yaa~ (>ω<) ♥", "Chewy mochi dango is my favorite! Thank you~ (>ω<) ♥", "もちもち団子だいすき！ありがとう~ (>ω<) ♥", "쫀득쫀득 모찌 당고 내 최애예요! 고마워요~ (>ω<) ♥"));
            SpawnHearts(8);
        }

        private void SpawnHearts(int count)
        {
            float baseX = canvasW * 0.5f - curW * 0.30f;
            float baseY = isExpanded ? Px(62) : Px(22);
            string[] syms = { "heart", "sparkle", "heart", "♪" };
            Color accent = themes[themeIndex].Accent;
            for (int i = 0; i < count; i++)
            {
                particles.Add(new FloatingParticle
                {
                    X = baseX + (float)(rng.NextDouble() * 56 - 28) * S,
                    Y = baseY + (float)(rng.NextDouble() * 20 - 10) * S,
                    VX = (float)(rng.NextDouble() * 44 - 22) * S,
                    VY = -(float)(32 + rng.NextDouble() * 42) * S,
                    Life = 0f,
                    MaxLife = 0.85f + (float)rng.NextDouble() * 0.55f,
                    Symbol = syms[i % syms.Length],
                    Color = (i % 2 == 0) ? Color.FromArgb(255, 115, 168) : accent,
                    Size = (9f + (float)rng.NextDouble() * 4.5f)
                });
            }
        }

        private void SpawnSparkles(int count)
        {
            float cx = canvasW * 0.5f;
            Color accent = themes[themeIndex].Accent;
            for (int i = 0; i < count; i++)
            {
                particles.Add(new FloatingParticle
                {
                    X = cx + (float)(rng.NextDouble() * 180 - 90) * S,
                    Y = Px(35) + (float)(rng.NextDouble() * 60) * S,
                    VX = (float)(rng.NextDouble() * 40 - 20) * S,
                    VY = -(float)(25 + rng.NextDouble() * 35) * S,
                    Life = 0f,
                    MaxLife = 0.8f + (float)rng.NextDouble() * 0.4f,
                    Symbol = "sparkle",
                    Color = accent,
                    Size = 10f
                });
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (isExpanded && !isPinned && !isPerformingFileDragOut && !isShowingFileDialog && !isShowingCalendarDialog)
            {
                isExpanded = false;
            }
        }

        private void ClearIncomingDropPreview()
        {
            for (int i = 0; i < incomingPreviewItems.Count; i++)
            {
                incomingPreviewItems[i].Dispose();
            }
            incomingPreviewItems.Clear();
            incomingTotalCount = 0;
            incomingTotalSizeText = "";
        }

        private void PopulateIncomingDropPreview(string[] paths)
        {
            ClearIncomingDropPreview();
            if (paths == null || paths.Length == 0) return;

            long totalBytes = 0;
            int folderCount = 0;
            string firstName = "";

            for (int i = 0; i < paths.Length; i++)
            {
                string raw = paths[i];
                if (string.IsNullOrEmpty(raw)) continue;

                bool isDir = Directory.Exists(raw);
                bool isFile = !isDir && File.Exists(raw);
                if (!isDir && !isFile) continue;

                incomingTotalCount++;
                string name = Path.GetFileName(raw.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrEmpty(name)) name = raw;
                if (string.IsNullOrEmpty(firstName)) firstName = name;

                string itemInfo = L("Folder", "Folder", "フォルダ", "폴더");
                Bitmap icoBmp = null;

                if (isDir)
                {
                    folderCount++;
                    try
                    {
                        int subItems = Directory.GetFileSystemEntries(raw).Length;
                        itemInfo = L(
                            "Folder • " + subItems + " item",
                            "Folder • " + subItems + " items",
                            "フォルダ • " + subItems + "項目",
                            "폴더 • " + subItems + "개 항목");
                    }
                    catch
                    {
                        itemInfo = L("Folder", "Folder", "フォルダ", "폴더");
                    }
                }
                else
                {
                    string ext = Path.GetExtension(raw);
                    if (!string.IsNullOrEmpty(ext))
                        ext = ext.TrimStart('.').ToUpperInvariant();

                    try
                    {
                        long len = new FileInfo(raw).Length;
                        totalBytes += len;
                        string sz = FormatByteSize(len);
                        itemInfo = string.IsNullOrEmpty(ext) ? sz : (ext + " • " + sz);
                    }
                    catch
                    {
                        itemInfo = string.IsNullOrEmpty(ext) ? "File" : ext;
                    }

                    if (incomingPreviewItems.Count < 4)
                    {
                        try
                        {
                            using (Icon assoc = Icon.ExtractAssociatedIcon(raw))
                            {
                                if (assoc != null)
                                {
                                    icoBmp = new Bitmap(24, 24, PixelFormat.Format32bppArgb);
                                    using (Graphics ig = Graphics.FromImage(icoBmp))
                                    {
                                        ig.Clear(Color.Transparent);
                                        ig.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                        ig.DrawIcon(assoc, new Rectangle(0, 0, 24, 24));
                                    }
                                }
                            }
                        }
                        catch
                        {
                            if (icoBmp != null) { icoBmp.Dispose(); icoBmp = null; }
                        }
                    }
                }

                if (incomingPreviewItems.Count < 4)
                {
                    incomingPreviewItems.Add(new DroppedFileItem
                    {
                        FilePath = raw,
                        DisplayName = name,
                        SizeText = itemInfo,
                        IsDirectory = isDir,
                        CachedIcon = icoBmp
                    });
                }
            }

            if (totalBytes > 0)
                incomingTotalSizeText = FormatByteSize(totalBytes);
            else if (folderCount > 0)
                incomingTotalSizeText = folderCount + " " + L("Folder", "Folder", "フォルダ", "폴더");

            if (incomingTotalCount == 1)
            {
                bool onlyFolder = (folderCount == 1);
                string kindId = onlyFolder ? "Folder" : "File";
                string kindEn = onlyFolder ? "Folder" : "File";
                string kindJa = onlyFolder ? "フォルダ" : "ファイル";
                string kindKo = onlyFolder ? "폴더" : "파일";
                string szPart = string.IsNullOrEmpty(incomingTotalSizeText) ? "" : (" (" + incomingTotalSizeText + ")");
                SetSpeech(L(
                    "Terdeteksi " + kindId + ": \"" + firstName + "\"" + szPart + " — Lepas buat simpan! ♥",
                    "Detected " + kindEn + ": \"" + firstName + "\"" + szPart + " — Drop to save! ♥",
                    kindJa + "検出: 「" + firstName + "」" + szPart + " — 離して保存！ ♥",
                    kindKo + " 감지됨: \"" + firstName + "\"" + szPart + " — 놓아서 저장! ♥"));
            }
            else if (incomingTotalCount > 1)
            {
                int extra = incomingTotalCount - 1;
                SetSpeech(L(
                    "Terdeteksi " + incomingTotalCount + " item (\"" + firstName + "\" +" + extra + ") — Lepas di sini! ♥",
                    "Detected " + incomingTotalCount + " items (\"" + firstName + "\" +" + extra + ") — Drop here! ♥",
                    incomingTotalCount + "個を検出 (「" + firstName + "」他" + extra + "件) — ここにドロップ！ ♥",
                    incomingTotalCount + "개 항목 감지 (\"" + firstName + "\" 외 " + extra + "개) — 여기에 드롭! ♥"));
            }
        }

        private static string FormatByteSize(long len)
        {
            if (len < 1024) return len + " B";
            if (len < 1024 * 1024) return string.Format("{0:0.0} KB", len / 1024.0);
            if (len < 1024L * 1024L * 1024L) return string.Format("{0:0.0} MB", len / (1024.0 * 1024.0));
            return string.Format("{0:0.00} GB", len / (1024.0 * 1024.0 * 1024.0));
        }

        private static string[] ExtractDropPathsFromDataObject(IDataObject data)
        {
            if (data == null) return null;
            try
            {
                if (data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] arr = data.GetData(DataFormats.FileDrop) as string[];
                    if (arr != null && arr.Length > 0) return arr;
                }
                if (data.GetDataPresent("FileNameW"))
                {
                    string[] arr = data.GetData("FileNameW") as string[];
                    if (arr != null && arr.Length > 0) return arr;
                }
                if (data.GetDataPresent("FileName"))
                {
                    string[] arr = data.GetData("FileName") as string[];
                    if (arr != null && arr.Length > 0) return arr;
                }
            }
            catch
            {
            }
            return null;
        }

        private void AcceptDroppedPaths(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            int added = AddDroppedFiles(paths);
            isExpanded = true;
            activeTab = TabFiles;
            happyTimer = 1.6f;
            TriggerPetBounce(0.38f);
            SpawnHearts(7);
            SetSpeech(added > 0
                ? L("Asyik! " + droppedFiles.Count + " item tersimpan di kantong sementara~ ♥",
                    "Yay! " + droppedFiles.Count + " items stored in temporary shelf~ ♥",
                    "やった！ " + droppedFiles.Count + "個を一時ポケットに保存したよ~ ♥",
                    "야호! " + droppedFiles.Count + "개 항목이 임시 보관함에 저장됐어요~ ♥")
                : L("File/folder ini sudah ada di kantong sementara yaa~ ♪",
                    "This file/folder is already in your temporary shelf~ ♪",
                    "このアイテムはもうポケットに入っているよ~ ♪",
                    "이 항목은 이미 임시 보관함에 있어요~ ♪"));
            try { Activate(); } catch { }
        }

        protected override void OnDragEnter(DragEventArgs drgevent)
        {
            base.OnDragEnter(drgevent);
            string[] previewPaths = ExtractDropPathsFromDataObject(drgevent.Data);
            if (previewPaths != null && previewPaths.Length > 0)
            {
                drgevent.Effect = DragDropEffects.Copy;
                if (!isPerformingFileDragOut)
                {
                    isDragOverShelf = true;
                    isBrowserPeekAwake = true;
                    isExpanded = true;
                    activeTab = TabFiles;
                    TriggerPetBounce(0.28f);
                    PopulateIncomingDropPreview(previewPaths);
                }
            }
            else
            {
                drgevent.Effect = DragDropEffects.None;
            }
        }

        protected override void OnDragOver(DragEventArgs drgevent)
        {
            base.OnDragOver(drgevent);
            bool hasFiles = (drgevent.Data != null) &&
                            (drgevent.Data.GetDataPresent(DataFormats.FileDrop) || drgevent.Data.GetDataPresent("FileNameW"));
            if (hasFiles)
            {
                drgevent.Effect = DragDropEffects.Copy;
                if (!isPerformingFileDragOut)
                {
                    if (!isDragOverShelf || incomingPreviewItems.Count == 0)
                    {
                        isDragOverShelf = true;
                        isExpanded = true;
                        activeTab = TabFiles;
                        string[] paths = ExtractDropPathsFromDataObject(drgevent.Data);
                        if (paths != null && paths.Length > 0 && incomingPreviewItems.Count == 0)
                            PopulateIncomingDropPreview(paths);
                    }
                }
            }
            else
            {
                drgevent.Effect = DragDropEffects.None;
            }
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            isDragOverShelf = false;
            if (!autoExpandedByDragApproach)
            {
                ClearIncomingDropPreview();
            }
        }

        protected override void OnDragDrop(DragEventArgs drgevent)
        {
            base.OnDragDrop(drgevent);
            isDragOverShelf = false;
            autoExpandedByDragApproach = false;
            ClearIncomingDropPreview();
            if (isPerformingFileDragOut) return;

            string[] paths = ExtractDropPathsFromDataObject(drgevent.Data);
            if (paths != null && paths.Length > 0)
            {
                AcceptDroppedPaths(paths);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (isExpanded && activeTab == TabFiles && droppedFiles.Count > 4)
            {
                int totalRows = (droppedFiles.Count + 1) / 2;
                int maxRow = Math.Max(0, totalRows - 2);
                shelfScrollRow += (e.Delta > 0) ? -1 : 1;
                if (shelfScrollRow < 0) shelfScrollRow = 0;
                if (shelfScrollRow > maxRow) shelfScrollRow = maxRow;
            }
            else if (isExpanded && activeTab == TabCalendar)
            {
                List<CalendarActivity> dayList = GetActivitiesForDate(calSelectedDate);
                if (dayList.Count > 3)
                {
                    int maxScroll = dayList.Count - 3;
                    calListScroll += (e.Delta > 0) ? -1 : 1;
                    if (calListScroll < 0) calListScroll = 0;
                    if (calListScroll > maxScroll) calListScroll = maxScroll;
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            localMouse = new PointF(e.X, e.Y);
            idleSeconds = 0f;

            if (pendingDragZoneId != null && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                float dx = e.X - pendingDragStartPt.X;
                float dy = e.Y - pendingDragStartPt.Y;
                if ((dx * dx + dy * dy) >= Px(5f) * Px(5f))
                {
                    string dragId = pendingDragZoneId;
                    pendingDragZoneId = null;
                    StartShelfDragOut(dragId);
                    return;
                }
            }

            if (isDraggingNotch)
            {
                int screenX = PointToScreen(e.Location).X;
                horizontalOffset = dragStartOffset + (screenX - dragStartMouseX);
                PositionOnScreen();
                return;
            }

            isHovering = IsPointInsideNotch(e.X, e.Y);
            string prevHover = hoveredZoneId;
            hoveredZoneId = null;
            for (int i = hitZones.Count - 1; i >= 0; i--)
            {
                if (hitZones[i].Rect.Contains(e.X, e.Y))
                {
                    hoveredZoneId = hitZones[i].Id;
                    break;
                }
            }
            Cursor = (hoveredZoneId != null || !isExpanded) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            isHovering = false;
            hoveredZoneId = null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            idleSeconds = 0f;
            mouseDownInsideNotch = true;
            globalDragStartedInsideNotch = true;

            if (autoExpandedByDragApproach || isDragOverShelf)
            {
                autoExpandedByDragApproach = false;
                isDragOverShelf = false;
                ClearIncomingDropPreview();
            }

            if (e.Button == MouseButtons.Right)
            {
                contextMenu.Show(Cursor.Position);
                return;
            }

            if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && (ModifierKeys & Keys.Alt) == Keys.Alt))
            {
                isDraggingNotch = true;
                dragStartMouseX = PointToScreen(e.Location).X;
                dragStartOffset = horizontalOffset;
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            if (!isExpanded)
            {
                isBrowserPeekAwake = true;
                isExpanded = true;
                TriggerPetBounce(0.32f);
                return;
            }

            // Re-evaluate hit zone directly at click coordinates so tab & button clicks never miss even right after an OLE drop!
            string clickedZoneId = null;
            for (int i = hitZones.Count - 1; i >= 0; i--)
            {
                if (hitZones[i].Rect.Contains(e.X, e.Y))
                {
                    clickedZoneId = hitZones[i].Id;
                    break;
                }
            }
            hoveredZoneId = clickedZoneId;

            // Handle expanded hit zones
            if (clickedZoneId != null)
            {
                if (clickedZoneId == "shelf_drag_all" || clickedZoneId.StartsWith("shelf_item_"))
                {
                    pendingDragZoneId = clickedZoneId;
                    pendingDragStartPt = e.Location;
                    return;
                }
                HandleZoneClick(clickedZoneId);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            mouseDownInsideNotch = false;
            isDraggingNotch = false;

            if (pendingDragZoneId != null && e.Button == MouseButtons.Left)
            {
                string clickId = pendingDragZoneId;
                pendingDragZoneId = null;
                if (clickId == "shelf_drag_all")
                {
                    SetSpeech(L(
                        "Tahan & tarik tombol ini ke aplikasi tujuan yaa~ ♥",
                        "Hold & drag this button into your target app~ ♥",
                        "このボタンを押したまま目的のアプリへドラッグしてね~ ♥",
                        "이 버튼을 누른 채로 원하는 앱으로 드래그하세요~ ♥"));
                }
                else if (clickId.StartsWith("shelf_item_"))
                {
                    int idx;
                    if (int.TryParse(clickId.Substring("shelf_item_".Length), out idx) &&
                        idx >= 0 && idx < droppedFiles.Count)
                    {
                        RevealInExplorer(droppedFiles[idx].FilePath);
                    }
                }
            }
            else
            {
                pendingDragZoneId = null;
            }
        }

        private void HandleZoneClick(string id)
        {
            switch (id)
            {
                case "pet":
                    PetMascot();
                    break;
                case "speech":
                    if (hwEventTimer > 0f && activeHwEventKind == HardwareEventKind.CalendarReminder)
                    {
                        activeTab = TabCalendar;
                        calSelectedDate = DateTime.Today;
                        calDisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                        calListScroll = 0;
                    }
                    else
                    {
                        SetSpeech(GetRandomCuteQuote());
                        TriggerPetBounce(0.20f);
                    }
                    break;
                case "btn_lang":
                    SwitchLanguage(langIndex + 1);
                    break;
                case "btn_ota":
                    if (otaUpdateAvailable)
                        StartOtaDownloadAndApply();
                    else
                        TriggerManualOtaCheck();
                    break;
                case "btn_pet_switch":
                    SwitchMascot(mascotIndex + 1);
                    break;
                case "btn_theme":
                    themeIndex = (themeIndex + 1) % themes.Length;
                    SaveUserSettings();
                    RebuildContextMenu();
                    SetSpeech(L(
                        "Ganti baju tema " + themes[themeIndex].Name + "~ ♥",
                        "Switched theme to " + themes[themeIndex].Name + "~ ♥",
                        "テーマを " + themes[themeIndex].Name + " に変更したよ~ ♥",
                        "테마를 " + themes[themeIndex].Name + "(으)로 바꿨어요~ ♥"));
                    SpawnSparkles(7);
                    break;
                case "btn_pin":
                    isPinned = !isPinned;
                    RebuildContextMenu();
                    SetSpeech(isPinned
                        ? L("Notch dikunci tetap terbuka yaa~ ♥", "Notch pinned open~ ♥", "ノッチを開いたまま固定したよ~ ♥", "노치를 열린 상태로 고정했어요~ ♥")
                        : L("Pin dilepas, klik luar buat nutup~ ♪", "Unpinned! Click outside to collapse~ ♪", "ピン解除！外側クリックで閉じるよ~ ♪", "고정 해제! 바깥을 클릭하면 접혀요~ ♪"));
                    break;
                case "btn_close":
                    isPinned = false;
                    isExpanded = false;
                    break;
                case "tab_0":
                    autoExpandedByDragApproach = false;
                    isDragOverShelf = false;
                    ClearIncomingDropPreview();
                    activeTab = TabMusic;
                    break;
                case "tab_1":
                    autoExpandedByDragApproach = false;
                    isDragOverShelf = false;
                    ClearIncomingDropPreview();
                    activeTab = TabLyrics;
                    break;
                case "tab_2":
                    autoExpandedByDragApproach = false;
                    isDragOverShelf = false;
                    ClearIncomingDropPreview();
                    activeTab = TabFiles;
                    break;
                case "tab_3":
                    autoExpandedByDragApproach = false;
                    isDragOverShelf = false;
                    ClearIncomingDropPreview();
                    activeTab = TabFocus;
                    break;
                case "tab_4":
                    autoExpandedByDragApproach = false;
                    isDragOverShelf = false;
                    ClearIncomingDropPreview();
                    activeTab = TabCalendar;
                    break;
                case "tab_5":
                    autoExpandedByDragApproach = false;
                    isDragOverShelf = false;
                    ClearIncomingDropPreview();
                    activeTab = TabSystem;
                    SampleSystemStats();
                    break;
                case "cal_prev_month":
                    calDisplayMonth = calDisplayMonth.AddMonths(-1);
                    break;
                case "cal_next_month":
                    calDisplayMonth = calDisplayMonth.AddMonths(1);
                    break;
                case "cal_today":
                    calSelectedDate = DateTime.Today;
                    calDisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                    calListScroll = 0;
                    break;
                case "cal_add":
                    OpenAddActivityDialog();
                    break;
                case "cal_scroll_up":
                    if (calListScroll > 0) calListScroll--;
                    break;
                case "cal_scroll_down":
                    calListScroll++;
                    break;
                case "goto_lyrics":
                    activeTab = TabLyrics;
                    TriggerPetBounce(0.18f);
                    break;
                case "lyric_minus":
                    lyricOffsetSec = Math.Max(-30.0, Math.Round((lyricOffsetSec - 0.5) * 10.0) / 10.0);
                    SetSpeech(L(
                        "Sinkron lirik digeser " + FormatSignedOffset(lyricOffsetSec) + " (lebih lambat)~ ♫",
                        "Lyric sync shifted " + FormatSignedOffset(lyricOffsetSec) + " (later)~ ♫",
                        "歌詞タイミングを " + FormatSignedOffset(lyricOffsetSec) + " に調整したよ~ ♫",
                        "가사 싱크를 " + FormatSignedOffset(lyricOffsetSec) + " 로 조절했어요~ ♫"));
                    break;
                case "lyric_plus":
                    lyricOffsetSec = Math.Min(30.0, Math.Round((lyricOffsetSec + 0.5) * 10.0) / 10.0);
                    SetSpeech(L(
                        "Sinkron lirik digeser " + FormatSignedOffset(lyricOffsetSec) + " (lebih cepat)~ ♫",
                        "Lyric sync shifted " + FormatSignedOffset(lyricOffsetSec) + " (earlier)~ ♫",
                        "歌詞タイミングを " + FormatSignedOffset(lyricOffsetSec) + " に調整したよ~ ♫",
                        "가사 싱크를 " + FormatSignedOffset(lyricOffsetSec) + " 로 조절했어요~ ♫"));
                    break;
                case "lyric_reset":
                    lyricOffsetSec = 0.0;
                    SetSpeech(L(
                        "Offset waktu lirik di-reset ke 0.0s~ ♪",
                        "Lyric timing offset reset to 0.0s~ ♪",
                        "歌詞タイミングを 0.0s にリセットしたよ~ ♪",
                        "가사 싱크 오프셋을 0.0s로 초기화했어요~ ♪"));
                    break;
                case "lyric_mini_toggle":
                    showCompactLyrics = !showCompactLyrics;
                    SaveUserSettings();
                    RebuildContextMenu();
                    SetSpeech(showCompactLyrics
                        ? L("Lirik jalan di Notch Mini diaktifkan~ ♫", "Compact Notch live lyrics enabled~ ♫", "ミニノッチ歌詞表示をオンにしたよ~ ♫", "미니 노치 가사 표시 켜짐~ ♫")
                        : L("Lirik di Notch Mini dimatikan~ ♪", "Compact Notch live lyrics disabled~ ♪", "ミニノッチ歌詞表示をオフにしたよ~ ♪", "미니 노치 가사 표시 꺼짐~ ♪"));
                    break;
                case "lyric_roma_toggle":
                    preferRomanizedLyrics = !preferRomanizedLyrics;
                    SaveUserSettings();
                    RebuildContextMenu();
                    SetSpeech(preferRomanizedLyrics
                        ? L("Mode Romaji / Romanisasi J-Pop & K-Pop aktif! Yuk nyanyi bareng~ ♫",
                            "Romaji / Romanized J-Pop & K-Pop lyrics ON! Sing along~ ♫",
                            "ローマ字歌詞モードをオンにしたよ~ ♫",
                            "로마자 가사 모드를 켰어요! 같이 불러요~ ♫")
                        : L("Kembali ke huruf asli (Kanji / Hangul / Original)~ ♪",
                            "Switched back to original script (Kanji / Hangul)~ ♪",
                            "オリジナル文字 (漢字/ハングル) に戻したよ~ ♪",
                            "원본 문자 (한글/한자) 표시로 돌아왔어요~ ♪"));
                    break;
                case "weather_refresh":
                    TriggerWeatherRefresh();
                    break;
                case "lyric_retry":
                    if (!string.IsNullOrEmpty(nowPlayingTitle))
                    {
                        double dSec;
                        GetCurrentPlaybackPositionSec(out dSec);
                        EnsureLyricsForTrack(nowPlayingTitle, nowPlayingArtist, dSec, true);
                        SetSpeech(L(
                            "Mencari ulang lirik lagu ini... ♫",
                            "Searching lyrics again for this track... ♫",
                            "この曲の歌詞を再検索中... ♫",
                            "이 곡의 가사를 다시 검색 중... ♫"));
                    }
                    break;
                case "shelf_add":
                    OpenAddFilesDialog();
                    break;
                case "shelf_copy":
                    CopyShelfFilesToClipboard();
                    break;
                case "shelf_clear":
                    ClearShelfFiles();
                    break;
                case "shelf_prev_page":
                    if (shelfScrollRow > 0) shelfScrollRow--;
                    break;
                case "shelf_next_page":
                    {
                        int maxR = Math.Max(0, ((droppedFiles.Count + 1) / 2) - 2);
                        if (shelfScrollRow < maxR) shelfScrollRow++;
                    }
                    break;
                case "media_prev":
                    if (!TryControlSmtcSession("TrySkipPreviousAsync"))
                        NativeMethods.TapKey(NativeMethods.VK_MEDIA_PREV_TRACK, Handle);
                    SetSpeech(L("Putar lagu sebelumnya~ ♪", "Previous track~ ♪", "前の曲へ戻るよ~ ♪", "이전 곡 재생~ ♪"));
                    break;
                case "media_play":
                    {
                        bool wasPlaying = IsAudioCurrentlyPlaying();
                        if (!TryControlSmtcSession("TryTogglePlayPauseAsync"))
                            NativeMethods.TapKey(NativeMethods.VK_MEDIA_PLAY_PAUSE, Handle);
                        TriggerPetBounce(0.25f);
                        SetSpeech(wasPlaying
                            ? L("Media dijeda dulu yaa~ ♪", "Media paused~ ♪", "メディアを一時停止したよ~ ♪", "미디어를 일시정지했어요~ ♪")
                            : L("Asyik! Putar media~ ♫", "Yay! Playing media~ ♫", "わーい！メディア再生~ ♫", "신난다! 미디어 재생~ ♫"));
                    }
                    break;
                case "media_next":
                    if (!TryControlSmtcSession("TrySkipNextAsync"))
                        NativeMethods.TapKey(NativeMethods.VK_MEDIA_NEXT_TRACK, Handle);
                    SetSpeech(L("Lanjut lagu berikutnya~ ♪", "Skipping to next track~ ♪", "次の曲へスキップ~ ♪", "다음 곡으로 넘어가요~ ♪"));
                    break;
                case "vol_down":
                    NativeMethods.TapKey(NativeMethods.VK_VOLUME_DOWN, Handle);
                    TriggerPetBounce(0.14f);
                    SetSpeech(L("Volume dikecilkan~ ♪ (-)", "Volume down~ ♪ (-)", "音量を下げたよ~ ♪ (-)", "볼륨을 줄였어요~ ♪ (-)"));
                    break;
                case "vol_up":
                    NativeMethods.TapKey(NativeMethods.VK_VOLUME_UP, Handle);
                    TriggerPetBounce(0.14f);
                    SetSpeech(L("Volume dibesarkan~ ♫ (+)", "Volume up~ ♫ (+)", "音量を上げたよ~ ♫ (+)", "볼륨을 높였어요~ ♫ (+)"));
                    break;
                case "vinyl":
                    if (!IsAudioCurrentlyPlaying())
                    {
                        SetSpeech(L(
                            "Belum ada suara yang diputar, jadi waveform istirahat dulu~ ♪",
                            "No audio is playing right now, so waveform is resting~ ♪",
                            "再生中の音がないから波形はお休み中だよ~ ♪",
                            "재생 중인 소리가 없어서 파형이 쉬고 있어요~ ♪"));
                    }
                    else
                    {
                        visualizerCalmMode = !visualizerCalmMode;
                        SetSpeech(!visualizerCalmMode
                            ? L("Waveform ikut goyang sesuai suara lagi~ ♫", "Waveform reacting to audio again~ ♫", "波形がまた音に合わせて動くよ~ ♫", "파형이 다시 소리에 맞춰 움직여요~ ♫")
                            : L("Mode tenang diaktifkan~ ♪", "Calm mode activated~ ♪", "静かモードにしたよ~ ♪", "차분한 모드 켜짐~ ♪"));
                    }
                    break;
                case "snack_berry":
                    FeedMascot(0);
                    break;
                case "snack_mochi":
                    FeedMascot(1);
                    break;
                case "pomo_toggle":
                    pomoRunning = !pomoRunning;
                    lastPomoTick = DateTime.UtcNow;
                    TriggerPetBounce(0.25f);
                    SetSpeech(pomoRunning
                        ? L("Ayo fokus bareng! Aku temenin sampai selesai~ ♥", "Let's focus together! I'll stay right here~ ♥", "一緒に集中しよう！最後までそばにいるよ~ ♥", "함께 집중해요! 끝날 때까지 곁에 있을게요~ ♥")
                        : L("Timer dijeda dulu yaa~ ♪", "Timer paused for a bit~ ♪", "タイマーを一時停止したよ~ ♪", "타이머를 잠시 멈췄어요~ ♪"));
                    break;
                case "pomo_reset":
                    pomoRunning = false;
                    pomoRemainSec = pomoTotalSec;
                    SetSpeech(L("Timer di-reset! Siap mulai kapan aja~ ♥", "Timer reset! Ready whenever you are~ ♥", "タイマーをリセットしたよ！いつでもどうぞ~ ♥", "타이머 초기화 완료! 언제든 시작해요~ ♥"));
                    break;
                case "pomo_25":
                    pomoRunning = false;
                    pomoTotalSec = 25 * 60;
                    pomoRemainSec = pomoTotalSec;
                    pomoLabel = "25m";
                    break;
                case "pomo_5":
                    pomoRunning = false;
                    pomoTotalSec = 5 * 60;
                    pomoRemainSec = pomoTotalSec;
                    pomoLabel = "5m";
                    break;
                case "pomo_15":
                    pomoRunning = false;
                    pomoTotalSec = 15 * 60;
                    pomoRemainSec = pomoTotalSec;
                    pomoLabel = "15m";
                    break;
                default:
                    if (id != null && id.StartsWith("shelf_rm_"))
                    {
                        int rmIdx;
                        if (int.TryParse(id.Substring("shelf_rm_".Length), out rmIdx))
                        {
                            RemoveShelfFileAt(rmIdx);
                        }
                    }
                    else if (id != null && id.StartsWith("cal_day_"))
                    {
                        DateTime picked;
                        if (DateTime.TryParseExact(id.Substring("cal_day_".Length), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out picked))
                        {
                            calSelectedDate = picked.Date;
                            calDisplayMonth = new DateTime(picked.Year, picked.Month, 1);
                            calListScroll = 0;
                        }
                    }
                    else if (id != null && id.StartsWith("cal_toggle_"))
                    {
                        string actId = id.Substring("cal_toggle_".Length);
                        ToggleCalendarActivityDone(actId);
                    }
                    else if (id != null && id.StartsWith("cal_del_"))
                    {
                        string actId = id.Substring("cal_del_".Length);
                        DeleteCalendarActivity(actId);
                    }
                    break;
            }
        }

        private int AddDroppedFiles(string[] paths)
        {
            int added = 0;
            foreach (string rawPath in paths)
            {
                if (string.IsNullOrEmpty(rawPath)) continue;
                bool isDir = Directory.Exists(rawPath);
                bool isFile = !isDir && File.Exists(rawPath);
                if (!isDir && !isFile) continue;

                bool exists = false;
                for (int i = 0; i < droppedFiles.Count; i++)
                {
                    if (string.Equals(droppedFiles[i].FilePath, rawPath, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (exists) continue;

                string name = Path.GetFileName(rawPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrEmpty(name)) name = rawPath;

                string sizeText = L("Folder", "Folder", "フォルダ", "폴더");
                Bitmap iconBmp = null;

                if (isDir)
                {
                    try
                    {
                        int subItems = Directory.GetFileSystemEntries(rawPath).Length;
                        sizeText = L(
                            "Folder (" + subItems + ")",
                            "Folder (" + subItems + ")",
                            "フォルダ(" + subItems + ")",
                            "폴더 (" + subItems + ")");
                    }
                    catch
                    {
                    }
                }
                else if (isFile)
                {
                    try
                    {
                        long len = new FileInfo(rawPath).Length;
                        if (len < 1024) sizeText = len + " B";
                        else if (len < 1024 * 1024) sizeText = string.Format("{0:0.0} KB", len / 1024.0);
                        else if (len < 1024L * 1024L * 1024L) sizeText = string.Format("{0:0.0} MB", len / (1024.0 * 1024.0));
                        else sizeText = string.Format("{0:0.00} GB", len / (1024.0 * 1024.0 * 1024.0));
                    }
                    catch
                    {
                        sizeText = "File";
                    }

                    try
                    {
                        using (Icon assoc = Icon.ExtractAssociatedIcon(rawPath))
                        {
                            if (assoc != null)
                            {
                                iconBmp = new Bitmap(24, 24, PixelFormat.Format32bppArgb);
                                using (Graphics ig = Graphics.FromImage(iconBmp))
                                {
                                    ig.Clear(Color.Transparent);
                                    ig.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    ig.DrawIcon(assoc, new Rectangle(0, 0, 24, 24));
                                }
                            }
                        }
                    }
                    catch
                    {
                        if (iconBmp != null) { iconBmp.Dispose(); iconBmp = null; }
                    }
                }

                droppedFiles.Add(new DroppedFileItem
                {
                    FilePath = rawPath,
                    DisplayName = name,
                    SizeText = sizeText,
                    IsDirectory = isDir,
                    CachedIcon = iconBmp
                });
                added++;
            }

            ClampShelfScroll();
            return added;
        }

        private void RemoveShelfFileAt(int idx)
        {
            if (idx < 0 || idx >= droppedFiles.Count) return;
            droppedFiles[idx].Dispose();
            droppedFiles.RemoveAt(idx);
            ClampShelfScroll();
            SetSpeech(droppedFiles.Count > 0
                ? L("Sisa " + droppedFiles.Count + " file di kantong sementara~ ♪",
                    droppedFiles.Count + " files remaining in shelf~ ♪",
                    "ポケットに残り " + droppedFiles.Count + " 個だよ~ ♪",
                    "보관함에 " + droppedFiles.Count + "개 남았어요~ ♪")
                : L("Kantong file sementara sudah bersih~ ♥",
                    "Temporary file shelf is now clean~ ♥",
                    "一時ポケットがきれいになったよ~ ♥",
                    "임시 파일 보관함이 비워졌어요~ ♥"));
        }

        private void ClearShelfFiles()
        {
            for (int i = 0; i < droppedFiles.Count; i++)
                droppedFiles[i].Dispose();
            droppedFiles.Clear();
            shelfScrollRow = 0;
            TriggerPetBounce(0.20f);
            SetSpeech(L(
                "Kantong file sementara sudah dikosongkan~ ♪",
                "Temporary file shelf cleared~ ♪",
                "一時ポケットを空にしたよ~ ♪",
                "임시 보관함을 모두 비웠어요~ ♪"));
        }

        private void ClampShelfScroll()
        {
            int totalRows = (droppedFiles.Count + 1) / 2;
            int maxRow = Math.Max(0, totalRows - 2);
            if (shelfScrollRow > maxRow) shelfScrollRow = maxRow;
            if (shelfScrollRow < 0) shelfScrollRow = 0;
        }

        private void OpenAddFilesDialog()
        {
            isShowingFileDialog = true;
            try
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = L(
                        "Pilih File untuk Disimpan Sementara di MochiNotch",
                        "Select Files to Hold Temporarily in MochiNotch",
                        "MochiNotchに一時保管するファイルを選択",
                        "MochiNotch에 임시 보관할 파일 선택");
                    dlg.Multiselect = true;
                    if (dlg.ShowDialog(this) == DialogResult.OK && dlg.FileNames != null && dlg.FileNames.Length > 0)
                    {
                        AddDroppedFiles(dlg.FileNames);
                        happyTimer = 1.4f;
                        TriggerPetBounce(0.32f);
                        SpawnHearts(6);
                        SetSpeech(L(
                            "Asyik! " + droppedFiles.Count + " file siap ditarik kapan aja~ ♥",
                            "Yay! " + droppedFiles.Count + " files ready to drag out anytime~ ♥",
                            "やった！ " + droppedFiles.Count + "個のファイルをいつでも引き出せるよ~ ♥",
                            "야호! " + droppedFiles.Count + "개 파일을 언제든 꺼내 쓸 수 있어요~ ♥"));
                    }
                }
            }
            finally
            {
                isShowingFileDialog = false;
                isExpanded = true;
                Activate();
            }
        }

        private void CopyShelfFilesToClipboard()
        {
            if (droppedFiles.Count == 0) return;
            StringCollection col = new StringCollection();
            for (int i = 0; i < droppedFiles.Count; i++)
            {
                string p = droppedFiles[i].FilePath;
                if (File.Exists(p) || Directory.Exists(p))
                    col.Add(p);
            }
            if (col.Count > 0)
            {
                try
                {
                    Clipboard.SetFileDropList(col);
                    TriggerPetBounce(0.24f);
                    SpawnSparkles(5);
                    SetSpeech(L(
                        col.Count + " file disalin! Tinggal Ctrl+V di folder/chat~ ♥",
                        col.Count + " files copied! Press Ctrl+V anywhere~ ♥",
                        col.Count + "個コピーしたよ！ Ctrl+V で貼り付けてね~ ♥",
                        col.Count + "개 파일 복사 완료! Ctrl+V로 붙여넣으세요~ ♥"));
                }
                catch
                {
                    SetSpeech(L(
                        "Gagal menyalin ke clipboard, coba tarik langsung yaa~",
                        "Clipboard busy, try dragging the file directly~",
                        "コピーできなかったので直接ドラッグしてね~",
                        "클립보드 복사 실패, 직접 드래그해 주세요~"));
                }
            }
        }

        private void StartShelfDragOut(string zoneId)
        {
            List<string> validPaths = new List<string>();
            if (zoneId == "shelf_drag_all")
            {
                for (int i = 0; i < droppedFiles.Count; i++)
                {
                    string p = droppedFiles[i].FilePath;
                    if (File.Exists(p) || Directory.Exists(p))
                        validPaths.Add(p);
                }
            }
            else if (zoneId.StartsWith("shelf_item_"))
            {
                int idx;
                if (int.TryParse(zoneId.Substring("shelf_item_".Length), out idx) &&
                    idx >= 0 && idx < droppedFiles.Count)
                {
                    string p = droppedFiles[idx].FilePath;
                    if (File.Exists(p) || Directory.Exists(p))
                        validPaths.Add(p);
                }
            }

            if (validPaths.Count == 0)
            {
                SetSpeech(L(
                    "File aslinya sudah dipindah atau tidak ditemukan~",
                    "Original file was moved or not found~",
                    "元のファイルが見つからないよ~",
                    "원본 파일을 찾을 수 없어요~"));
                return;
            }

            isPerformingFileDragOut = true;
            try
            {
                if (!isPinned) isExpanded = false;
                DataObject dataObj = new DataObject(DataFormats.FileDrop, validPaths.ToArray());
                DoDragDrop(dataObj, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
            }
            catch
            {
                // Ignore cancelled OLE drag
            }
            finally
            {
                isPerformingFileDragOut = false;
            }
        }

        private void RevealInExplorer(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
                    {
                        UseShellExecute = true
                    });
                    SetSpeech(L(
                        "Membuka lokasi file di Explorer~ ♪",
                        "Revealing file in Explorer~ ♪",
                        "エクスプローラーで場所を開いたよ~ ♪",
                        "탐색기에서 파일 위치를 열었어요~ ♪"));
                }
            }
            catch
            {
            }
        }

        private bool IsPointInsideNotch(float x, float y)
        {
            float cx = canvasW * 0.5f;
            return x >= cx - curW * 0.5f - Px(10) &&
                   x <= cx + curW * 0.5f + Px(10) &&
                   y >= 0 && y <= curH + Px(6);
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            if (isHiddenToTray) return;

            if (IsHandleCreated && cachedSelfHwnd == IntPtr.Zero)
                cachedSelfHwnd = Handle;

            const float dt = 0.016f;
            animTime += dt;

            // Process cross-thread UI notifications safely on WinForms UI thread
            string bgSpeech = pendingUiSpeechFromBg;
            if (!string.IsNullOrEmpty(bgSpeech))
            {
                pendingUiSpeechFromBg = null;
                TriggerPetBounce(0.26f);
                SpawnSparkles(6);
                SetSpeech(bgSpeech);
            }
            if (pendingRebuildMenuFromBg)
            {
                pendingRebuildMenuFromBg = false;
                RebuildContextMenu();
            }
            string weatherAlert = pendingWeatherAlertDetail;
            if (!string.IsNullOrEmpty(weatherAlert))
            {
                pendingWeatherAlertDetail = null;
                EnqueueHardwareEvent(HardwareEventKind.WeatherAlert, weatherAlert);
                try
                {
                    if (trayIcon != null)
                        trayIcon.ShowBalloonTip(7000, L("MochiNotch • Info Cuaca", "MochiNotch • Weather Info", "MochiNotch • 天気情報", "MochiNotch • 날씨 정보"), weatherAlert, ToolTipIcon.Info);
                    System.Media.SystemSounds.Asterisk.Play();
                }
                catch { }
            }
            string lowBattAlert = pendingLowBatteryDetail;
            if (!string.IsNullOrEmpty(lowBattAlert))
            {
                pendingLowBatteryDetail = null;
                EnqueueHardwareEvent(HardwareEventKind.BatteryLow, lowBattAlert);
                try
                {
                    if (trayIcon != null)
                        trayIcon.ShowBalloonTip(7000, L("MochiNotch • Baterai Lemah", "MochiNotch • Low Battery", "MochiNotch • バッテリー残量低下", "MochiNotch • 배터리 부족"), lowBattAlert, ToolTipIcon.Warning);
                    System.Media.SystemSounds.Exclamation.Play();
                }
                catch { }
            }

            // Check cursor proximity & active File/Folder Drag Approach Detector!
            Point screenMouse = Cursor.Position;
            Point clientMouse = PointToClient(screenMouse);
            bool insideBounds = IsPointInsideNotch(clientMouse.X, clientMouse.Y);

            bool anyDragButtonDown = (Control.MouseButtons & (MouseButtons.Left | MouseButtons.Right)) != 0;
            if (anyDragButtonDown && !wasGlobalLeftMouseDown)
            {
                globalMouseDownScreenPt = screenMouse;
                prePreviewQueriedThisDrag = false;
                IntPtr fgNow = NativeMethods.GetForegroundWindow();
                globalDragStartedInsideNotch = mouseDownInsideNotch || insideBounds ||
                                               (cachedSelfHwnd != IntPtr.Zero && fgNow == cachedSelfHwnd);
            }
            if (mouseDownInsideNotch)
            {
                globalDragStartedInsideNotch = true;
            }
            wasGlobalLeftMouseDown = anyDragButtonDown;

            if (anyDragButtonDown && !globalDragStartedInsideNotch && !mouseDownInsideNotch && !isDraggingNotch && !isPerformingFileDragOut)
            {
                int dragDx = screenMouse.X - globalMouseDownScreenPt.X;
                int dragDy = screenMouse.Y - globalMouseDownScreenPt.Y;
                bool movedEnoughForDrag = (dragDx * dragDx + dragDy * dragDy) >= (PxI(20) * PxI(20));

                // Detect Windows Shell drag image ("SysDragImage" exists whenever dragging files/folders in Explorer/Desktop!)
                IntPtr sysDragHwnd = NativeMethods.FindWindow("SysDragImage", null);
                bool shellFileDragActive = (sysDragHwnd != IntPtr.Zero && NativeMethods.IsWindowVisible(sysDragHwnd));

                bool shellDragInApproachZone =
                    shellFileDragActive &&
                    movedEnoughForDrag &&
                    Math.Abs(screenMouse.X - notchScreenCenterX) <= PxI(246) &&
                    screenMouse.Y >= monTopScreen - PxI(4) &&
                    screenMouse.Y <= monTopScreen + PxI(238);

                // Fallback when SysDragImage is disabled/absent: only wake collapsed notch when dragging upward >=32px right to the top bezel notch!
                bool upwardDragToCollapsedNotch =
                    !isExpanded &&
                    movedEnoughForDrag &&
                    (globalMouseDownScreenPt.Y > monTopScreen + PxI(72)) &&
                    ((globalMouseDownScreenPt.Y - screenMouse.Y) >= PxI(32)) &&
                    Math.Abs(screenMouse.X - notchScreenCenterX) <= PxI(168) &&
                    screenMouse.Y >= monTopScreen - PxI(4) &&
                    screenMouse.Y <= monTopScreen + PxI(58);

                if (shellDragInApproachZone || upwardDragToCollapsedNotch)
                {
                    externalDragWakeHoldTimer = 0.50f;
                    isBrowserPeekAwake = true;

                    // Immediately expand open to the Drop File tab so the full 456x232 notch catches the dragged file/folder!
                    if (!isExpanded || activeTab != TabFiles)
                    {
                        isExpanded = true;
                        activeTab = TabFiles;
                        autoExpandedByDragApproach = true;
                        TriggerPetBounce(0.24f);
                    }

                    // Pre-detect selected file/folder paths directly from the active Explorer window even before OnDragEnter!
                    if (!prePreviewQueriedThisDrag && incomingPreviewItems.Count == 0)
                    {
                        prePreviewQueriedThisDrag = true;
                        string[] explorerSel = TryQueryActiveExplorerSelection();
                        if (explorerSel != null && explorerSel.Length > 0)
                        {
                            PopulateIncomingDropPreview(explorerSel);
                        }
                    }
                }
                else if (autoExpandedByDragApproach && !isDragOverShelf)
                {
                    // User slid the dragged file away from the notch area without dropping -> collapse back smoothly
                    bool farAway = Math.Abs(screenMouse.X - notchScreenCenterX) > PxI(275) ||
                                   screenMouse.Y > monTopScreen + PxI(275);
                    if (farAway && !isPinned)
                    {
                        autoExpandedByDragApproach = false;
                        isExpanded = false;
                        ClearIncomingDropPreview();
                    }
                }
            }
            else if (!anyDragButtonDown)
            {
                mouseDownInsideNotch = false;
                globalDragStartedInsideNotch = false;
                prePreviewQueriedThisDrag = false;
                if (isDragOverShelf)
                {
                    isDragOverShelf = false;
                    ClearIncomingDropPreview();
                }
                if (externalDragWakeHoldTimer > 0f)
                    externalDragWakeHoldTimer = Math.Max(0f, externalDragWakeHoldTimer - dt * 2f);
                if (autoExpandedByDragApproach)
                {
                    autoExpandedByDragApproach = false;
                    ClearIncomingDropPreview();
                    if (!isPinned && !insideBounds)
                        isExpanded = false;
                }
            }

            if (externalDragWakeHoldTimer > 0f)
                externalDragWakeHoldTimer = Math.Max(0f, externalDragWakeHoldTimer - dt);

            // Dequeue cross-thread Hardware Status Events (Charger Plug/Unplug, Wi-Fi Connect/Disconnect, Bluetooth Connect/Disconnect)
            PendingHwEvent nextHwEv = null;
            lock (hwEventQueueLock)
            {
                if (pendingHwEvents.Count > 0 && hwEventTimer <= HwEventDurationSec - 0.65f)
                {
                    nextHwEv = pendingHwEvents.Dequeue();
                }
            }
            if (nextHwEv != null)
            {
                TriggerHardwareEventToast(nextHwEv.Kind, nextHwEv.Detail);
            }
            if (hwEventTimer > 0f)
            {
                hwEventTimer = Math.Max(0f, hwEventTimer - dt);
                hwEventElapsed += dt;
            }

            if (animTime > 2.2f && (DateTime.UtcNow - lastCalendarCheckUtc).TotalSeconds >= 10.0)
            {
                lastCalendarCheckUtc = DateTime.UtcNow;
                CheckCalendarNotifications();
            }

            // Announce newly detected playing song/video title ONLY when audio is actually playing!
            string curTrackTitle = nowPlayingTitle;
            bool audioPlayingNow = IsAudioCurrentlyPlaying();
            if (!string.IsNullOrEmpty(curTrackTitle) && audioPlayingNow && curTrackTitle != lastAnnouncedTrack)
            {
                lastAnnouncedTrack = curTrackTitle;
                TriggerPetBounce(0.18f);
                string curArtist = nowPlayingArtist;
                string trackDisplay = string.IsNullOrEmpty(curArtist) ? curTrackTitle : (curArtist + " - " + curTrackTitle);
                SetSpeech(L("♪ Diputar: ", "♪ Playing: ", "♪ 再生中: ", "♪ 재생 중: ") + trackDisplay);
            }
            else if (string.IsNullOrEmpty(curTrackTitle))
            {
                lastAnnouncedTrack = "";
            }

            bool browserWantsMiniPeek = ((browserHideMode >= 0) || detectedFullscreenHide) && detectedBrowserAutoHide && !isExpanded && !isPinned && (externalDragWakeHoldTimer <= 0f) && (hwEventTimer <= 0f);

            if (browserWantsMiniPeek)
            {
                // Wake from 5.5px Mini-Peek Strip when cursor touches the top-center handle strip (or Alt+Top)
                bool onTopHandle = (clientMouse.Y >= 0 && clientMouse.Y <= Px(8)) &&
                                   (Math.Abs(clientMouse.X - canvasW * 0.5f) <= Px(60));
                bool altSummon = ((ModifierKeys & Keys.Alt) == Keys.Alt) &&
                                 (Math.Abs(screenMouse.X - notchScreenCenterX) < Px(135) && screenMouse.Y <= monTopScreen + Px(30));

                if (altSummon)
                {
                    isBrowserPeekAwake = true;
                    isExpanded = true;
                    TriggerPetBounce(0.30f);
                }
                else if (!isBrowserPeekAwake)
                {
                    if (onTopHandle)
                    {
                        topPeekHoverTimer += dt;
                        if (topPeekHoverTimer >= 0.14f)
                        {
                            isBrowserPeekAwake = true;
                            topPeekHoverTimer = 0f;
                            TriggerPetBounce(0.22f);
                        }
                    }
                    else
                    {
                        topPeekHoverTimer = 0f;
                    }
                }
                else
                {
                    // Stay awake while cursor remains inside the hovered notch!
                    if (!insideBounds)
                    {
                        isBrowserPeekAwake = false;
                        topPeekHoverTimer = 0f;
                    }
                }
            }
            else
            {
                topPeekHoverTimer = 0f;
                if (!detectedBrowserAutoHide)
                    isBrowserPeekAwake = false;
            }

            bool effectiveBrowserHide = browserWantsMiniPeek && !isBrowserPeekAwake;

            if (effectiveBrowserHide)
            {
                isHovering = false;
                wasBrowserTucked = true;
            }
            else
            {
                if (wasBrowserTucked && !detectedBrowserAutoHide)
                {
                    wasBrowserTucked = false;
                    TriggerPetBounce(0.28f);
                    SetSpeech(L(
                        "Cilukba! Area tab sudah lega, aku muncul lagi~ (^ω^) ♥",
                        "Peekaboo! Tab bar is clear, I'm back~ (^ω^) ♥",
                        "ばあ！タブがすっきりしたから戻ったよ~ (^ω^) ♥",
                        "까꿍! 탭 공간이 여유로워져서 다시 나왔어요~ (^ω^) ♥"));
                }
                else if ((isBrowserPeekAwake && browserWantsMiniPeek) || externalDragWakeHoldTimer > 0f)
                {
                    isHovering = true;
                }
                else
                {
                    if (!insideBounds && isHovering) isHovering = false;
                    else if (insideBounds && !isHovering) { isHovering = true; idleSeconds = 0f; }
                }
            }

            if (!isHovering && !isExpanded)
                idleSeconds += dt;

            // --- Dynamic Island tab morph state: catches every activeTab change (tab bar, goto lyrics, pomodoro finish, file drop, calendar reminder...) ---
            if (activeTab != displayedTab)
            {
                outgoingTab = displayedTab;
                tabTransitionDir = (activeTab > displayedTab) ? 1f : -1f;
                displayedTab = activeTab;
                tabTransitionT = 0f;
            }
            if (tabTransitionT < 1f)
            {
                tabTransitionT = Math.Min(1f, tabTransitionT + dt / TabTransitionDurationSec);
                if (tabTransitionT >= 1f) outgoingTab = -1;
            }

            // Hold Ctrl while hovering collapsed notch -> tuck up to 5px so top screen tabs underneath can be clicked!
            bool ctrlDodge = !effectiveBrowserHide && !isExpanded && insideBounds && ((ModifierKeys & Keys.Control) == Keys.Control);

            float targetW, targetH;
            if (effectiveBrowserHide)
            {
                // Sleek 104x5.5px Mini-Peek Handle at y=0..5.5px:
                // Leaves browser tabs at y=6..40px 100% clickable, while touching/clicking/dropping files on y=0..5px wakes MochiNotch!
                targetW = Px(104);
                targetH = Px(5.5f);
            }
            else if (ctrlDodge)
            {
                targetW = Px(160);
                targetH = Px(5);
            }
            else if (isExpanded)
            {
                targetW = Px(456);
                targetH = Px(232);
            }
            else if (hwEventTimer > 0f)
            {
                // Dynamic Island Hardware Event HUD Banner (Charging, Wi-Fi, Bluetooth)
                targetW = Px(382);
                targetH = Px(55);
            }
            else if (isHovering)
            {
                targetW = Px(316);
                targetH = Px(54);
            }
            else
            {
                bool miniLyricActive = HasActiveCompactMiniLyric();
                if (miniLyricActive && !pomoRunning)
                    targetW = Px(372);
                else
                    targetW = (pomoRunning || droppedFiles.Count > 0) ? Px(264) : Px(236);
                targetH = Px(50); // v1.12.6: room for date line under the clock (was 38)
            }

            // Smooth critically-damped bouncy spring physics (snappier when auto-opening or popping a hardware event toast!)
            float stiffness = autoExpandedByDragApproach ? 0.34f : ((hwEventTimer > 0f && !isExpanded) ? 0.27f : (isExpanded ? 0.20f : 0.22f));
            float damping = autoExpandedByDragApproach ? 0.70f : ((hwEventTimer > 0f && !isExpanded) ? 0.72f : (isExpanded ? 0.72f : 0.74f));
            velW = (velW + (targetW - curW) * stiffness) * damping;
            velH = (velH + (targetH - curH) * stiffness) * damping;
            curW += velW;
            curH += velH;

            expandBlend = Math.Max(0f, Math.Min(1f, (curH - Px(56)) / Px(155)));

            // Sliding tab-pill indicator: exponential glide toward the selected tab (monotonic approach, settles ~0.3s, NO bounce/overshoot)
            {
                float pLeft = canvasW * 0.5f - curW * 0.5f + Px(16);
                float pGap = Px(3.5f);
                float pTabW = ((curW - Px(32)) - pGap * 5f) / 6f;
                float goalX = pLeft + activeTab * (pTabW + pGap);
                if (tabPillX < 0f || expandBlend < 0.05f)
                {
                    tabPillX = goalX;
                    tabPillW = pTabW;
                    tabPillVelX = 0f;
                    tabPillVelW = 0f;
                }
                else
                {
                    tabPillVelX = (goalX - tabPillX) * 0.22f;
                    tabPillX += tabPillVelX;
                    tabPillVelW = (pTabW - tabPillW) * 0.22f;
                    tabPillW += tabPillVelW;
                }
            }

            // Pet squash & stretch spring
            petSquashVel = (petSquashVel + (0f - petSquash) * 0.28f) * 0.78f;
            petSquash += petSquashVel;

            if (speechPop < 1f)
                speechPop = Math.Min(1f, speechPop + dt * 5.5f);

            // Blink logic
            blinkTimer -= dt;
            if (blinkTimer <= 0f)
            {
                blinkProgress = 0.18f;
                blinkTimer = 2.4f + (float)rng.NextDouble() * 3.4f;
            }
            if (blinkProgress > 0f)
                blinkProgress = Math.Max(0f, blinkProgress - dt);

            if (happyTimer > 0f)
                happyTimer = Math.Max(0f, happyTimer - dt);

            if (snackAnimTimer > 0f)
                snackAnimTimer = Math.Max(0f, snackAnimTimer - dt);

            // Smooth real-time audio level for waveform & spinning vinyl (strictly 0 when nothing is playing!)
            bool animateWaveform = IsAudioCurrentlyPlaying() && !visualizerCalmMode;
            float targetAudioLevel = 0f;
            if (animateWaveform)
            {
                if (audioMeterAvailable)
                {
                    float boosted = (float)Math.Sqrt(Math.Max(0f, Math.Min(1f, liveAudioPeak))) * 1.45f;
                    targetAudioLevel = Math.Max(0.28f, Math.Min(1.0f, boosted));
                }
                else
                {
                    targetAudioLevel = 0.72f;
                }
            }
            float levelLerp = (targetAudioLevel > smoothAudioLevel) ? 0.36f : 0.18f;
            smoothAudioLevel += (targetAudioLevel - smoothAudioLevel) * levelLerp;
            if (smoothAudioLevel < 0.005f) smoothAudioLevel = 0f;

            if (smoothAudioLevel > 0.02f)
                vinylAngle = (vinylAngle + dt * 95f * Math.Min(1f, smoothAudioLevel * 1.35f)) % 360f;

            // Update real-time synced lyric line & smooth karaoke slide animation
            UpdateActiveSyncedLyricFrame(dt);

            // Update particles
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                FloatingParticle p = particles[i];
                p.Life += dt;
                p.X += p.VX * dt;
                p.Y += p.VY * dt;
                p.VY *= 0.97f;
                if (p.Life >= p.MaxLife)
                    particles.RemoveAt(i);
            }

            // Bound particle RAM: hearts/sparkles self-expire, this is just a hard safety cap
            if (particles.Count > 90) particles.RemoveRange(0, particles.Count - 90);

            // Sleepy 'zZz' particle every ~1.8s if very idle
            if (!effectiveBrowserHide && !isExpanded && !pomoRunning && idleSeconds > 45f && rng.NextDouble() < 0.014)
            {
                float petX = canvasW * 0.5f - curW * 0.5f + Px(36);
                particles.Add(new FloatingParticle
                {
                    X = petX + Px(10),
                    Y = Px(16),
                    VX = Px(8),
                    VY = -Px(14),
                    Life = 0f,
                    MaxLife = 1.6f,
                    Symbol = "z",
                    Color = themes[themeIndex].Accent,
                    Size = 8.5f
                });
            }

            // Pomodoro countdown
            if (pomoRunning)
            {
                DateTime now = DateTime.UtcNow;
                if ((now - lastPomoTick).TotalSeconds >= 1.0)
                {
                    int elapsed = (int)(now - lastPomoTick).TotalSeconds;
                    lastPomoTick = lastPomoTick.AddSeconds(elapsed);
                    pomoRemainSec = Math.Max(0, pomoRemainSec - elapsed);
                    if (pomoRemainSec == 0)
                    {
                        pomoRunning = false;
                        isExpanded = true;
                        activeTab = TabFocus;
                        happyTimer = 3.0f;
                        TriggerPetBounce(0.5f);
                        SpawnHearts(14);
                        SetSpeech(L(
                            "Yeay!! Waktu " + pomoLabel + " selesai! Istirahat dulu yaa~ (^ω^) ♥♥",
                            "Yay!! " + pomoLabel + " timer finished! Take a nice break~ (^ω^) ♥♥",
                            "やったー！ " + pomoLabel + " タイマー終了！少し休んでね~ (^ω^) ♥♥",
                            "야호!! " + pomoLabel + " 타이머 완료! 잠깐 푹 쉬어요~ (^ω^) ♥♥"));
                        System.Media.SystemSounds.Asterisk.Play();
                    }
                }
            }

            // Sample CPU/RAM/Battery every 2s
            if ((DateTime.UtcNow - lastStatsSample).TotalSeconds >= 2.0)
            {
                SampleSystemStats();
            }

            // v1.12.4: tab transitions render at FULL 60 FPS again. The v1.12.3 30 FPS cap felt laggy/heavy
            // (33ms frame steps are visibly choppy); the cost difference is only during the ~0.42s morph,
            // and RAM is identical either way (same surface bitmap). Easing/duration from v1.12.3 stay.
            //
            // v1.12.14 RAM fix: adaptive rasterisation. All state/logic above still runs every
            // 16ms tick (hover, drag-approach, springs, timers), but the expensive GDI+ redraw
            // + UpdateLayeredWindow push is skipped on ticks where nothing visibly changes:
            // collapsed + not hovering + no spring/particle/audio/lyric/pomodoro activity and
            // the mouse barely moved (eyes) -> redraw only every 6th tick (~10 FPS, still judge
            // for the idle breathing/blink-by-refresh, clock minute flips within 100ms).
            // Expanded/hovering/morphing states remain FULL 60 FPS exactly as before.
            frameTickCount++;
            bool visiblyAnimating =
                isExpanded || isHovering || isDraggingNotch || isDragOverShelf ||
                tabTransitionT < 1f || hwEventTimer > 0f ||
                particles.Count > 0 || happyTimer > 0f || snackAnimTimer > 0f ||
                blinkProgress > 0f || speechPop < 1f ||
                Math.Abs(velW) > 0.02f || Math.Abs(velH) > 0.02f ||
                Math.Abs(petSquashVel) > 0.01f || Math.Abs(petSquash) > 0.01f ||
                smoothAudioLevel > 0.02f || animateWaveform || smtcIsPlayingState ||
                pomoRunning || lyricsIsFetching || incomingPreviewItems.Count > 0;
            bool mouseMovedForEyes = !hasRenderedFrame ||
                Math.Abs(clientMouse.X - lastRenderedMousePt.X) > PxI(4) ||
                Math.Abs(clientMouse.Y - lastRenderedMousePt.Y) > PxI(4);
            if (!hasRenderedFrame || visiblyAnimating || mouseMovedForEyes || (frameTickCount % 6) == 0)
            {
                RenderLayeredNotch(clientMouse, effectiveBrowserHide);
                lastRenderedMousePt = clientMouse;
                hasRenderedFrame = true;
            }
        }

        private void StartGpuMonitorThread()
        {
            gpuMonitorThread = new Thread(GpuMonitorLoop);
            gpuMonitorThread.IsBackground = true;
            gpuMonitorThread.Start();
        }

        private void GpuMonitorLoop()
        {
            // Optional NVIDIA NVML initialization (zero-process GPU % + Temp °C + VRAM on NVIDIA GPUs)
            bool nvmlReady = false;
            bool nvmlTried = false;
            IntPtr nvmlDev = IntPtr.Zero;

            IntPtr hQuery = IntPtr.Zero;
            IntPtr hUtilCounter = IntPtr.Zero;
            IntPtr hVramCounter = IntPtr.Zero;
            IntPtr itemBuf = IntPtr.Zero;
            uint itemBufCap = 0;
            int refreshCycles = 0;
            Dictionary<string, double> engineSums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            try
            {
                while (!scannerStopping)
                {
                    if (!nvmlTried)
                    {
                        nvmlTried = true;
                        try
                        {
                            if (NativeMethods.NvmlInit() == 0 &&
                                NativeMethods.NvmlDeviceGetHandleByIndex(0, out nvmlDev) == 0 &&
                                nvmlDev != IntPtr.Zero)
                            {
                                nvmlReady = true;
                            }
                        }
                        catch
                        {
                            nvmlReady = false;
                        }
                    }

                    float nvmlPct = -1f;
                    float nvmlUsedGb = 0f;
                    float nvmlTotalGb = 0f;
                    int nvmlTemp = 0;

                    if (nvmlReady && nvmlDev != IntPtr.Zero)
                    {
                        try
                        {
                            NativeMethods.NVML_UTILIZATION util;
                            if (NativeMethods.NvmlDeviceGetUtilizationRates(nvmlDev, out util) == 0 && util.gpu <= 100)
                                nvmlPct = util.gpu;

                            uint tempC;
                            if (NativeMethods.NvmlDeviceGetTemperature(nvmlDev, 0, out tempC) == 0 && tempC > 0 && tempC < 130)
                                nvmlTemp = (int)tempC;

                            NativeMethods.NVML_MEMORY mem;
                            if (NativeMethods.NvmlDeviceGetMemoryInfo(nvmlDev, out mem) == 0 && mem.total > 0)
                            {
                                nvmlUsedGb = (float)(mem.used / (1024.0 * 1024.0 * 1024.0));
                                nvmlTotalGb = (float)(mem.total / (1024.0 * 1024.0 * 1024.0));
                            }
                        }
                        catch
                        {
                        }
                    }

                    // Universal WDDM 2.0+ PDH GPU Engine & Dedicated VRAM counter (works on AMD, Intel, NVIDIA, Qualcomm!)
                    float pdhPct = -1f;
                    float pdhVramGb = 0f;
                    try
                    {
                        if (hQuery == IntPtr.Zero || refreshCycles <= 0)
                        {
                            if (hQuery != IntPtr.Zero)
                            {
                                try { NativeMethods.PdhCloseQuery(hQuery); } catch { }
                                hQuery = IntPtr.Zero;
                            }
                            hUtilCounter = IntPtr.Zero;
                            hVramCounter = IntPtr.Zero;
                            refreshCycles = 6; // Re-bind wildcard instances every ~12s so newly launched game PIDs are tracked!

                            if (NativeMethods.PdhOpenQueryW(null, IntPtr.Zero, out hQuery) == 0 && hQuery != IntPtr.Zero)
                            {
                                NativeMethods.PdhAddEnglishCounterW(hQuery, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out hUtilCounter);
                                NativeMethods.PdhAddEnglishCounterW(hQuery, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out hVramCounter);
                                NativeMethods.PdhCollectQueryData(hQuery);
                                for (int w = 0; w < 12 && !scannerStopping; w++)
                                    Thread.Sleep(50);
                            }
                        }
                        else
                        {
                            refreshCycles--;
                        }

                        if (hQuery != IntPtr.Zero && NativeMethods.PdhCollectQueryData(hQuery) == 0)
                        {
                            int itemStride = Marshal.SizeOf(typeof(NativeMethods.PDH_FMT_COUNTERVALUE_ITEM_W));

                            if (hUtilCounter != IntPtr.Zero)
                            {
                                uint needed = itemBufCap;
                                uint count;
                                uint st = NativeMethods.PdhGetFormattedCounterArrayW(hUtilCounter, NativeMethods.PDH_FMT_DOUBLE, ref needed, out count, itemBuf);
                                if (st == NativeMethods.PDH_MORE_DATA && needed > 0 && needed < 4 * 1024 * 1024)
                                {
                                    if (itemBuf != IntPtr.Zero) Marshal.FreeHGlobal(itemBuf);
                                    itemBufCap = needed + 4096;
                                    itemBuf = Marshal.AllocHGlobal((int)itemBufCap);
                                    needed = itemBufCap;
                                    st = NativeMethods.PdhGetFormattedCounterArrayW(hUtilCounter, NativeMethods.PDH_FMT_DOUBLE, ref needed, out count, itemBuf);
                                }

                                if (st == 0 && count > 0 && itemBuf != IntPtr.Zero)
                                {
                                    engineSums.Clear();
                                    long baseAddr = itemBuf.ToInt64();
                                    for (uint i = 0; i < count; i++)
                                    {
                                        IntPtr elemPtr = new IntPtr(baseAddr + (long)i * itemStride);
                                        NativeMethods.PDH_FMT_COUNTERVALUE_ITEM_W item =
                                            (NativeMethods.PDH_FMT_COUNTERVALUE_ITEM_W)Marshal.PtrToStructure(elemPtr, typeof(NativeMethods.PDH_FMT_COUNTERVALUE_ITEM_W));
                                        if (item.FmtValue.CStatus <= 1 && item.FmtValue.doubleValue > 0.001 && item.szName != IntPtr.Zero)
                                        {
                                            string instName = Marshal.PtrToStringUni(item.szName);
                                            if (!string.IsNullOrEmpty(instName))
                                            {
                                                int luidPos = instName.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                                                string engKey = (luidPos >= 0) ? instName.Substring(luidPos) : instName;
                                                double curSum;
                                                if (engineSums.TryGetValue(engKey, out curSum))
                                                    engineSums[engKey] = curSum + item.FmtValue.doubleValue;
                                                else
                                                    engineSums[engKey] = item.FmtValue.doubleValue;
                                            }
                                        }
                                    }

                                    double maxEngine = 0.0;
                                    foreach (KeyValuePair<string, double> kv in engineSums)
                                    {
                                        if (kv.Value > maxEngine) maxEngine = kv.Value;
                                    }
                                    pdhPct = (float)Math.Max(0.0, Math.Min(100.0, maxEngine));
                                }
                            }

                            if (hVramCounter != IntPtr.Zero)
                            {
                                uint neededV = itemBufCap;
                                uint countV;
                                uint stV = NativeMethods.PdhGetFormattedCounterArrayW(hVramCounter, NativeMethods.PDH_FMT_DOUBLE, ref neededV, out countV, itemBuf);
                                if (stV == NativeMethods.PDH_MORE_DATA && neededV > 0 && neededV < 4 * 1024 * 1024)
                                {
                                    if (itemBuf != IntPtr.Zero) Marshal.FreeHGlobal(itemBuf);
                                    itemBufCap = neededV + 4096;
                                    itemBuf = Marshal.AllocHGlobal((int)itemBufCap);
                                    neededV = itemBufCap;
                                    stV = NativeMethods.PdhGetFormattedCounterArrayW(hVramCounter, NativeMethods.PDH_FMT_DOUBLE, ref neededV, out countV, itemBuf);
                                }

                                if (stV == 0 && countV > 0 && itemBuf != IntPtr.Zero)
                                {
                                    double maxBytes = 0.0;
                                    long baseAddr = itemBuf.ToInt64();
                                    for (uint i = 0; i < countV; i++)
                                    {
                                        IntPtr elemPtr = new IntPtr(baseAddr + (long)i * itemStride);
                                        NativeMethods.PDH_FMT_COUNTERVALUE_ITEM_W item =
                                            (NativeMethods.PDH_FMT_COUNTERVALUE_ITEM_W)Marshal.PtrToStructure(elemPtr, typeof(NativeMethods.PDH_FMT_COUNTERVALUE_ITEM_W));
                                        if (item.FmtValue.CStatus <= 1 && item.FmtValue.doubleValue > maxBytes)
                                            maxBytes = item.FmtValue.doubleValue;
                                    }
                                    pdhVramGb = (float)(maxBytes / (1024.0 * 1024.0 * 1024.0));
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    float rawBestPct = Math.Max(nvmlPct, pdhPct);
                    if (rawBestPct >= 0f)
                    {
                        gpuPercent = Math.Max(0f, Math.Min(100f, gpuPercent * 0.35f + rawBestPct * 0.65f));
                    }
                    if (nvmlTemp > 0)
                        gpuTempCelsius = nvmlTemp;
                    if (nvmlTotalGb > 0.1f)
                    {
                        gpuVramUsedGb = nvmlUsedGb;
                        gpuVramTotalGb = nvmlTotalGb;
                    }
                    else if (pdhVramGb > 0.01f)
                    {
                        gpuVramUsedGb = pdhVramGb;
                    }

                    for (int s = 0; s < 20 && !scannerStopping; s++)
                        Thread.Sleep(100);
                }
            }
            finally
            {
                if (hQuery != IntPtr.Zero)
                {
                    try { NativeMethods.PdhCloseQuery(hQuery); } catch { }
                }
                if (itemBuf != IntPtr.Zero)
                {
                    try { Marshal.FreeHGlobal(itemBuf); } catch { }
                }
            }
        }

        private void SampleSystemStats()
        {
            lastStatsSample = DateTime.UtcNow;

            NativeMethods.FILETIME idleFt, kernelFt, userFt;
            if (NativeMethods.GetSystemTimes(out idleFt, out kernelFt, out userFt))
            {
                ulong idle = idleFt.ToUInt64();
                ulong kernel = kernelFt.ToUInt64();
                ulong user = userFt.ToUInt64();
                if (prevKernel != 0 || prevUser != 0)
                {
                    ulong dIdle = idle - prevIdle;
                    ulong dTotal = (kernel - prevKernel) + (user - prevUser);
                    if (dTotal > 0)
                    {
                        float busy = 100f * (1.0f - (float)dIdle / (float)dTotal);
                        cpuPercent = Math.Max(0f, Math.Min(100f, cpuPercent * 0.4f + busy * 0.6f));
                    }
                }
                prevIdle = idle;
                prevKernel = kernel;
                prevUser = user;
            }

            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX));
            if (NativeMethods.GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
            {
                ramPercent = mem.dwMemoryLoad;
                ramTotalGb = (float)(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0));
                ramUsedGb = (float)((mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0));
            }

            NativeMethods.SYSTEM_POWER_STATUS sps;
            if (NativeMethods.GetSystemPowerStatus(out sps))
            {
                hasBattery = (sps.BatteryFlag != 128 && sps.BatteryLifePercent <= 100);
                batteryPercent = hasBattery ? sps.BatteryLifePercent : 100;
                batteryCharging = (sps.ACLineStatus == 1);
                if (hasBattery && (sps.ACLineStatus == 0 || sps.ACLineStatus == 1))
                {
                    int curAc = sps.ACLineStatus;
                    if (lastKnownAcLineStatus != -1 && lastKnownAcLineStatus != curAc)
                    {
                        EnqueueHardwareEvent(
                            curAc == 1 ? HardwareEventKind.ChargerPlugged : HardwareEventKind.ChargerUnplugged,
                            batteryPercent + "%");
                    }
                    lastKnownAcLineStatus = curAc;
                }
            }
            EvaluateLowBatteryAlert();
        }

        // Low-battery alerts (v1.12.17): fires once per discharging session at <=20% and again at
        // <=10%. Flags reset when charging starts or the level recovers above 20%, so it never
        // spams on every 2s sample. Called from SampleSystemStats/CheckPowerPlugTransition (UI thread).
        private void EvaluateLowBatteryAlert()
        {
            if (!hasBattery)
            {
                lowBatt20Notified = false;
                lowBatt10Notified = false;
                return;
            }

            if (batteryCharging || batteryPercent > 20)
            {
                lowBatt20Notified = false;
                lowBatt10Notified = false;
                return;
            }

            if (batteryPercent <= 10 && !lowBatt10Notified)
            {
                lowBatt10Notified = true;
                lowBatt20Notified = true;
                pendingLowBatteryDetail = L(
                    "Baterai kritis • " + batteryPercent + "%! Segera colok charger sekarang juga~!",
                    "Critical battery • " + batteryPercent + "%! Plug in the charger right now~!",
                    "バッテリー残量わずかです • " + batteryPercent + "%！今すぐ充電してください!",
                    "배터리 매우 부족 • " + batteryPercent + "%! 지금 바로 충전하세요!");
                return;
            }

            if (batteryPercent <= 20 && !lowBatt20Notified)
            {
                lowBatt20Notified = true;
                pendingLowBatteryDetail = L(
                    "Baterai lemah • " + batteryPercent + "% — colok charger sebentar lagi yaa~ ♥",
                    "Low battery • " + batteryPercent + "% — plug in the charger soon~ ♥",
                    "バッテリー残量低下 • " + batteryPercent + "% — もうすぐ充電してね~ ♥",
                    "배터리 부족 • " + batteryPercent + "% — 곧 충전하세요~ ♥");
            }
        }

        private void CheckPowerPlugTransition()
        {
            NativeMethods.SYSTEM_POWER_STATUS sps;
            if (NativeMethods.GetSystemPowerStatus(out sps))
            {
                hasBattery = (sps.BatteryFlag != 128 && sps.BatteryLifePercent <= 100);
                batteryPercent = hasBattery ? sps.BatteryLifePercent : 100;
                batteryCharging = (sps.ACLineStatus == 1);
                if (hasBattery && (sps.ACLineStatus == 0 || sps.ACLineStatus == 1))
                {
                    int curAc = sps.ACLineStatus;
                    if (lastKnownAcLineStatus != -1 && lastKnownAcLineStatus != curAc)
                    {
                        EnqueueHardwareEvent(
                            curAc == 1 ? HardwareEventKind.ChargerPlugged : HardwareEventKind.ChargerUnplugged,
                            batteryPercent + "%");
                    }
                    lastKnownAcLineStatus = curAc;
                }
            }
            EvaluateLowBatteryAlert();
        }

        private GraphicsPath BuildNotchPath(float cx, float w, float h, float expandPad)
        {
            GraphicsPath path = new GraphicsPath();
            w = Math.Max(Px(60), w + expandPad * 2f);
            h = Math.Max(Px(5), h + expandPad);

            float er = Math.Min(Px(13), h * 0.36f);
            float br = Math.Min(Px(20), Math.Min(w * 0.25f, h * 0.48f));
            if (er < 1.0f) er = 1.0f;
            if (br < 1.5f) br = 1.5f;

            float left = cx - w * 0.5f;
            float right = cx + w * 0.5f;

            // Top-left concave ear fillet
            path.AddArc(left - 2f * er, 0f, 2f * er, 2f * er, 270f, 90f);
            // Bottom-left rounded corner (note: GDI+ AddArc sweeps clockwise; 180 -> -90 reaches bottom 90!)
            path.AddArc(left, h - 2f * br, 2f * br, 2f * br, 180f, -90f);
            // Bottom-right rounded corner
            path.AddArc(right - 2f * br, h - 2f * br, 2f * br, 2f * br, 90f, -90f);
            // Top-right concave ear fillet
            path.AddArc(right, 0f, 2f * er, 2f * er, 180f, 90f);
            path.CloseFigure();
            return path;
        }

        private GraphicsPath BuildRoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 1f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void RenderLayeredNotch(Point clientMouse, bool effectiveBrowserHide)
        {
            hitZones.Clear();
            isSurfaceCleared = false;

            NotchTheme th = themes[themeIndex];
            float cx = canvasW * 0.5f;
            float w = Math.Max(Px(80), Math.Min(canvasW - Px(34), curW));
            float h = Math.Max(Px(5), Math.Min(canvasH - Px(14), curH));

            using (Graphics g = Graphics.FromImage(surfaceBmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // Omit outer shadow in Mini-Peek Strip mode (h <= 10px) so pixels below y=6px stay 100% alpha=0 click-through for browser tabs!
                if (h > Px(10))
                {
                    for (int layer = 3; layer >= 1; layer--)
                    {
                        int a = (4 - layer) * 10;
                        using (GraphicsPath shadowPath = BuildNotchPath(cx, w, h, layer * Px(1.8f)))
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(a, th.Accent.R / 3, th.Accent.G / 3, th.Accent.B / 3)))
                        {
                            g.FillPath(sb, shadowPath);
                        }
                    }
                }

                // Main Notch Body
                using (GraphicsPath mainPath = BuildNotchPath(cx, w, h, 0f))
                {
                    using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                        new PointF(cx, 0f), new PointF(cx, h + 1f), th.BgTop, th.BgBottom))
                    {
                        g.FillPath(bgBrush, mainPath);
                    }

                    // Clip interior contents cleanly to the notch silhouette!
                    Region oldClip = g.Clip;
                    g.SetClip(mainPath, CombineMode.Intersect);

                    if (h <= Px(11))
                    {
                        // Cute glowing pastel center indicator line on the Mini-Peek Strip!
                        float pillW = Math.Min(w * 0.46f, Px(44));
                        RectangleF handlePill = new RectangleF(cx - pillW * 0.5f, h * 0.5f - Px(1.1f), pillW, Px(2.2f));
                        using (GraphicsPath hp = BuildRoundRect(handlePill, Px(1.1f)))
                        using (SolidBrush hb = new SolidBrush(th.Accent))
                        {
                            g.FillPath(hb, hp);
                        }
                    }
                    else if (h > Px(14))
                    {
                        if (expandBlend < 0.35f)
                        {
                            DrawCompactOrHoverContent(g, th, cx, w, h, clientMouse);
                        }
                        if (expandBlend > 0.12f)
                        {
                            DrawExpandedDashboard(g, th, cx, w, h, expandBlend, clientMouse);
                        }
                    }

                    g.Clip = oldClip;

                    // Cute pastel inner/rim glow border along curved sides & bottom (tints dynamically on Hardware Status Events!)
                    Color rimCol = (hwEventTimer > 0f)
                        ? Color.FromArgb(220, activeHwEventColor.R, activeHwEventColor.G, activeHwEventColor.B)
                        : th.BorderGlow;
                    using (Pen rimPen = new Pen(rimCol, Px(hwEventTimer > 0f ? 1.7f : 1.4f)))
                    {
                        g.DrawPath(rimPen, mainPath);
                    }
                    // Hide top y=0 seam so it blends seamlessly into screen bezel
                    using (Pen topSeam = new Pen(th.BgTop, Px(2.2f)))
                    {
                        g.DrawLine(topSeam, cx - w * 0.5f - Px(12), 0f, cx + w * 0.5f + Px(12), 0f);
                    }
                }

                // Draw floating hearts / sparkles / zZz (can float slightly outside/inside!)
                DrawParticles(g);
            }

            PushBitmapToLayeredWindow(surfaceBmp);
        }

        // v1.12.14 RAM fix: refresh cached compact clock strings at most once a minute
        // (key includes langIndex so a language switch re-formats immediately).
        private void RefreshCompactClockCache()
        {
            DateTime now = DateTime.Now;
            long key = (now.Ticks / TimeSpan.TicksPerMinute) * 4 + langIndex;
            if (key == cachedCompactClockKey) return;
            cachedCompactClockKey = key;
            cachedCompactTimeText = now.ToString("HH:mm");
            cachedCompactDateText = now.ToString("ddd, d MMM yyyy", compactCultures[langIndex]);
        }

        private string GetCompactDateString()
        {
            RefreshCompactClockCache();
            return cachedCompactDateText;
        }

        private void DrawCompactOrHoverContent(Graphics g, NotchTheme th, float cx, float w, float h, Point clientMouse)
        {
            float alphaFactor = Math.Max(0f, Math.Min(1f, 1f - expandBlend * 2.8f));
            if (alphaFactor <= 0.02f) return;

            float left = cx - w * 0.5f;
            float right = cx + w * 0.5f;
            float midY = h * 0.52f;

            // Dynamic Island Hardware Event HUD Toast (Charging Plug/Unplug, Wi-Fi Connect/Disconnect, Bluetooth Connect/Disconnect)
            if (hwEventTimer > 0f && !isExpanded && w > Px(270))
            {
                DrawHardwareEventToastCompact(g, th, left, right, w, h, clientMouse, alphaFactor);
                return;
            }

            // Left: Cute peeking mascot face!
            float petX = left + Px(28);
            float petY = midY + Px(2);
            DrawKawaiiMascot(g, petX, petY, Px(13.5f), clientMouse, alphaFactor);

            // Center-Left: Live Clock + calendar date under it (v1.12.6)
            RefreshCompactClockCache(); // v1.12.14: cached strings, re-formatted ≤1×/minute
            string timeStr = cachedCompactTimeText;
            { Font timeFont = UiFont(10.2f, FontStyle.Bold);
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alphaFactor)))
            {
                SizeF ts = g.MeasureString(timeStr, timeFont);
                float tx = left + Px(52);
                float timeY = midY - ts.Height * 0.5f - Px(6f);
                g.DrawString(timeStr, timeFont, tb, tx, timeY);
                float dateW = 0f;
                { Font dateFont = UiFont(7.2f, FontStyle.Regular);
                using (SolidBrush db = new SolidBrush(WithAlpha(th.TextSecondary, alphaFactor * 0.92f)))
                {
                    string compactDateText = GetCompactDateString();
                    dateW = g.MeasureString(compactDateText, dateFont).Width;
                    g.DrawString(compactDateText, dateFont, db, tx + Px(1f), timeY + ts.Height + Px(1f));
                } }
                // Right edge of the wider of clock/date — lyric pill starts after this (v1.12.15)
                float clockBlockRight = tx + Math.Max(ts.Width, dateW + Px(1f));

                if (isHovering && !isExpanded && w > Px(275))
                {
                    // Hover Peek badge: show Now-Playing song pill ONLY if actively playing, otherwise localized "Click me ♥"
                    string npTitle = nowPlayingTitle;
                    string hint = (!string.IsNullOrEmpty(npTitle) && IsAudioCurrentlyPlaying())
                        ? ("♪ " + npTitle)
                        : L("Klik aku ♥", "Click me ♥", "クリック ♥", "클릭해줘 ♥");
                    { Font hf = UiFont(8.2f, FontStyle.Bold);
                    {
                        SizeF hs = g.MeasureString(hint, hf);
                        // v1.12.16: cap by the date-aware clock block right, not clock width (hover pill anchored right could overlap the date)
                        float maxPillW = Math.Max(Px(80), right - (clockBlockRight + Px(14)) - Px(14));
                        float pillW = Math.Min(maxPillW, hs.Width + Px(14));
                        RectangleF pill = new RectangleF(right - pillW - Px(14), midY - Px(11), pillW, Px(22));
                        using (GraphicsPath pp = BuildRoundRect(pill, Px(11)))
                        using (SolidBrush pb = new SolidBrush(WithAlpha(th.AccentSoft, alphaFactor)))
                        using (SolidBrush hb = new SolidBrush(WithAlpha(th.Accent, alphaFactor)))
                        {
                            g.FillPath(pb, pp);
                            StringFormat hFmt = fmtCenterCenterEllipsisNoWrap;
                            RectangleF txtPad = new RectangleF(pill.X + Px(5), pill.Y, pill.Width - Px(10), pill.Height);
                            g.DrawString(hint, hf, hb, txtPad, hFmt);
                        }
                    } }
                }
                else if (pomoRunning)
                {
                    // Pomodoro mini pill on compact notch with cute vector tomato!
                    string pStr = string.Format("{0:00}:{1:00}", pomoRemainSec / 60, pomoRemainSec % 60);
                    { Font pf = UiFont(8.5f, FontStyle.Bold);
                    {
                        SizeF ps = g.MeasureString(pStr, pf);
                        float pillW = ps.Width + Px(26);
                        RectangleF pill = new RectangleF(right - pillW - Px(16), midY - Px(10.5f), pillW, Px(21));
                        using (GraphicsPath pp = BuildRoundRect(pill, Px(10)))
                        using (SolidBrush pb = new SolidBrush(WithAlpha(th.AccentSoft, alphaFactor)))
                        using (SolidBrush fb = new SolidBrush(WithAlpha(th.Accent, alphaFactor)))
                        {
                            g.FillPath(pb, pp);
                            DrawTomatoVector(g, pill.X + Px(11), pill.Y + pill.Height * 0.52f, Px(4.8f), alphaFactor);
                            g.DrawString(pStr, pf, fb, pill.X + Px(20), pill.Y + (pill.Height - ps.Height) * 0.5f);
                        }
                    } }
                }
                else if (HasActiveCompactMiniLyric() && w > Px(295))
                {
                    // Live Synced Mini-Lyric Bar on Compact Notch + Dancing Equalizer on Right!
                    float eqRight = right - Px(14);
                    DrawMiniEqualizer(g, eqRight - Px(24), midY, Px(22), Px(13), th.Accent, alphaFactor);

                    float pillLeft = clockBlockRight + Px(8);
                    float pillRight = eqRight - Px(30);
                    float pillW = Math.Max(Px(60), pillRight - pillLeft);
                    RectangleF pill = new RectangleF(pillLeft, midY - Px(10.5f), pillW, Px(21));

                    using (GraphicsPath pp = BuildRoundRect(pill, Px(10)))
                    using (SolidBrush pb = new SolidBrush(WithAlpha(th.AccentSoft, alphaFactor * 0.85f)))
                    {
                        g.FillPath(pb, pp);
                    }

                    float ease = 1f - (float)Math.Pow(1f - Math.Max(0f, Math.Min(1f, lyricSlideAnim)), 3.0);
                    float yOff = (1f - ease) * Px(6.5f);
                    float lineAlpha = alphaFactor * (0.35f + 0.65f * ease);
                    string miniLine = "♫ " + currentLyricText;

                    RectangleF clipBox = new RectangleF(pill.X + Px(7), pill.Y, pill.Width - Px(14), pill.Height);
                    Region prevClip = g.Clip;
                    g.SetClip(clipBox, CombineMode.Intersect);
                    { Font lf = UiFont(8.0f, FontStyle.Bold);
                    using (SolidBrush lb = new SolidBrush(WithAlpha(th.Accent, lineAlpha)))
                    {
                        SizeF ls = g.MeasureString(miniLine, lf);
                        float ly = pill.Y + (pill.Height - ls.Height) * 0.5f + yOff;
                        if (ls.Width <= clipBox.Width + Px(2))
                        {
                            float lx = clipBox.X + (clipBox.Width - ls.Width) * 0.5f;
                            g.DrawString(miniLine, lf, lb, lx, ly);
                        }
                        else
                        {
                            float scrollWait = Math.Max(0f, lyricMarqueeTimer - 0.85f);
                            string loopStr = miniLine + "     •     ";
                            float unitW = Math.Max(Px(40), g.MeasureString(loopStr, lf).Width);
                            float scrollX = (scrollWait * Px(28f)) % unitW;
                            g.DrawString(loopStr + miniLine, lf, lb, clipBox.X - scrollX, ly);
                        }
                    } }
                    g.Clip = prevClip;
                }
                else if (droppedFiles.Count > 0)
                {
                    // Temporary dropped files badge on compact notch!
                    string fStr = droppedFiles.Count + L(" File", " Files", " 個", "개");
                    { Font ff = UiFont(8.3f, FontStyle.Bold);
                    {
                        SizeF fs = g.MeasureString(fStr, ff);
                        float pillW = fs.Width + Px(26);
                        RectangleF pill = new RectangleF(right - pillW - Px(16), midY - Px(10.5f), pillW, Px(21));
                        using (GraphicsPath pp = BuildRoundRect(pill, Px(10)))
                        using (SolidBrush pb = new SolidBrush(WithAlpha(th.AccentSoft, alphaFactor)))
                        using (SolidBrush fb = new SolidBrush(WithAlpha(th.Accent, alphaFactor)))
                        {
                            g.FillPath(pb, pp);
                            DrawFolderVector(g, pill.X + Px(11.5f), pill.Y + pill.Height * 0.52f, Px(5.2f), th.Accent, alphaFactor);
                            g.DrawString(fStr, ff, fb, pill.X + Px(20), pill.Y + (pill.Height - fs.Height) * 0.5f);
                        }
                    } }
                }
                else
                {
                    // Cute animated mini equalizer bars + pastel heart on right
                    float eqRight = right - Px(18);
                    if (weatherReady)
                    {
                        // Live weather temp (v1.12.12) left of the equalizer on the compact notch
                        string weatherTxt = GetWeatherSymbolText() + " " + Math.Round(weatherTempC).ToString("0") + "°";
                        { Font wf = UiFont(8.5f, FontStyle.Bold);
                        using (SolidBrush wb = new SolidBrush(WithAlpha(th.TextSecondary, alphaFactor)))
                        {
                            SizeF ws = g.MeasureString(weatherTxt, wf);
                            g.DrawString(weatherTxt, wf, wb, eqRight - Px(30) - ws.Width - Px(7), midY - Px(6));
                        } }
                    }
                    DrawMiniEqualizer(g, eqRight - Px(30), midY, Px(24), Px(14), th.Accent, alphaFactor);

                    float heartPulse = 1f + 0.14f * (float)Math.Sin(animTime * 4.2f);
                    using (Font heartF = new Font("Segoe UI Symbol", 8.5f * heartPulse, FontStyle.Regular))
                    using (SolidBrush hb = new SolidBrush(WithAlpha(th.Accent, alphaFactor)))
                    {
                        g.DrawString("♥", heartF, hb, eqRight - Px(4), midY - Px(8));
                    }
                }
            } }
        }

        private void DrawExpandedDashboard(Graphics g, NotchTheme th, float cx, float w, float h, float alpha, Point clientMouse)
        {
            float left = cx - w * 0.5f + Px(16);
            float right = cx + w * 0.5f - Px(16);
            float innerW = right - left;

            // --- HEADER: Interactive Kawaii Pet Playground + Speech Bubble + Quick Top Icons ---
            RectangleF petBox = new RectangleF(left, Px(12), Px(64), Px(64));
            hitZones.Add(new HitZone("pet", petBox));
            bool petHover = (hoveredZoneId == "pet");

            using (GraphicsPath petBg = BuildRoundRect(petBox, Px(16)))
            using (SolidBrush pb = new SolidBrush(WithAlpha(petHover ? th.CardHover : th.AccentSoft, alpha)))
            using (Pen pp = new Pen(WithAlpha(th.Accent, alpha * (petHover ? 0.85f : 0.35f)), Px(1.2f)))
            {
                g.FillPath(pb, petBg);
                g.DrawPath(pp, petBg);
            }

            DrawKawaiiMascot(g, petBox.X + petBox.Width * 0.5f, petBox.Y + petBox.Height * 0.55f, Px(22f), clientMouse, alpha);

            // Top-right mini round action buttons: (OTA Update badge if available), Lang, Pet Switch, Theme, Pin, Close
            float btnSize = Px(24);
            float btnGap = Px(4);
            string[] topIds = (otaUpdateAvailable || otaIsDownloading)
                ? new string[] { "btn_close", "btn_pin", "btn_theme", "btn_pet_switch", "btn_lang", "btn_ota" }
                : new string[] { "btn_close", "btn_pin", "btn_theme", "btn_pet_switch", "btn_lang" };
            float curBtnRight = right;
            for (int i = 0; i < topIds.Length; i++)
            {
                float bw = (topIds[i] == "btn_ota") ? Px(44) : ((topIds[i] == "btn_lang") ? Px(28) : btnSize);
                RectangleF br = new RectangleF(curBtnRight - bw, Px(12), bw, btnSize);
                hitZones.Add(new HitZone(topIds[i], br));
                bool activePin = (topIds[i] == "btn_pin" && isPinned) || (topIds[i] == "btn_ota");
                DrawTopVectorPill(g, th, br, topIds[i], hoveredZoneId == topIds[i] || activePin, alpha);
                curBtnRight -= (bw + btnGap);
            }

            // Localized Pet Title + Affection Level Hearts
            string[] locMascots =
            {
                L("Mochi Cat", "Mochi Cat", "もちネコ", "모찌 고양이"),
                L("Sakura Bunny", "Sakura Bunny", "さくらウサギ", "사쿠라 토끼"),
                L("Boba Bear", "Boba Bear", "ボバクマ", "보바 곰돌이"),
                L("Matcha Frog", "Matcha Frog", "抹茶カエル", "말차 개구리")
            };
            string petDisplayName = locMascots[mascotIndex];
            float infoLeft = petBox.Right + Px(10);
            using (SolidBrush nb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            using (SolidBrush ab = new SolidBrush(WithAlpha(th.Accent, alpha)))
            using (SolidBrush cb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
            {
                g.DrawString(petDisplayName, fontPetName, nb, infoLeft, Px(12));
                SizeF ns = g.MeasureString(petDisplayName, fontPetName);
                string lvlStr = "♥ Lv." + affectionLevel;
                float lvlX = infoLeft + ns.Width + Px(4);
                g.DrawString(lvlStr, fontPetLevel, ab, lvlX, Px(14));
                // Live wall clock with seconds in the expanded header (v1.12.7).
                // v1.12.8: never overlap the top-right button row (the OTA badge extends that row
                // leftwards): draw HH:mm:ss only if it fits before the buttons, else the shorter
                // HH:mm, else skip the clock entirely (the OTA badge takes priority).
                float buttonsTotalWCalc = 0f;
                foreach (string tid in topIds)
                {
                    float bw = (tid == "btn_ota") ? Px(44) : ((tid == "btn_lang") ? Px(28) : btnSize);
                    buttonsTotalWCalc += bw + btnGap;
                }
                if (topIds.Length > 0) buttonsTotalWCalc -= btnGap;
                float buttonsLeft = right - buttonsTotalWCalc;
                SizeF ls = g.MeasureString(lvlStr, fontPetLevel);
                float clockX = lvlX + ls.Width + Px(10);
                string clockStr = DateTime.Now.ToString("HH:mm:ss");
                SizeF cs = g.MeasureString(clockStr, fontPetLevel);
                if (clockX + cs.Width > buttonsLeft - Px(8))
                {
                    clockStr = DateTime.Now.ToString("HH:mm");
                    cs = g.MeasureString(clockStr, fontPetLevel);
                }
                if (clockX + cs.Width <= buttonsLeft - Px(8))
                    g.DrawString(clockStr, fontPetLevel, cb, clockX, Px(14));
            }

            // Cute Speech Bubble (or Live Hardware Event Banner when a Charging / Wi-Fi / Bluetooth event fires while expanded!)
            float bubbleW = Math.Max(Px(100), right - infoLeft);
            RectangleF bubbleRect = new RectangleF(infoLeft, Px(39), bubbleW, Px(37));
            hitZones.Add(new HitZone("speech", bubbleRect));
            if (hwEventTimer > 0f && activeHwEventKind != HardwareEventKind.None)
            {
                using (GraphicsPath bp = BuildRoundRect(bubbleRect, Px(11)))
                using (SolidBrush bb = new SolidBrush(WithAlpha(Color.FromArgb(44, activeHwEventColor.R, activeHwEventColor.G, activeHwEventColor.B), alpha)))
                using (Pen bpen = new Pen(WithAlpha(activeHwEventColor, alpha * 0.78f), Px(1.3f)))
                {
                    g.FillPath(bb, bp);
                    g.DrawPath(bpen, bp);
                }
                DrawHardwareEventVectorIcon(g, activeHwEventKind, bubbleRect.X + Px(20), bubbleRect.Y + bubbleRect.Height * 0.5f, Px(12.5f), activeHwEventColor, hwEventElapsed, alpha);
                { Font tf = UiFont(8.1f, FontStyle.Bold);
                { Font sf = UiFont(7.1f, FontStyle.Regular);
                using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(activeHwEventColor, alpha)))
                {
                    StringFormat el = fmtNearTopEllipsisNoWrap;
                    float tx = bubbleRect.X + Px(38);
                    float tw = Math.Max(Px(40), bubbleRect.Right - tx - Px(8));
                    g.DrawString(activeHwEventTitle, tf, tb, new RectangleF(tx, bubbleRect.Y + Px(4), tw, Px(15)), el);
                    g.DrawString(activeHwEventSub, sf, sb, new RectangleF(tx, bubbleRect.Y + Px(19), tw, Px(14)), el);
                } } }
            }
            else
            {
                using (GraphicsPath bp = BuildRoundRect(bubbleRect, Px(11)))
                using (SolidBrush bb = new SolidBrush(WithAlpha(hoveredZoneId == "speech" ? th.CardHover : th.CardBg, alpha)))
                using (Pen bpen = new Pen(WithAlpha(th.Accent, alpha * 0.30f), Px(1f)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                {
                    g.FillPath(bb, bp);
                    g.DrawPath(bpen, bp);
                    StringFormat fmt = fmtNearCenterEllipsis;
                    RectangleF textPad = new RectangleF(bubbleRect.X + Px(9), bubbleRect.Y + Px(2), bubbleRect.Width - Px(16), bubbleRect.Height - Px(4));
                    g.DrawString(speechText, fontSpeech, sb, textPad, fmt);
                }
            }

            // Snack flying animation when feeding! (colorful vector strawberry or dango!)
            if (snackAnimTimer > 0f)
            {
                float t = 1f - (snackAnimTimer / 1.3f);
                float sx = infoLeft + Px(40) * (1f - t) + (petBox.X + petBox.Width * 0.5f - infoLeft) * t;
                float sy = Px(52) - (float)Math.Sin(t * Math.PI) * Px(22);
                if (snackType == 0)
                    DrawStrawberryVector(g, sx, sy, Px(7.5f), alpha);
                else
                    DrawDangoVector(g, sx, sy, Px(7.5f), alpha);
            }

            // --- TAB BAR (6 Cute Localized Tabs: Music, Synced Lyrics, File Drop, Focus, Calendar, System) ---
            float tabY = Px(84);
            float tabH = Px(26);
            string fileTabTitle = droppedFiles.Count > 0
                ? L("• File (" + droppedFiles.Count + ")", "• Files (" + droppedFiles.Count + ")", "• ファイル(" + droppedFiles.Count + ")", "• 파일 (" + droppedFiles.Count + ")")
                : L("• Drop File", "• File Drop", "• ファイル", "• 파일");
            int todayPendingCal = CountPendingActivitiesForDate(DateTime.Today);
            string calTabTitle = todayPendingCal > 0
                ? L("✦ Agenda(" + todayPendingCal + ")", "✦ Plan(" + todayPendingCal + ")", "✦ 予定(" + todayPendingCal + ")", "✦ 일정(" + todayPendingCal + ")")
                : L("✦ Agenda", "✦ Calendar", "✦ カレンダー", "✦ 일정");
            string[] tabTitles =
            {
                L("♪ Musik", "♪ Music", "♪ 音楽", "♪ 음악"),
                L("♫ Lirik", "♫ Lyrics", "♫ 歌詞", "♫ 가사"),
                fileTabTitle,
                L("♥ Fokus", "♥ Focus", "♥ 集中", "♥ 집중"),
                calTabTitle,
                L("• Sistem", "• System", "• システム", "• 시스템")
            };
            float tabGap = Px(3.5f);
            float tabW = (innerW - tabGap * 5f) / 6f;

            // Sliding selection pill (glides smoothly to the active tab, no bounce; stretches slightly with velocity like liquid)
            RectangleF pillRect = (tabPillX >= 0f && tabPillW > 1f)
                ? new RectangleF(tabPillX, tabY, Math.Max(Px(10), tabPillW), tabH)
                : new RectangleF(left + activeTab * (tabW + tabGap), tabY, tabW, tabH);
            float pillStretch = Math.Min(Px(9), Math.Abs(tabPillVelX) * 0.55f);
            pillRect = new RectangleF(pillRect.X - pillStretch * 0.5f, tabY, pillRect.Width + pillStretch, tabH);
            using (GraphicsPath pp = BuildRoundRect(pillRect, Px(12)))
            using (SolidBrush pb = new SolidBrush(WithAlpha(th.Accent, alpha * 0.92f)))
            using (Pen ppen = new Pen(WithAlpha(th.Accent, alpha * 0.35f), Px(1f)))
            {
                g.FillPath(pb, pp);
                g.DrawPath(ppen, pp);
            }

            for (int i = 0; i < 6; i++)
            {
                RectangleF tr = new RectangleF(left + i * (tabW + tabGap), tabY, tabW, tabH);
                string tid = "tab_" + i;
                hitZones.Add(new HitZone(tid, tr));
                bool isHov = (hoveredZoneId == tid);

                float overlapW = Math.Min(tr.Right, pillRect.Right) - Math.Max(tr.X, pillRect.X);
                float cover = Math.Max(0f, Math.Min(1f, overlapW / Math.Max(1f, tabW)));
                Color tabBg = (isHov && cover < 0.5f) ? th.CardHover : th.CardBg;
                Color tabFg = LerpColor(th.TextPrimary, Color.FromArgb(24, 16, 28), cover);

                using (GraphicsPath tp = BuildRoundRect(tr, Px(12)))
                using (SolidBrush tb = new SolidBrush(WithAlpha(tabBg, alpha * (1f - cover * 0.85f))))
                using (SolidBrush txtB = new SolidBrush(WithAlpha(tabFg, alpha)))
                {
                    g.FillPath(tb, tp);
                    StringFormat cfmt = fmtCenterCenterEllipsisNoWrap;
                    g.DrawString(tabTitles[i], fontTabBar, txtB, tr, cfmt);
                }
            }

            // --- ACTIVE TAB CONTENT AREA (Dynamic Island morph: outgoing slides/fades/scales out, incoming springs in) ---
            RectangleF contentRect = new RectangleF(left, Px(117), innerW, Px(99));
            if (outgoingTab >= 0 && outgoingTab != activeTab && tabTransitionT < 1f)
            {
                float t = Math.Max(0f, Math.Min(1f, tabTransitionT));
                // v1.12.3 smoother motion: easeInOutCubic (gentle start AND gentle landing) instead of easeOutCubic
                float ease = (t < 0.5f)
                    ? 4f * t * t * t
                    : 1f - (float)Math.Pow(-2f * t + 2f, 3) / 2f;
                float fadeIn = t * t * (3f - 2f * t); // smoothstep for opacity crossfade

                // Outgoing tab first (directional slide + shrink); its hit zones are discarded afterwards
                int zoneMark = hitZones.Count;
                DrawTabContentTransformed(g, th, outgoingTab, contentRect, alpha * (1f - fadeIn),
                    -tabTransitionDir * ease * Px(16), -ease * Px(3), 1f - 0.025f * ease);
                if (hitZones.Count > zoneMark)
                    hitZones.RemoveRange(zoneMark, hitZones.Count - zoneMark);

                // Incoming tab slides in from the travel direction, rising + settling to full size
                DrawTabContentTransformed(g, th, activeTab, contentRect, alpha * fadeIn,
                    tabTransitionDir * (1f - ease) * Px(16), (1f - ease) * Px(5), 0.97f + 0.03f * ease);
            }
            else
            {
                DrawTabContent(g, th, activeTab, contentRect, alpha);
            }
        }

        private void DrawTabContent(Graphics g, NotchTheme th, int tab, RectangleF area, float alpha)
        {
            if (tab == TabMusic)
                DrawMusicAndSnacksTab(g, th, area, alpha);
            else if (tab == TabLyrics)
                DrawLyricsTab(g, th, area, alpha);
            else if (tab == TabFiles)
                DrawFileShelfTab(g, th, area, alpha);
            else if (tab == TabFocus)
                DrawPomodoroTab(g, th, area, alpha);
            else if (tab == TabCalendar)
                DrawCalendarTab(g, th, area, alpha);
            else
                DrawSystemStatsTab(g, th, area, alpha);
        }

        private void DrawTabContentTransformed(Graphics g, NotchTheme th, int tab, RectangleF area, float alpha, float offX, float offY, float scale)
        {
            GraphicsState st = g.Save();
            try
            {
                if (Math.Abs(offX) > 0.01f || Math.Abs(offY) > 0.01f)
                    g.TranslateTransform(offX, offY);
                if (Math.Abs(scale - 1f) > 0.001f)
                {
                    float ccx = area.X + area.Width * 0.5f;
                    float ccy = area.Y + area.Height * 0.5f;
                    g.TranslateTransform(ccx, ccy);
                    g.ScaleTransform(scale, scale);
                    g.TranslateTransform(-ccx, -ccy);
                }
                DrawTabContent(g, th, tab, area, alpha);
            }
            finally
            {
                g.Restore(st);
            }
        }

        private void DrawLyricsTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            // Top Toolbar: Song clock + Sync status + Offset (-0.5s / +0.5s) + Compact Mini-Lyric toggle + Retry
            float barH = Px(21);
            float curRight = area.Right;
            float gap = Px(3.5f);

            RectangleF retryR = new RectangleF(curRight - Px(22), area.Y, Px(22), barH);
            hitZones.Add(new HitZone("lyric_retry", retryR));
            DrawActionButton(g, th, retryR, "↻", hoveredZoneId == "lyric_retry", false, alpha, 8.0f);
            curRight = retryR.X - gap;

            string miniLabel = showCompactLyrics
                ? L("Mini:ON", "Mini:ON", "ミニ:ON", "미니:ON")
                : L("Mini:OFF", "Mini:OFF", "ミニ:OFF", "미니:OFF");
            RectangleF miniR = new RectangleF(curRight - Px(50), area.Y, Px(50), barH);
            hitZones.Add(new HitZone("lyric_mini_toggle", miniR));
            DrawActionButton(g, th, miniR, miniLabel, hoveredZoneId == "lyric_mini_toggle", showCompactLyrics, alpha, 6.9f);
            curRight = miniR.X - gap;

            bool hasRomaAvailable;
            lock (lyricsLock)
            {
                hasRomaAvailable = (activeRomaLyricsList.Count > 0);
            }
            if (hasRomaAvailable)
            {
                RectangleF romaR = new RectangleF(curRight - Px(38), area.Y, Px(38), barH);
                hitZones.Add(new HitZone("lyric_roma_toggle", romaR));
                DrawActionButton(g, th, romaR, "Roma", hoveredZoneId == "lyric_roma_toggle", preferRomanizedLyrics, alpha, 6.9f);
                curRight = romaR.X - gap;
            }

            RectangleF plusR = new RectangleF(curRight - Px(32), area.Y, Px(32), barH);
            hitZones.Add(new HitZone("lyric_plus", plusR));
            DrawActionButton(g, th, plusR, "+0.5s", hoveredZoneId == "lyric_plus", false, alpha, 6.8f);
            curRight = plusR.X - gap;

            RectangleF minusR = new RectangleF(curRight - Px(32), area.Y, Px(32), barH);
            hitZones.Add(new HitZone("lyric_minus", minusR));
            DrawActionButton(g, th, minusR, "-0.5s", hoveredZoneId == "lyric_minus", false, alpha, 6.8f);
            curRight = minusR.X - gap;

            if (Math.Abs(lyricOffsetSec) >= 0.05)
            {
                string offTxt = FormatSignedOffset(lyricOffsetSec);
                RectangleF offR = new RectangleF(curRight - Px(36), area.Y, Px(36), barH);
                hitZones.Add(new HitZone("lyric_reset", offR));
                DrawActionButton(g, th, offR, offTxt, hoveredZoneId == "lyric_reset", true, alpha, 6.8f);
                curRight = offR.X - gap;
            }

            // Left status header: Track time + [Source] + title
            string curTitle = nowPlayingTitle;
            string headerInfo;
            if (string.IsNullOrEmpty(curTitle))
            {
                headerInfo = L("♫ Lirik Sinkron (LRCLIB • NetEase • KuGou)", "♫ Synced Lyrics (LRCLIB • NetEase • KuGou)", "♫ 同期歌詞 (LRCLIB • NetEase • KuGou)", "♫ 싱크 가사 (LRCLIB • NetEase • KuGou)");
            }
            else
            {
                string timeBadge = FormatMmSs(liveDisplayPosSec);
                if (liveDisplayDurSec > 1.0)
                    timeBadge += "/" + FormatMmSs(liveDisplayDurSec);
                string srcTag = string.IsNullOrEmpty(lyricsSourceName) ? "" : (" [" + lyricsSourceName + "]");
                headerInfo = "♫ " + timeBadge + srcTag + " • " + curTitle;
            }

            float hdrMaxW = Math.Max(Px(50), curRight - area.X - Px(4));
            { Font hf = UiFont(7.6f, FontStyle.Bold);
            using (SolidBrush hb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
            {
                StringFormat hFmt = fmtNearCenterEllipsisNoWrap;
                g.DrawString(headerInfo, hf, hb, new RectangleF(area.X + Px(2), area.Y, hdrMaxW, barH), hFmt);
            } }

            // Main Karaoke Stage Card
            RectangleF stage = new RectangleF(area.X, area.Y + Px(25), area.Width, area.Height - Px(25));
            using (GraphicsPath sp = BuildRoundRect(stage, Px(14)))
            using (SolidBrush sb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            using (Pen borderP = new Pen(WithAlpha(th.Accent, alpha * 0.25f), Px(1f)))
            {
                g.FillPath(sb, sp);
                g.DrawPath(borderP, sp);
            }

            int totalLines;
            lock (lyricsLock)
            {
                totalLines = activeLyricsList.Count;
            }

            StringFormat centerFmt = fmtCenterCenterEllipsisNoWrap;

            if (string.IsNullOrEmpty(curTitle))
            {
                { Font mf = UiFont(8.4f, FontStyle.Bold);
                { Font sf = UiFont(7.3f, FontStyle.Regular);
                using (SolidBrush mb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush subB = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    g.DrawString(L(
                        "Putar lagu di Spotify, YouTube, atau Browser~ ♫",
                        "Play a song on Spotify, YouTube, or Browser~ ♫",
                        "SpotifyやYouTubeで曲を再生してね~ ♫",
                        "Spotify나 YouTube에서 음악을 재생해 보세요~ ♫"),
                        mf, mb, new RectangleF(stage.X + Px(10), stage.Y + Px(14), stage.Width - Px(20), Px(22)), centerFmt);
                    g.DrawString(L(
                        "Lirik akan otomatis dicari & bergerak sinkron mengikuti lagu ♥",
                        "Lyrics will automatically load & sync in real-time with your song ♥",
                        "歌詞を自動取得して曲に合わせてリアルタイム同期するよ ♥",
                        "가사를 자동으로 찾아 노래에 맞춰 실시간으로 보여줄게요 ♥"),
                        sf, subB, new RectangleF(stage.X + Px(10), stage.Y + Px(38), stage.Width - Px(20), Px(20)), centerFmt);
                } } }
                return;
            }

            if (lyricsIsFetching)
            {
                string dots = new string('.', 1 + ((int)(animTime * 3.5f) % 3));
                { Font mf = UiFont(8.5f, FontStyle.Bold);
                using (SolidBrush mb = new SolidBrush(WithAlpha(th.Accent, alpha)))
                {
                    g.DrawString(L(
                        "♫ Mencari lirik sinkron" + dots,
                        "♫ Searching synced lyrics" + dots,
                        "♫ 同期歌詞を検索中" + dots,
                        "♫ 싱크 가사 검색 중" + dots),
                        mf, mb, stage, centerFmt);
                } }
                return;
            }

            if (lyricsIsInstrumental)
            {
                { Font mf = UiFont(8.6f, FontStyle.Bold);
                using (SolidBrush mb = new SolidBrush(WithAlpha(th.Accent, alpha)))
                {
                    g.DrawString(L(
                        "♪ Lagu Instrumental (Tanpa Vokal) ♪",
                        "♪ Instrumental Track (No Vocals) ♪",
                        "♪ インストゥルメンタル曲 (歌詞なし) ♪",
                        "♪ 연주곡 (가사 없음) ♪"),
                        mf, mb, stage, centerFmt);
                } }
                return;
            }

            if (lyricsNotFound || totalLines == 0)
            {
                { Font mf = UiFont(8.2f, FontStyle.Bold);
                { Font sf = UiFont(7.2f, FontStyle.Regular);
                using (SolidBrush mb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush subB = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    g.DrawString(L(
                        "Lirik belum ditemukan untuk judul ini~",
                        "Synced lyrics not found for this title~",
                        "この曲の歌詞が見つからなかったよ~",
                        "이 곡의 가사를 아직 찾지 못했어요~"),
                        mf, mb, new RectangleF(stage.X + Px(10), stage.Y + Px(15), stage.Width - Px(20), Px(20)), centerFmt);
                    g.DrawString(L(
                        "Klik tombol ↻ di kanan atas untuk coba cari ulang ♪",
                        "Click ↻ at top-right to retry searching ♪",
                        "右上の ↻ ボタンで再検索できるよ ♪",
                        "오른쪽 위 ↻ 버튼으로 다시 검색해 보세요 ♪"),
                        sf, subB, new RectangleF(stage.X + Px(10), stage.Y + Px(38), stage.Width - Px(20), Px(18)), centerFmt);
                } } }
                return;
            }

            // 3-Line Smooth Karaoke Stage (Previous Line / Highlighted Active Line / Upcoming Next Line)
            float easeSlide = 1f - (float)Math.Pow(1f - Math.Max(0f, Math.Min(1f, lyricSlideAnim)), 3.0);
            float slideOffsetPx = (1f - easeSlide) * Px(9f);

            Region oldStageClip = g.Clip;
            g.SetClip(stage, CombineMode.Intersect);

            // Subtle glowing highlight pill behind the active center lyric line
            RectangleF activePill = new RectangleF(stage.X + Px(8), stage.Y + Px(24), stage.Width - Px(16), Px(26));
            using (GraphicsPath ap = BuildRoundRect(activePill, Px(10)))
            using (SolidBrush ab = new SolidBrush(WithAlpha(th.AccentSoft, alpha * 0.55f)))
            {
                g.FillPath(ab, ap);
            }

            float innerPadX = stage.X + Px(14);
            float innerPadW = stage.Width - Px(28);

            // 1. Top line: Original Japanese/Korean line when Roma mode is ON, otherwise previous lyric line
            string topStageLine = !string.IsNullOrEmpty(currentOrigSubText) ? currentOrigSubText : prevLyricText;
            if (!string.IsNullOrEmpty(topStageLine))
            {
                float topAlpha = !string.IsNullOrEmpty(currentOrigSubText) ? 0.72f : 0.44f;
                { Font pf = UiFont(7.5f, FontStyle.Regular);
                using (SolidBrush pb = new SolidBrush(WithAlpha(th.TextSecondary, alpha * topAlpha)))
                {
                    RectangleF prevR = new RectangleF(innerPadX, stage.Y + Px(4) + slideOffsetPx * 0.5f, innerPadW, Px(18));
                    g.DrawString(topStageLine, pf, pb, prevR, centerFmt);
                } }
            }

            // 2. Active synced lyric line (center, bold glowing accent/primary, auto-scrolls if extra long!)
            string activeDisp = string.IsNullOrEmpty(currentLyricText) ? "♪ • • • ♪" : currentLyricText;
            RectangleF curClip = new RectangleF(innerPadX, stage.Y + Px(24), innerPadW, Px(26));
            Region midClipSave = g.Clip;
            g.SetClip(curClip, CombineMode.Intersect);
            { Font cf = UiFont(9.3f, FontStyle.Bold);
            using (SolidBrush cb = new SolidBrush(WithAlpha(th.Accent, alpha * (0.45f + 0.55f * easeSlide))))
            {
                SizeF cs = g.MeasureString(activeDisp, cf);
                float cy = curClip.Y + (curClip.Height - cs.Height) * 0.5f + slideOffsetPx;
                if (cs.Width <= curClip.Width + Px(2))
                {
                    float cxLine = curClip.X + (curClip.Width - cs.Width) * 0.5f;
                    g.DrawString(activeDisp, cf, cb, cxLine, cy);
                }
                else
                {
                    float waitSec = Math.Max(0f, lyricMarqueeTimer - 0.90f);
                    string loopUnit = activeDisp + "      •      ";
                    float unitW = Math.Max(Px(50), g.MeasureString(loopUnit, cf).Width);
                    float scrollOff = (waitSec * Px(30f)) % unitW;
                    g.DrawString(loopUnit + activeDisp, cf, cb, curClip.X - scrollOff, cy);
                }
            } }
            g.Clip = midClipSave;

            // 3. Upcoming next lyric line (bottom, preview)
            if (!string.IsNullOrEmpty(nextLyricText))
            {
                { Font nf = UiFont(7.6f, FontStyle.Regular);
                using (SolidBrush nb = new SolidBrush(WithAlpha(th.TextSecondary, alpha * 0.66f)))
                {
                    RectangleF nextR = new RectangleF(innerPadX, stage.Y + Px(52) + slideOffsetPx * 0.6f, innerPadW, Px(18));
                    g.DrawString(nextLyricText, nf, nb, nextR, centerFmt);
                } }
            }

            // Tiny "~Est" corner badge if plain unsynced lyrics fallback is active
            if (!lyricsIsSynced && totalLines > 0)
            {
                { Font ef = UiFont(6.4f, FontStyle.Bold);
                using (SolidBrush eb = new SolidBrush(WithAlpha(th.TextSecondary, alpha * 0.55f)))
                {
                    g.DrawString("~Auto", ef, eb, stage.Right - Px(34), stage.Y + Px(4));
                } }
            }

            g.Clip = oldStageClip;
        }

        private void DrawFileShelfTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            // Live Incoming Drag-and-Drop File/Folder Preview Overlay (shows immediately on drag approach or drag enter!)
            if (isDragOverShelf || autoExpandedByDragApproach)
            {
                DrawIncomingDropPreview(g, th, area, alpha);
                return;
            }

            if (droppedFiles.Count == 0)
            {
                // Cute Dashed Drop Zone Card
                using (GraphicsPath bg = BuildRoundRect(area, Px(14)))
                using (SolidBrush bb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
                using (Pen dashPen = new Pen(WithAlpha(th.Accent, alpha * 0.45f), Px(1.3f)))
                {
                    dashPen.DashStyle = DashStyle.Dash;
                    g.FillPath(bb, bg);
                    g.DrawPath(dashPen, bg);
                }

                float iconCX = area.X + Px(36);
                float iconCY = area.Y + area.Height * 0.5f;
                DrawFolderVector(g, iconCX, iconCY, Px(15f), th.Accent, alpha);

                { Font titleF = UiFont(8.8f, FontStyle.Bold);
                { Font subF = UiFont(7.4f, FontStyle.Regular);
                using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    string title = L(
                        "Tarik & Lepas File Sementara ke Sini ♥",
                        "Drag & Drop Temporary Files Here ♥",
                        "一時ファイルをここにドラッグ＆ドロップ ♥",
                        "임시 보관할 파일을 여기에 드롭하세요 ♥");
                    string sub = L(
                        "Titip file dari Explorer, lalu tarik keluar ke Browser / Chat",
                        "Hold files from Explorer, then drag out to Browser / Chat",
                        "ファイルを預けて、ブラウザやチャットへ引き出せるよ",
                        "탐색기 파일을 맡겨두고 브라우저나 채팅으로 꺼내 쓰세요");
                    g.DrawString(title, titleF, tb, area.X + Px(62), area.Y + Px(25));
                    g.DrawString(sub, subF, sb, area.X + Px(62), area.Y + Px(49));
                } } }

                RectangleF addBtn = new RectangleF(area.Right - Px(88), area.Y + (area.Height - Px(28)) * 0.5f, Px(76), Px(28));
                hitZones.Add(new HitZone("shelf_add", addBtn));
                DrawActionButton(g, th, addBtn, L("+ Pilih File", "+ Add Files", "+ ファイル", "+ 파일 추가"), hoveredZoneId == "shelf_add", false, alpha, 7.6f);
                return;
            }

            // Populated Shelf Header Toolbar
            float barH = Px(22);
            DrawFolderVector(g, area.X + Px(9), area.Y + barH * 0.5f, Px(5.5f), th.Accent, alpha);
            string countInfo = L(
                droppedFiles.Count + " File Tersimpan",
                droppedFiles.Count + " Files Stored",
                droppedFiles.Count + " 個を保管中",
                droppedFiles.Count + "개 보관 중");
            if (droppedFiles.Count > 4)
                countInfo += string.Format(" ({0}/{1})", shelfScrollRow + 1, Math.Max(1, (droppedFiles.Count + 1) / 2 - 1));

            { Font cf = UiFont(8.0f, FontStyle.Bold);
            using (SolidBrush cb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            {
                g.DrawString(countInfo, cf, cb, area.X + Px(19), area.Y + Px(3));
            } }

            // Toolbar action buttons on top-right
            float curRight = area.Right;
            float bGap = Px(4);

            RectangleF clearR = new RectangleF(curRight - Px(48), area.Y, Px(48), barH);
            hitZones.Add(new HitZone("shelf_clear", clearR));
            DrawActionButton(g, th, clearR, L("Hapus", "Clear", "クリア", "비우기"), hoveredZoneId == "shelf_clear", false, alpha, 7.3f);
            curRight = clearR.X - bGap;

            RectangleF addR = new RectangleF(curRight - Px(24), area.Y, Px(24), barH);
            hitZones.Add(new HitZone("shelf_add", addR));
            DrawActionButton(g, th, addR, "+", hoveredZoneId == "shelf_add", false, alpha, 8.5f);
            curRight = addR.X - bGap;

            RectangleF copyR = new RectangleF(curRight - Px(46), area.Y, Px(46), barH);
            hitZones.Add(new HitZone("shelf_copy", copyR));
            DrawActionButton(g, th, copyR, L("Salin", "Copy", "コピー", "복사"), hoveredZoneId == "shelf_copy", false, alpha, 7.3f);
            curRight = copyR.X - bGap;

            RectangleF dragAllR = new RectangleF(curRight - Px(82), area.Y, Px(82), barH);
            hitZones.Add(new HitZone("shelf_drag_all", dragAllR));
            DrawActionButton(g, th, dragAllR, L("Tarik Semua", "Drag All", "全てドラッグ", "전체 드래그"), hoveredZoneId == "shelf_drag_all", true, alpha, 7.3f);
            curRight = dragAllR.X - bGap;

            if (droppedFiles.Count > 4)
            {
                RectangleF nextR = new RectangleF(curRight - Px(20), area.Y, Px(20), barH);
                hitZones.Add(new HitZone("shelf_next_page", nextR));
                DrawActionButton(g, th, nextR, "▼", hoveredZoneId == "shelf_next_page", false, alpha, 6.8f);
                curRight = nextR.X - Px(3);

                RectangleF prevR = new RectangleF(curRight - Px(20), area.Y, Px(20), barH);
                hitZones.Add(new HitZone("shelf_prev_page", prevR));
                DrawActionButton(g, th, prevR, "▲", hoveredZoneId == "shelf_prev_page", false, alpha, 6.8f);
            }

            // 2x2 Grid of Dropped File Cards
            float gridTop = area.Y + Px(27);
            float colGap = Px(6);
            float rowGap = Px(5);
            float cardW = (area.Width - colGap) * 0.5f;
            float cardH = (area.Bottom - gridTop - rowGap) * 0.5f;

            int startIdx = shelfScrollRow * 2;
            string dragOutHint = L("Tarik keluar", "Drag out", "ドラッグ出力", "드래그");
            for (int slot = 0; slot < 4; slot++)
            {
                int idx = startIdx + slot;
                if (idx >= droppedFiles.Count) break;

                DroppedFileItem item = droppedFiles[idx];
                int col = slot % 2;
                int row = slot / 2;
                RectangleF cardR = new RectangleF(
                    area.X + col * (cardW + colGap),
                    gridTop + row * (cardH + rowGap),
                    cardW,
                    cardH);

                string itemId = "shelf_item_" + idx;
                string rmId = "shelf_rm_" + idx;
                RectangleF rmR = new RectangleF(cardR.Right - Px(22), cardR.Y + (cardR.Height - Px(18)) * 0.5f, Px(18), Px(18));

                // Register card first, then remove button so remove button has hit priority!
                hitZones.Add(new HitZone(itemId, cardR));
                hitZones.Add(new HitZone(rmId, rmR));

                bool cardHov = (hoveredZoneId == itemId);
                bool rmHov = (hoveredZoneId == rmId);

                using (GraphicsPath cp = BuildRoundRect(cardR, Px(10)))
                using (SolidBrush cb = new SolidBrush(WithAlpha(cardHov ? th.CardHover : th.CardBg, alpha)))
                using (Pen cpen = new Pen(WithAlpha(th.Accent, alpha * (cardHov ? 0.65f : 0.20f)), Px(1f)))
                {
                    g.FillPath(cb, cp);
                    g.DrawPath(cpen, cp);
                }

                // Draw File or Folder Icon
                float icoSize = Px(18);
                float icoX = cardR.X + Px(8);
                float icoY = cardR.Y + (cardR.Height - icoSize) * 0.5f;
                if (item.CachedIcon != null && !item.IsDirectory)
                {
                    g.DrawImage(item.CachedIcon, new RectangleF(icoX, icoY, icoSize, icoSize));
                }
                else
                {
                    DrawFolderVector(g, icoX + icoSize * 0.5f, cardR.Y + cardR.Height * 0.5f, Px(7.2f), th.Accent, alpha);
                }

                // File Name & File Size
                float txtX = icoX + icoSize + Px(6);
                float txtW = Math.Max(Px(30), rmR.X - txtX - Px(4));
                { Font nf = UiFont(7.6f, FontStyle.Bold);
                { Font sf = UiFont(6.7f, FontStyle.Regular);
                using (SolidBrush nb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    StringFormat elFmt = fmtNearTopEllipsisNoWrap;
                    g.DrawString(item.DisplayName, nf, nb, new RectangleF(txtX, cardR.Y + Px(3.5f), txtW, Px(15)), elFmt);
                    g.DrawString(item.SizeText + " • " + dragOutHint, sf, sb, new RectangleF(txtX, cardR.Y + Px(17.5f), txtW, Px(13)), elFmt);
                } } }

                // Mini '×' remove button on card right
                using (GraphicsPath rp = BuildRoundRect(rmR, Px(6)))
                using (SolidBrush rb = new SolidBrush(WithAlpha(rmHov ? th.Accent : Color.FromArgb(35, 255, 255, 255), alpha)))
                using (Pen xPen = new Pen(WithAlpha(rmHov ? Color.FromArgb(24, 16, 28) : th.TextSecondary, alpha), Px(1.5f)))
                {
                    xPen.StartCap = LineCap.Round;
                    xPen.EndCap = LineCap.Round;
                    g.FillPath(rb, rp);
                    float rcx = rmR.X + rmR.Width * 0.5f;
                    float rcy = rmR.Y + rmR.Height * 0.5f;
                    float d = Px(2.4f);
                    g.DrawLine(xPen, rcx - d, rcy - d, rcx + d, rcy + d);
                    g.DrawLine(xPen, rcx + d, rcy - d, rcx - d, rcy + d);
                }
            }
        }

        private void DrawIncomingDropPreview(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            using (GraphicsPath bg = BuildRoundRect(area, Px(14)))
            using (SolidBrush bb = new SolidBrush(WithAlpha(th.CardHover, alpha)))
            using (Pen dashPen = new Pen(WithAlpha(th.Accent, alpha * 0.96f), Px(1.9f)))
            {
                dashPen.DashStyle = DashStyle.Dash;
                g.FillPath(bb, bg);
                g.DrawPath(dashPen, bg);
            }

            if (incomingPreviewItems.Count == 0)
            {
                DrawFolderVector(g, area.X + Px(36), area.Y + area.Height * 0.5f, Px(15f), th.Accent, alpha);
                { Font tf = UiFont(9.2f, FontStyle.Bold);
                using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                {
                    g.DrawString(L(
                        "▼ Lepaskan File di Sini! (^ω^) ♥",
                        "▼ Release Files Here to Save! (^ω^) ♥",
                        "▼ ここで離して一時保管！ (^ω^) ♥",
                        "▼ 여기에 놓아 파일을 보관하세요! (^ω^) ♥"),
                        tf, tb, area.X + Px(64), area.Y + Px(36));
                } }
                return;
            }

            string szPart = string.IsNullOrEmpty(incomingTotalSizeText) ? "" : (" (" + incomingTotalSizeText + ")");
            string headerText = L(
                "▼ Akan Di-Drop: " + incomingTotalCount + " Item" + szPart + " — Lepaskan untuk Simpan!",
                "▼ Incoming Drop: " + incomingTotalCount + " Item(s)" + szPart + " — Release to Store!",
                "▼ ドロップ検出: " + incomingTotalCount + " 件" + szPart + " — 離して保管！",
                "▼ 드롭 감지됨: " + incomingTotalCount + "개 항목" + szPart + " — 놓아서 보관!");

            { Font hf = UiFont(7.8f, FontStyle.Bold);
            using (SolidBrush hb = new SolidBrush(WithAlpha(th.Accent, alpha)))
            {
                StringFormat hFmt = fmtNearTopEllipsisNoWrap;
                g.DrawString(headerText, hf, hb, new RectangleF(area.X + Px(10), area.Y + Px(5), area.Width - Px(20), Px(18)), hFmt);
            } }

            // Show up to 4 live preview cards of the exact incoming files being dragged!
            float gridTop = area.Y + Px(25);
            float padX = Px(8);
            float colGap = Px(6);
            float rowGap = Px(5);
            float cardW = (area.Width - padX * 2f - colGap) * 0.5f;
            float cardH = (area.Bottom - gridTop - Px(6) - rowGap) * 0.5f;

            for (int i = 0; i < incomingPreviewItems.Count && i < 4; i++)
            {
                DroppedFileItem item = incomingPreviewItems[i];
                int col = i % 2;
                int row = i / 2;
                RectangleF cardR = new RectangleF(
                    area.X + padX + col * (cardW + colGap),
                    gridTop + row * (cardH + rowGap),
                    cardW,
                    cardH);

                using (GraphicsPath cp = BuildRoundRect(cardR, Px(9)))
                using (SolidBrush cb = new SolidBrush(WithAlpha(th.BgTop, alpha * 0.65f)))
                using (Pen cpen = new Pen(WithAlpha(th.Accent, alpha * 0.55f), Px(1f)))
                {
                    g.FillPath(cb, cp);
                    g.DrawPath(cpen, cp);
                }

                float icoSize = Px(17);
                float icoX = cardR.X + Px(7);
                float icoY = cardR.Y + (cardR.Height - icoSize) * 0.5f;
                if (item.CachedIcon != null && !item.IsDirectory)
                {
                    g.DrawImage(item.CachedIcon, new RectangleF(icoX, icoY, icoSize, icoSize));
                }
                else
                {
                    DrawFolderVector(g, icoX + icoSize * 0.5f, cardR.Y + cardR.Height * 0.5f, Px(6.8f), th.Accent, alpha);
                }

                float txtX = icoX + icoSize + Px(6);
                float txtW = Math.Max(Px(24), cardR.Right - txtX - Px(6));
                string subLine = item.SizeText;
                if (i == 3 && incomingTotalCount > 4)
                {
                    subLine += "  (+" + (incomingTotalCount - 4) + L(" lagi", " more", " 他", " 외") + ")";
                }

                { Font nf = UiFont(7.4f, FontStyle.Bold);
                { Font sf = UiFont(6.6f, FontStyle.Regular);
                using (SolidBrush nb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.Accent, alpha * 0.92f)))
                {
                    StringFormat elFmt = fmtNearTopEllipsisNoWrap;
                    g.DrawString(item.DisplayName, nf, nb, new RectangleF(txtX, cardR.Y + Px(2.5f), txtW, Px(14)), elFmt);
                    g.DrawString(subLine, sf, sb, new RectangleF(txtX, cardR.Y + Px(16f), txtW, Px(13)), elFmt);
                } } }
            }
        }

        private void DrawFolderVector(Graphics g, float cx, float cy, float r, Color accent, float alpha)
        {
            using (SolidBrush backB = new SolidBrush(WithAlpha(Color.FromArgb(
                Math.Max(0, accent.R - 35),
                Math.Max(0, accent.G - 35),
                Math.Max(0, accent.B - 20)), alpha)))
            using (SolidBrush frontB = new SolidBrush(WithAlpha(accent, alpha)))
            {
                // Folder back tab
                RectangleF tabR = new RectangleF(cx - r * 0.95f, cy - r * 0.78f, r * 0.85f, r * 0.45f);
                using (GraphicsPath tp = BuildRoundRect(tabR, r * 0.18f))
                {
                    g.FillPath(backB, tp);
                }
                // Folder main body
                RectangleF bodyR = new RectangleF(cx - r * 0.95f, cy - r * 0.48f, r * 1.90f, r * 1.25f);
                using (GraphicsPath bp = BuildRoundRect(bodyR, r * 0.24f))
                {
                    g.FillPath(frontB, bp);
                }
            }
        }

        private void DrawMusicAndSnacksTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            // Left card: Cute spinning vinyl + visualizer + media controls
            float leftW = area.Width * 0.61f;
            RectangleF musicCard = new RectangleF(area.X, area.Y, leftW, area.Height);
            using (GraphicsPath mp = BuildRoundRect(musicCard, Px(14)))
            using (SolidBrush mb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(mb, mp);
            }

            // Cute Spinning Vinyl Disc
            float discR = Px(19);
            float discCX = musicCard.X + Px(28);
            float discCY = musicCard.Y + Px(27);
            RectangleF vinylBox = new RectangleF(discCX - discR, discCY - discR, discR * 2, discR * 2);
            hitZones.Add(new HitZone("vinyl", vinylBox));

            GraphicsState st = g.Save();
            g.TranslateTransform(discCX, discCY);
            g.RotateTransform(vinylAngle);
            using (SolidBrush db = new SolidBrush(WithAlpha(Color.FromArgb(32, 28, 42), alpha)))
            using (Pen groove = new Pen(WithAlpha(Color.FromArgb(90, 255, 255, 255), alpha * 0.35f), Px(1f)))
            using (SolidBrush centerLbl = new SolidBrush(WithAlpha(th.Accent, alpha)))
            using (SolidBrush holeB = new SolidBrush(WithAlpha(th.BgBottom, alpha)))
            {
                g.FillEllipse(db, -discR, -discR, discR * 2, discR * 2);
                g.DrawArc(groove, -discR * 0.72f, -discR * 0.72f, discR * 1.44f, discR * 1.44f, 20, 110);
                g.DrawArc(groove, -discR * 0.72f, -discR * 0.72f, discR * 1.44f, discR * 1.44f, 200, 110);
                g.FillEllipse(centerLbl, -discR * 0.40f, -discR * 0.40f, discR * 0.80f, discR * 0.80f);
                g.FillEllipse(holeB, -Px(2.5f), -Px(2.5f), Px(5f), Px(5f));
            }
            g.Restore(st);

            // Live Now-Playing Song/Video Title Marquee + Artist + Equalizer inside music card top-right
            float npLeft = musicCard.X + Px(53);
            float npWidth = Math.Max(Px(60), musicCard.Right - npLeft - Px(10));
            string curTitle = nowPlayingTitle;
            string curArtist = nowPlayingArtist;

            if (!string.IsNullOrEmpty(curTitle))
            {
                RectangleF songClickZone = new RectangleF(npLeft, musicCard.Y + Px(6), npWidth, Px(38));
                hitZones.Add(new HitZone("goto_lyrics", songClickZone));

                RectangleF titleClipRect = new RectangleF(npLeft, musicCard.Y + Px(8), npWidth, Px(17));
                Region prevClip = g.Clip;
                g.SetClip(titleClipRect, CombineMode.Intersect);
                { Font tf = UiFont(8.4f, FontStyle.Bold);
                using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                {
                    SizeF tSize = g.MeasureString(curTitle, tf);
                    if (tSize.Width <= npWidth)
                    {
                        g.DrawString(curTitle, tf, tb, npLeft, musicCard.Y + Px(8));
                    }
                    else
                    {
                        string loopUnit = curTitle + "   •   ";
                        float unitW = g.MeasureString(loopUnit, tf).Width;
                        if (unitW < 10f) unitW = tSize.Width + Px(20);
                        float scrollOff = (animTime * Px(26f)) % unitW;
                        g.DrawString(loopUnit + curTitle, tf, tb, npLeft - scrollOff, musicCard.Y + Px(8));
                    }
                } }
                g.Clip = prevClip;

                bool trackActivelyPlaying = IsAudioCurrentlyPlaying();
                string artistDisp;
                if (trackActivelyPlaying)
                {
                    artistDisp = "♪ " + (string.IsNullOrEmpty(curArtist)
                        ? L("Sedang Diputar", "Now Playing", "再生中", "재생 중")
                        : curArtist);
                }
                else
                {
                    artistDisp = "• " + (string.IsNullOrEmpty(curArtist)
                        ? L("Dijeda", "Paused", "一時停止", "일시정지")
                        : (curArtist + L(" (Dijeda)", " (Paused)", " (一時停止)", " (일시정지)")));
                }
                { Font af = UiFont(7.3f, FontStyle.Bold);
                using (SolidBrush ab = new SolidBrush(WithAlpha(trackActivelyPlaying ? th.Accent : th.TextSecondary, alpha)))
                {
                    StringFormat aFmt = fmtNearTopEllipsisNoWrap;
                    RectangleF aRect = new RectangleF(npLeft, musicCard.Y + Px(27), npWidth - Px(38), Px(15));
                    g.DrawString(artistDisp, af, ab, aRect, aFmt);
                } }
                DrawMiniEqualizer(g, musicCard.Right - Px(42), musicCard.Y + Px(34), Px(30), Px(14), th.Accent, alpha);
            }
            else
            {
                string dayDate = DateTime.Now.ToString("HH:mm • dd MMM");
                { Font df = UiFont(8.5f, FontStyle.Bold);
                { Font subF = UiFont(7.1f, FontStyle.Regular);
                using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    g.DrawString(dayDate, df, tb, npLeft, musicCard.Y + Px(8));
                    g.DrawString(L("Belum ada media", "No media playing", "再生なし", "재생 없음"), subF, sb, npLeft, musicCard.Y + Px(27));
                } } }
                DrawMiniEqualizer(g, musicCard.Right - Px(42), musicCard.Y + Px(34), Px(30), Px(14), th.Accent, alpha);
            }

            // Media buttons row at bottom of music card: Prev, Play/Pause, Next, Vol-, Vol+ (crisp vector icons!)
            string[] mIds = { "media_prev", "media_play", "media_next", "vol_down", "vol_up" };
            float mGap = Px(5);
            float mBtnW = (musicCard.Width - Px(20) - mGap * 4f) / 5f;
            float mBtnY = musicCard.Bottom - Px(31);
            for (int i = 0; i < mIds.Length; i++)
            {
                RectangleF mr = new RectangleF(musicCard.X + Px(10) + i * (mBtnW + mGap), mBtnY, mBtnW, Px(24));
                hitZones.Add(new HitZone(mIds[i], mr));
                bool highlight = (hoveredZoneId == mIds[i]);
                DrawMediaVectorButton(g, th, mr, mIds[i], highlight, i == 1, alpha);
            }

            // Right card: Cute Snacks & Pet Care!
            float rightX = musicCard.Right + Px(8);
            float rightW = area.Right - rightX;
            RectangleF careCard = new RectangleF(rightX, area.Y, rightW, area.Height);
            using (GraphicsPath cp = BuildRoundRect(careCard, Px(14)))
            using (SolidBrush cb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(cb, cp);
            }

            // Affection heart progress bar
            { Font cf = UiFont(7.8f, FontStyle.Bold);
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
            {
                string affTitle = L("Kasih Sayang ♥ ", "Affection ♥ ", "仲良し度 ♥ ", "호감도 ♥ ") + affectionPoints + "%";
                g.DrawString(affTitle, cf, tb, careCard.X + Px(10), careCard.Y + Px(8));
            } }
            RectangleF barBg = new RectangleF(careCard.X + Px(10), careCard.Y + Px(26), careCard.Width - Px(20), Px(7));
            DrawCuteProgressBar(g, th, barBg, affectionPoints / 100f, alpha);

            // Two cute snack buttons with colorful vector Strawberry & Dango Mochi icons!
            float sBtnY = careCard.Y + Px(40);
            float sBtnH = Px(21);
            RectangleF berryBtn = new RectangleF(careCard.X + Px(9), sBtnY, careCard.Width - Px(18), sBtnH);
            RectangleF mochiBtn = new RectangleF(careCard.X + Px(9), sBtnY + sBtnH + Px(5), careCard.Width - Px(18), sBtnH);
            hitZones.Add(new HitZone("snack_berry", berryBtn));
            hitZones.Add(new HitZone("snack_mochi", mochiBtn));
            DrawSnackButton(g, th, berryBtn, L("Kasih Stroberi", "Feed Berry", "いちごをあげる", "딸기 주기"), 0, hoveredZoneId == "snack_berry", alpha);
            DrawSnackButton(g, th, mochiBtn, L("Kasih Mochi", "Feed Mochi", "お餅をあげる", "모찌 주기"), 1, hoveredZoneId == "snack_mochi", alpha);
        }

        private void DrawPomodoroTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            using (GraphicsPath bg = BuildRoundRect(area, Px(14)))
            using (SolidBrush bb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(bb, bg);
            }

            string modeLoc = (pomoTotalSec == 5 * 60)
                ? L("Rehat", "Break", "休憩", "휴식")
                : (pomoTotalSec == 15 * 60)
                    ? L("Santai", "Relax", "リラックス", "여유")
                    : L("Fokus", "Focus", "集中", "집중");

            string clock = string.Format("{0:00}:{1:00}", pomoRemainSec / 60, pomoRemainSec % 60);
            { Font bigF = UiFont(20f, FontStyle.Bold);
            { Font subF = UiFont(8.3f, FontStyle.Bold);
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            using (SolidBrush ab = new SolidBrush(WithAlpha(th.Accent, alpha)))
            {
                g.DrawString(clock, bigF, tb, area.X + Px(14), area.Y + Px(10));
                DrawTomatoVector(g, area.X + Px(22), area.Y + Px(55), Px(4.8f), alpha);
                string status = (pomoRunning
                    ? L("Sedang ", "Active ", "実行中: ", "진행 중: ")
                    : L("Siap ", "Ready ", "準備OK: ", "준비: ")) + modeLoc + " ♥";
                g.DrawString(status, subF, ab, area.X + Px(30), area.Y + Px(48));
            } } }

            float pct = pomoTotalSec > 0 ? 1f - ((float)pomoRemainSec / pomoTotalSec) : 0f;
            DrawCuteProgressBar(g, th, new RectangleF(area.X + Px(16), area.Y + Px(71), Px(115), Px(8)), pct, alpha);

            // Right side controls: Start/Pause + Reset on top row, 25m / 5m / 15m presets on bottom row
            float ctrlLeft = area.X + Px(148);
            float ctrlW = area.Right - ctrlLeft - Px(12);
            float halfW = (ctrlW - Px(6)) * 0.5f;

            RectangleF startRect = new RectangleF(ctrlLeft, area.Y + Px(14), halfW + Px(18), Px(29));
            RectangleF resetRect = new RectangleF(startRect.Right + Px(6), area.Y + Px(14), halfW - Px(18), Px(29));
            hitZones.Add(new HitZone("pomo_toggle", startRect));
            hitZones.Add(new HitZone("pomo_reset", resetRect));

            string startLbl = pomoRunning
                ? L("||  Jeda", "||  Pause", "||  一時停止", "||  일시정지")
                : L("►  Mulai Fokus", "►  Start Focus", "►  集中スタート", "►  집중 시작");
            DrawActionButton(g, th, startRect, startLbl, true, true, alpha, 8.3f);
            DrawActionButton(g, th, resetRect, L("Reset", "Reset", "リセット", "초기화"), hoveredZoneId == "pomo_reset", false, alpha, 8.0f);

            string[] pIds = { "pomo_25", "pomo_5", "pomo_15" };
            string[] pTxt =
            {
                L("25m Fokus", "25m Focus", "25分 集中", "25분 집중"),
                L("5m Rehat", "5m Break", "5分 休憩", "5분 휴식"),
                L("15m Santai", "15m Relax", "15分 ゆったり", "15분 여유")
            };
            float thirdW = (ctrlW - Px(12)) / 3f;
            for (int i = 0; i < 3; i++)
            {
                RectangleF pr = new RectangleF(ctrlLeft + i * (thirdW + Px(6)), area.Y + Px(52), thirdW, Px(26));
                hitZones.Add(new HitZone(pIds[i], pr));
                DrawActionButton(g, th, pr, pTxt[i], hoveredZoneId == pIds[i], false, alpha, 7.6f);
            }
        }

        private void DrawSystemStatsTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            // Sleek 2x2 Hardware Monitor Grid (CPU, GPU, RAM, Battery/Power) + Bottom GitHub OTA Bar
            float colGap = Px(6);
            float rowGap = Px(4);
            float cardW = (area.Width - colGap) * 0.5f;
            float cardH = Px(32.5f);

            // 1. Top-Left: CPU
            DrawStatMiniCard(g, th,
                new RectangleF(area.X, area.Y, cardW, cardH),
                L("• CPU", "• CPU", "• CPU", "• CPU"),
                string.Format("{0:0}%", cpuPercent),
                cpuPercent / 100f, alpha);

            // 2. Top-Right: GPU (% + Temp °C or Dedicated VRAM)
            float curGpu = gpuPercent;
            int curTemp = gpuTempCelsius;
            float vUsed = gpuVramUsedGb;
            float vTot = gpuVramTotalGb;
            string gpuVal;
            if (curTemp > 0)
                gpuVal = string.Format("{0:0}% • {1}°C", curGpu, curTemp);
            else if (vTot > 0.5f)
                gpuVal = string.Format("{0:0}% • {1:0.0}/{2:0}G", curGpu, vUsed, vTot);
            else if (vUsed >= 0.1f)
                gpuVal = string.Format("{0:0}% • {1:0.0}G", curGpu, vUsed);
            else
                gpuVal = string.Format("{0:0}%", curGpu);

            DrawStatMiniCard(g, th,
                new RectangleF(area.X + cardW + colGap, area.Y, cardW, cardH),
                L("• GPU", "• GPU", "• GPU", "• GPU"),
                gpuVal,
                curGpu / 100f, alpha);

            // 3. Bottom-Left: RAM
            DrawStatMiniCard(g, th,
                new RectangleF(area.X, area.Y + cardH + rowGap, cardW, cardH),
                L("• RAM", "• RAM", "• RAM", "• RAM"),
                string.Format("{0:0.0}/{1:0}G ({2:0}%)", ramUsedGb, ramTotalGb, ramPercent),
                ramPercent / 100f, alpha);

            // 4. Bottom-Right: Battery / Power
            string batLabel = hasBattery
                ? (batteryCharging
                    ? L("• Baterai ⚡", "• Battery ⚡", "• バッテリー ⚡", "• 배터리 ⚡")
                    : L("• Baterai", "• Battery", "• バッテリー", "• 배터리"))
                : L("• Daya PC", "• AC Power", "• AC電源", "• PC 전원");
            string batVal = hasBattery
                ? (batteryPercent + "%")
                : L("AC Aktif ♥", "AC Active ♥", "AC接続 ♥", "AC 활성 ♥");
            DrawStatMiniCard(g, th,
                new RectangleF(area.X + cardW + colGap, area.Y + cardH + rowGap, cardW, cardH),
                batLabel, batVal, batteryPercent / 100f, alpha);

            // 5. Bottom Full-Width Bar: Version & GitHub OTA Auto-Update
            float otaY = area.Y + Px(73.5f);
            RectangleF otaCardR = new RectangleF(area.X, otaY, area.Width, Px(24.5f));
            using (GraphicsPath op = BuildRoundRect(otaCardR, Px(10)))
            using (SolidBrush ob = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(ob, op);
            }

            RectangleF otaBtnR = new RectangleF(otaCardR.Right - Px(112), otaCardR.Y + Px(2.2f), Px(106), Px(20));

            // Live weather segment at the left of the OTA bar (v1.12.12): symbol + temp + city,
            // a small refresh button, then the version/OTA status text after it (ellipsis-clipped).
            float verTextX = otaCardR.X + Px(10);
            if (weatherReady)
            {
                string weatherTxt = GetWeatherSymbolText() + " " + Math.Round(weatherTempC).ToString("0") + "°"
                    + (!string.IsNullOrEmpty(GetWeatherLocationText()) ? " • " + GetWeatherLocationText() : "")
                    + " • " + GetWeatherConditionText();
                { Font wf = UiFont(7.8f, FontStyle.Bold);
                using (SolidBrush wb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                {
                    float maxW = Math.Max(Px(60), otaBtnR.X - verTextX - Px(30));
                    StringFormat wFmt = fmtNearTopEllipsisNoWrap;
                    {
                        g.DrawString(weatherTxt, wf, wb, new RectangleF(verTextX, otaCardR.Y + Px(5), maxW, Px(14)), wFmt);
                    }
                    SizeF ws = g.MeasureString(weatherTxt, wf);
                    float usedW = Math.Min(ws.Width, maxW);
                    RectangleF refreshR = new RectangleF(verTextX + usedW + Px(4), otaCardR.Y + Px(3), Px(18), Px(18));
                    hitZones.Add(new HitZone("weather_refresh", refreshR));
                    DrawActionButton(g, th, refreshR, "↻", hoveredZoneId == "weather_refresh", weatherIsFetching, alpha, 9f);
                    verTextX = refreshR.Right + Px(7);
                } }
            }

            string verStatus = otaUpdateAvailable
                ? L("♥ Rilis Baru GitHub: v" + otaLatestVersion,
                    "♥ New GitHub Release: v" + otaLatestVersion,
                    "♥ 新リリース: v" + otaLatestVersion,
                    "♥ 새 릴리스: v" + otaLatestVersion)
                : ("MochiNotch v" + AppVersionString + (otaCheckedOnce ? L(" • Terbaru ♥", " • Up to date ♥", " • 最新 ♥", " • 최신 ♥") : " • GitHub OTA"));

            { Font vf = UiFont(7.5f, FontStyle.Bold);
            using (SolidBrush vb = new SolidBrush(WithAlpha(otaUpdateAvailable ? th.Accent : th.TextSecondary, alpha)))
            {
                if (weatherReady)
                {
                    StringFormat vFmt = fmtNearTopEllipsisNoWrap;
                    {
                        float vMaxW = Math.Max(Px(20), otaBtnR.X - verTextX - Px(6));
                        g.DrawString(verStatus, vf, vb, new RectangleF(verTextX, otaCardR.Y + Px(5), vMaxW, Px(14)), vFmt);
                    }
                }
                else
                {
                    g.DrawString(verStatus, vf, vb, otaCardR.X + Px(10), otaCardR.Y + Px(5));
                }
            } }
            hitZones.Add(new HitZone("btn_ota", otaBtnR));
            string otaBtnTxt;
            if (otaIsDownloading)
                otaBtnTxt = L("Unduh ", "DL ", "更新 ", "다운 ") + otaDownloadPercent + "%";
            else if (otaIsChecking)
                otaBtnTxt = L("Mengecek...", "Checking...", "確認中...", "확인 중...");
            else if (otaUpdateAvailable)
                otaBtnTxt = L("Update OTA ♥", "Install OTA ♥", "OTA更新 ♥", "OTA 설치 ♥");
            else
                otaBtnTxt = L("Cek Update OTA", "Check OTA", "更新確認", "업데이트 확인");

            DrawActionButton(g, th, otaBtnR, otaBtnTxt, hoveredZoneId == "btn_ota", otaUpdateAvailable || otaIsDownloading, alpha, 7.2f);
        }

        private void DrawStatMiniCard(Graphics g, NotchTheme th, RectangleF card, string label, string val, float ratio, float alpha)
        {
            using (GraphicsPath cp = BuildRoundRect(card, Px(10)))
            using (SolidBrush cb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(cb, cp);
            }

            float padX = card.X + Px(9);
            float innerW = card.Width - Px(18);
            { Font lf = UiFont(7.4f, FontStyle.Bold);
            using (SolidBrush lb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
            using (SolidBrush vb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            {
                g.DrawString(label, lf, lb, padX, card.Y + Px(4.5f));
                SizeF vs = g.MeasureString(val, lf);
                g.DrawString(val, lf, vb, padX + innerW - vs.Width, card.Y + Px(4.5f));
            } }
            DrawCuteProgressBar(g, th, new RectangleF(padX, card.Bottom - Px(9.5f), innerW, Px(5f)), ratio, alpha);
        }

        private void DrawCuteProgressBar(Graphics g, NotchTheme th, RectangleF rect, float ratio, float alpha)
        {
            ratio = Math.Max(0.04f, Math.Min(1f, ratio));
            using (GraphicsPath bgP = BuildRoundRect(rect, rect.Height * 0.5f))
            using (SolidBrush bgB = new SolidBrush(WithAlpha(Color.FromArgb(45, 128, 128, 145), alpha)))
            {
                g.FillPath(bgB, bgP);
            }
            RectangleF fillR = new RectangleF(rect.X, rect.Y, rect.Width * ratio, rect.Height);
            using (GraphicsPath fgP = BuildRoundRect(fillR, rect.Height * 0.5f))
            using (SolidBrush fgB = new SolidBrush(WithAlpha(th.Accent, alpha)))
            {
                g.FillPath(fgB, fgP);
            }
        }

        private void DrawTopVectorPill(Graphics g, NotchTheme th, RectangleF r, string id, bool activeOrHover, float alpha)
        {
            using (GraphicsPath p = BuildRoundRect(r, r.Height * 0.45f))
            using (SolidBrush b = new SolidBrush(WithAlpha(activeOrHover ? th.CardHover : th.CardBg, alpha)))
            {
                g.FillPath(b, p);
            }

            Color fg = WithAlpha(activeOrHover ? th.Accent : th.TextPrimary, alpha);
            float cx = r.X + r.Width * 0.5f;
            float cy = r.Y + r.Height * 0.5f;

            if (id == "btn_ota")
            {
                string otaShort = otaIsDownloading ? (otaDownloadPercent + "%") : "OTA";
                { Font of = UiFont(7.1f, FontStyle.Bold);
                using (SolidBrush ob = new SolidBrush(WithAlpha(th.Accent, alpha)))
                {
                    StringFormat sf = fmtCenterCenter;
                    g.DrawString(otaShort, of, ob, r, sf);
                } }
            }
            else if (id == "btn_lang")
            {
                { Font lf = UiFont(7.3f, FontStyle.Bold);
                using (SolidBrush lb = new SolidBrush(fg))
                {
                    StringFormat sf = fmtCenterCenter;
                    g.DrawString(Loc.LangCodes[langIndex], lf, lb, r, sf);
                } }
            }
            else if (id == "btn_close")
            {
                using (Pen pen = new Pen(fg, Px(1.8f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    float d = Px(3.4f);
                    g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
                }
            }
            else if (id == "btn_pin")
            {
                using (SolidBrush fb = new SolidBrush(fg))
                using (Pen pen = new Pen(fg, Px(1.6f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    // Pushpin top cap, body, base flange, and needle
                    g.FillEllipse(fb, cx - Px(3.2f), cy - Px(5.2f), Px(6.4f), Px(2.8f));
                    g.FillRectangle(fb, cx - Px(1.8f), cy - Px(3.4f), Px(3.6f), Px(4.2f));
                    g.DrawLine(pen, cx - Px(4.0f), cy + Px(0.8f), cx + Px(4.0f), cy + Px(0.8f));
                    g.DrawLine(pen, cx, cy + Px(1.0f), cx, cy + Px(5.2f));
                }
            }
            else if (id == "btn_theme")
            {
                // Cute 3-dot Kawaii pastel color palette clover!
                using (SolidBrush b1 = new SolidBrush(WithAlpha(Color.FromArgb(255, 132, 182), alpha)))
                using (SolidBrush b2 = new SolidBrush(WithAlpha(Color.FromArgb(132, 226, 168), alpha)))
                using (SolidBrush b3 = new SolidBrush(WithAlpha(Color.FromArgb(132, 204, 252), alpha)))
                {
                    float pr = Px(2.9f);
                    g.FillEllipse(b1, cx - pr, cy - Px(4.8f), pr * 2f, pr * 2f);
                    g.FillEllipse(b2, cx - Px(4.6f), cy - Px(0.2f), pr * 2f, pr * 2f);
                    g.FillEllipse(b3, cx - Px(1.0f), cy - Px(0.2f), pr * 2f, pr * 2f);
                }
            }
            else if (id == "btn_pet_switch")
            {
                // Cute Cat Paw (1 main pad + 3 toe beans!)
                using (SolidBrush fb = new SolidBrush(fg))
                {
                    g.FillEllipse(fb, cx - Px(3.6f), cy - Px(0.3f), Px(7.2f), Px(5.0f));
                    g.FillEllipse(fb, cx - Px(5.1f), cy - Px(4.2f), Px(2.5f), Px(3.0f));
                    g.FillEllipse(fb, cx - Px(1.25f), cy - Px(5.5f), Px(2.5f), Px(3.1f));
                    g.FillEllipse(fb, cx + Px(2.6f), cy - Px(4.2f), Px(2.5f), Px(3.0f));
                }
            }
        }

        private void DrawMediaVectorButton(Graphics g, NotchTheme th, RectangleF r, string id, bool hover, bool primaryAccent, float alpha)
        {
            Color bg = primaryAccent ? th.Accent : (hover ? th.CardHover : Color.FromArgb(32, 255, 255, 255));
            Color fgCol = WithAlpha(primaryAccent ? Color.FromArgb(24, 16, 28) : th.TextPrimary, alpha);

            using (GraphicsPath p = BuildRoundRect(r, Px(9)))
            using (SolidBrush b = new SolidBrush(WithAlpha(bg, primaryAccent ? alpha * 0.94f : alpha)))
            using (Pen border = new Pen(WithAlpha(th.Accent, alpha * (hover ? 0.65f : 0.22f)), Px(1f)))
            {
                g.FillPath(b, p);
                if (!primaryAccent) g.DrawPath(border, p);
            }

            float cx = r.X + r.Width * 0.5f;
            float cy = r.Y + r.Height * 0.5f;

            using (SolidBrush fb = new SolidBrush(fgCol))
            using (Pen pen = new Pen(fgCol, Px(1.85f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;

                if (id == "media_prev")
                {
                    g.FillRectangle(fb, cx - Px(5.5f), cy - Px(4.4f), Px(1.9f), Px(8.8f));
                    PointF[] tri =
                    {
                        new PointF(cx - Px(3.0f), cy),
                        new PointF(cx + Px(4.8f), cy - Px(4.6f)),
                        new PointF(cx + Px(4.8f), cy + Px(4.6f))
                    };
                    g.FillPolygon(fb, tri);
                }
                else if (id == "media_play")
                {
                    if (IsAudioCurrentlyPlaying())
                    {
                        // Crisp two-bar Pause icon when audio is actively playing
                        g.FillRectangle(fb, cx - Px(4.1f), cy - Px(4.7f), Px(2.6f), Px(9.4f));
                        g.FillRectangle(fb, cx + Px(1.5f), cy - Px(4.7f), Px(2.6f), Px(9.4f));
                    }
                    else
                    {
                        PointF[] tri =
                        {
                            new PointF(cx - Px(3.4f), cy - Px(5.0f)),
                            new PointF(cx - Px(3.4f), cy + Px(5.0f)),
                            new PointF(cx + Px(5.2f), cy)
                        };
                        g.FillPolygon(fb, tri);
                    }
                }
                else if (id == "media_next")
                {
                    PointF[] tri =
                    {
                        new PointF(cx - Px(4.8f), cy - Px(4.6f)),
                        new PointF(cx - Px(4.8f), cy + Px(4.6f)),
                        new PointF(cx + Px(3.0f), cy)
                    };
                    g.FillPolygon(fb, tri);
                    g.FillRectangle(fb, cx + Px(3.6f), cy - Px(4.4f), Px(1.9f), Px(8.8f));
                }
                else if (id == "vol_down")
                {
                    // Crisp Speaker Cone + Minus (-)
                    float sx = cx - Px(4.2f);
                    PointF[] spk =
                    {
                        new PointF(sx - Px(4.2f), cy - Px(2.1f)),
                        new PointF(sx - Px(1.6f), cy - Px(2.1f)),
                        new PointF(sx + Px(2.0f), cy - Px(5.0f)),
                        new PointF(sx + Px(2.0f), cy + Px(5.0f)),
                        new PointF(sx - Px(1.6f), cy + Px(2.1f)),
                        new PointF(sx - Px(4.2f), cy + Px(2.1f))
                    };
                    g.FillPolygon(fb, spk);

                    float mx = cx + Px(4.4f);
                    g.DrawLine(pen, mx - Px(3.1f), cy, mx + Px(3.1f), cy);
                }
                else if (id == "vol_up")
                {
                    // Crisp Speaker Cone + Plus (+)
                    float sx = cx - Px(4.4f);
                    PointF[] spk =
                    {
                        new PointF(sx - Px(4.2f), cy - Px(2.1f)),
                        new PointF(sx - Px(1.6f), cy - Px(2.1f)),
                        new PointF(sx + Px(2.0f), cy - Px(5.0f)),
                        new PointF(sx + Px(2.0f), cy + Px(5.0f)),
                        new PointF(sx - Px(1.6f), cy + Px(2.1f)),
                        new PointF(sx - Px(4.2f), cy + Px(2.1f))
                    };
                    g.FillPolygon(fb, spk);

                    float px = cx + Px(4.4f);
                    g.DrawLine(pen, px - Px(3.2f), cy, px + Px(3.2f), cy);
                    g.DrawLine(pen, px, cy - Px(3.2f), px, cy + Px(3.2f));
                }
            }
        }

        private void DrawSnackButton(Graphics g, NotchTheme th, RectangleF r, string text, int foodType, bool hover, float alpha)
        {
            Color bg = hover ? th.CardHover : Color.FromArgb(32, 255, 255, 255);
            using (GraphicsPath p = BuildRoundRect(r, Px(9)))
            using (SolidBrush b = new SolidBrush(WithAlpha(bg, alpha)))
            using (Pen border = new Pen(WithAlpha(th.Accent, alpha * (hover ? 0.65f : 0.22f)), Px(1f)))
            { Font f = UiFont(8.0f, FontStyle.Bold);
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            {
                g.FillPath(b, p);
                g.DrawPath(border, p);

                float iconX = r.X + Px(16);
                float iconY = r.Y + r.Height * 0.52f;
                if (foodType == 0)
                    DrawStrawberryVector(g, iconX, iconY, Px(5.2f), alpha);
                else
                    DrawDangoVector(g, iconX, iconY, Px(5.2f), alpha);

                RectangleF textR = new RectangleF(r.X + Px(25), r.Y, r.Width - Px(28), r.Height);
                StringFormat sf = fmtNearCenter;
                g.DrawString(text, f, tb, textR, sf);
            } }
        }

        private void DrawStrawberryVector(Graphics g, float cx, float cy, float r, float alpha)
        {
            using (SolidBrush berryB = new SolidBrush(WithAlpha(Color.FromArgb(255, 82, 118), alpha)))
            using (SolidBrush leafB = new SolidBrush(WithAlpha(Color.FromArgb(108, 218, 134), alpha)))
            using (SolidBrush seedB = new SolidBrush(WithAlpha(Color.FromArgb(255, 238, 190), alpha)))
            {
                PointF[] body =
                {
                    new PointF(cx - r * 0.85f, cy - r * 0.35f),
                    new PointF(cx + r * 0.85f, cy - r * 0.35f),
                    new PointF(cx + r * 0.65f, cy + r * 0.45f),
                    new PointF(cx, cy + r * 1.05f),
                    new PointF(cx - r * 0.65f, cy + r * 0.45f)
                };
                g.FillPolygon(berryB, body);
                g.FillEllipse(berryB, cx - r * 0.85f, cy - r * 0.65f, r * 1.70f, r * 0.95f);

                // Leaf crown
                g.FillEllipse(leafB, cx - r * 0.65f, cy - r * 0.95f, r * 1.30f, r * 0.50f);

                // Cute tiny seeds
                float sd = Math.Max(1.2f, r * 0.22f);
                g.FillEllipse(seedB, cx - r * 0.38f, cy - r * 0.08f, sd, sd);
                g.FillEllipse(seedB, cx + r * 0.22f, cy - r * 0.08f, sd, sd);
                g.FillEllipse(seedB, cx - r * 0.08f, cy + r * 0.35f, sd, sd);
            }
        }

        private void DrawDangoVector(Graphics g, float cx, float cy, float r, float alpha)
        {
            using (Pen stick = new Pen(WithAlpha(Color.FromArgb(215, 175, 130), alpha), Math.Max(1.3f, r * 0.26f)))
            using (SolidBrush pinkB = new SolidBrush(WithAlpha(Color.FromArgb(255, 148, 190), alpha)))
            using (SolidBrush whiteB = new SolidBrush(WithAlpha(Color.FromArgb(255, 250, 246), alpha)))
            using (SolidBrush greenB = new SolidBrush(WithAlpha(Color.FromArgb(138, 224, 160), alpha)))
            {
                stick.StartCap = LineCap.Round;
                stick.EndCap = LineCap.Round;
                g.DrawLine(stick, cx - r * 0.95f, cy + r * 0.95f, cx + r * 0.85f, cy - r * 0.85f);

                float br = r * 0.48f;
                g.FillEllipse(greenB, cx - r * 0.55f - br, cy + r * 0.55f - br, br * 2f, br * 2f);
                g.FillEllipse(whiteB, cx - br, cy - br, br * 2f, br * 2f);
                g.FillEllipse(pinkB, cx + r * 0.55f - br, cy - r * 0.55f - br, br * 2f, br * 2f);
            }
        }

        private void DrawTomatoVector(Graphics g, float cx, float cy, float r, float alpha)
        {
            using (SolidBrush redB = new SolidBrush(WithAlpha(Color.FromArgb(255, 92, 98), alpha)))
            using (SolidBrush leafB = new SolidBrush(WithAlpha(Color.FromArgb(106, 218, 132), alpha)))
            {
                g.FillEllipse(redB, cx - r, cy - r * 0.82f, r * 2f, r * 1.75f);
                g.FillEllipse(leafB, cx - r * 0.55f, cy - r * 1.05f, r * 1.10f, r * 0.45f);
            }
        }

        private void DrawActionButton(Graphics g, NotchTheme th, RectangleF r, string text, bool hover, bool primaryAccent, float alpha, float ptSize)
        {
            Color bg = primaryAccent ? th.Accent : (hover ? th.CardHover : Color.FromArgb(32, 255, 255, 255));
            Color fg = primaryAccent ? Color.FromArgb(24, 16, 28) : th.TextPrimary;

            using (GraphicsPath p = BuildRoundRect(r, Px(9)))
            using (SolidBrush b = new SolidBrush(WithAlpha(bg, primaryAccent ? alpha * 0.94f : alpha)))
            using (Pen border = new Pen(WithAlpha(th.Accent, alpha * (hover ? 0.65f : 0.22f)), Px(1f)))
            { Font f = UiFont(ptSize, FontStyle.Bold);
            using (SolidBrush tb = new SolidBrush(WithAlpha(fg, alpha)))
            {
                g.FillPath(b, p);
                if (!primaryAccent) g.DrawPath(border, p);
                StringFormat sf = fmtCenterCenter;
                g.DrawString(text, f, tb, r, sf);
            } }
        }

        private void DrawMiniEqualizer(Graphics g, float x, float midY, float w, float maxH, Color color, float alpha)
        {
            int bars = 5;
            float barW = Px(3.2f);
            float gap = (w - bars * barW) / Math.Max(1, bars - 1);
            bool active = (smoothAudioLevel >= 0.02f);
            float effectiveAlpha = active
                ? alpha * Math.Min(1f, 0.42f + smoothAudioLevel * 0.85f)
                : alpha * 0.26f;

            using (SolidBrush b = new SolidBrush(WithAlpha(color, effectiveAlpha)))
            {
                float idleBarH = Px(2.4f);
                for (int i = 0; i < bars; i++)
                {
                    float bh;
                    if (!active)
                    {
                        // Completely still, flat resting dots when nothing is playing!
                        bh = idleBarH;
                    }
                    else
                    {
                        float osc = 0.24f + 0.76f * Math.Abs((float)Math.Sin(animTime * (4.8f + i * 0.92f) + i * 1.15f));
                        float centerBoost = (i == 2) ? 1.12f : ((i == 1 || i == 3) ? 1.0f : 0.82f);
                        float wave = Math.Min(1.0f, osc * centerBoost * smoothAudioLevel);
                        bh = Math.Max(idleBarH, maxH * wave);
                    }
                    RectangleF br = new RectangleF(x + i * (barW + gap), midY - bh * 0.5f, barW, bh);
                    using (GraphicsPath bp = BuildRoundRect(br, barW * 0.5f))
                    {
                        g.FillPath(b, bp);
                    }
                }
            }
        }

        private void DrawKawaiiMascot(Graphics g, float cx, float cy, float radius, Point clientMouse, float alpha)
        {
            GraphicsState state = g.Save();
            float breathe = (float)Math.Sin(animTime * 3.2f) * Px(1.1f);
            float sx = 1f - petSquash * 0.38f;
            float sy = 1f + petSquash * 0.45f;

            g.TranslateTransform(cx, cy + breathe);
            g.ScaleTransform(sx, sy);

            Color bodyCol, earInnerCol;
            if (mascotIndex == 0) // Mochi Cat
            {
                bodyCol = Color.FromArgb(255, 250, 252);
                earInnerCol = Color.FromArgb(255, 158, 194);
            }
            else if (mascotIndex == 1) // Sakura Bunny
            {
                bodyCol = Color.FromArgb(255, 240, 246);
                earInnerCol = Color.FromArgb(255, 145, 185);
            }
            else if (mascotIndex == 2) // Boba Bear
            {
                bodyCol = Color.FromArgb(212, 168, 134);
                earInnerCol = Color.FromArgb(245, 218, 192);
            }
            else // Matcha Frog
            {
                bodyCol = Color.FromArgb(164, 230, 168);
                earInnerCol = Color.FromArgb(255, 162, 178);
            }

            float r = radius;

            // --- EARS ---
            using (SolidBrush bodyB = new SolidBrush(WithAlpha(bodyCol, alpha)))
            using (SolidBrush innerB = new SolidBrush(WithAlpha(earInnerCol, alpha)))
            {
                if (mascotIndex == 0) // Pointy Cat Ears
                {
                    float twitch = (happyTimer > 0f) ? (float)Math.Sin(animTime * 22f) * r * 0.12f : 0f;
                    PointF[] earL = { new PointF(-r * 0.85f, -r * 0.15f), new PointF(-r * 0.72f, -r * 1.12f + twitch), new PointF(-r * 0.18f, -r * 0.68f) };
                    PointF[] earR = { new PointF(r * 0.85f, -r * 0.15f), new PointF(r * 0.72f, -r * 1.12f - twitch), new PointF(r * 0.18f, -r * 0.68f) };
                    g.FillPolygon(bodyB, earL);
                    g.FillPolygon(bodyB, earR);

                    PointF[] inL = { new PointF(-r * 0.72f, -r * 0.26f), new PointF(-r * 0.65f, -r * 0.90f + twitch), new PointF(-r * 0.30f, -r * 0.62f) };
                    PointF[] inR = { new PointF(r * 0.72f, -r * 0.26f), new PointF(r * 0.65f, -r * 0.90f - twitch), new PointF(r * 0.30f, -r * 0.62f) };
                    g.FillPolygon(innerB, inL);
                    g.FillPolygon(innerB, inR);
                }
                else if (mascotIndex == 1) // Long Bunny Ears
                {
                    float wiggle = (float)Math.Sin(animTime * 4.5f) * 5f;
                    GraphicsState e1 = g.Save();
                    g.RotateTransform(-12f + wiggle);
                    g.FillEllipse(bodyB, -r * 0.62f, -r * 1.55f, r * 0.44f, r * 1.10f);
                    g.FillEllipse(innerB, -r * 0.52f, -r * 1.40f, r * 0.24f, r * 0.78f);
                    g.Restore(e1);

                    GraphicsState e2 = g.Save();
                    g.RotateTransform(14f - wiggle);
                    g.FillEllipse(bodyB, r * 0.18f, -r * 1.55f, r * 0.44f, r * 1.10f);
                    g.FillEllipse(innerB, r * 0.28f, -r * 1.40f, r * 0.24f, r * 0.78f);
                    g.Restore(e2);
                }
                else if (mascotIndex == 2) // Round Bear Ears
                {
                    g.FillEllipse(bodyB, -r * 0.98f, -r * 0.98f, r * 0.65f, r * 0.65f);
                    g.FillEllipse(bodyB, r * 0.33f, -r * 0.98f, r * 0.65f, r * 0.65f);
                    g.FillEllipse(innerB, -r * 0.84f, -r * 0.84f, r * 0.38f, r * 0.38f);
                    g.FillEllipse(innerB, r * 0.46f, -r * 0.84f, r * 0.38f, r * 0.38f);
                }
                else // Frog top eye bumps
                {
                    g.FillEllipse(bodyB, -r * 0.78f, -r * 0.92f, r * 0.64f, r * 0.64f);
                    g.FillEllipse(bodyB, r * 0.14f, -r * 0.92f, r * 0.64f, r * 0.64f);
                }

                // --- CHUBBY MOCHI HEAD ---
                g.FillEllipse(bodyB, -r * 1.02f, -r * 0.76f, r * 2.04f, r * 1.62f);

                // Bear cream snout
                if (mascotIndex == 2)
                {
                    g.FillEllipse(innerB, -r * 0.38f, -r * 0.04f, r * 0.76f, r * 0.54f);
                }
            }

            // --- ROSY BLUSHING CHEEKS ---
            float blushAlpha = (happyTimer > 0f) ? 0.88f : 0.62f;
            using (SolidBrush cheekB = new SolidBrush(WithAlpha(Color.FromArgb(255, 132, 174), alpha * blushAlpha)))
            {
                g.FillEllipse(cheekB, -r * 0.82f, r * 0.04f, r * 0.40f, r * 0.25f);
                g.FillEllipse(cheekB, r * 0.42f, r * 0.04f, r * 0.40f, r * 0.25f);
            }

            // --- EYES (Tracking mouse cursor!) ---
            float dx = clientMouse.X - cx;
            float dy = clientMouse.Y - cy;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            float lookX = dist > 1f ? (dx / dist) * Math.Min(r * 0.12f, dist * 0.02f) : 0f;
            float lookY = dist > 1f ? (dy / dist) * Math.Min(r * 0.09f, dist * 0.02f) : 0f;

            float eyeY = (mascotIndex == 3) ? -r * 0.42f : -r * 0.14f;
            float eyeOffX = r * 0.42f;
            bool isSleepy = (!isExpanded && !pomoRunning && idleSeconds > 45f && happyTimer <= 0f);

            using (Pen expPen = new Pen(WithAlpha(Color.FromArgb(45, 28, 42), alpha), Math.Max(1.5f, r * 0.10f)))
            {
                expPen.StartCap = LineCap.Round;
                expPen.EndCap = LineCap.Round;

                if (happyTimer > 0f)
                {
                    // Super happy ^ ^ curved eyes!
                    g.DrawArc(expPen, -eyeOffX - r * 0.18f, eyeY - r * 0.12f, r * 0.36f, r * 0.28f, 195, 150);
                    g.DrawArc(expPen, eyeOffX - r * 0.18f, eyeY - r * 0.12f, r * 0.36f, r * 0.28f, 195, 150);
                }
                else if (blinkProgress > 0f || isSleepy)
                {
                    // Closed / sleepy cute '-' lines
                    g.DrawLine(expPen, -eyeOffX - r * 0.16f, eyeY, -eyeOffX + r * 0.16f, eyeY);
                    g.DrawLine(expPen, eyeOffX - r * 0.16f, eyeY, eyeOffX + r * 0.16f, eyeY);
                }
                else
                {
                    // Big shiny boba eyes with white sparkle!
                    float er = r * 0.19f;
                    using (SolidBrush eyeB = new SolidBrush(WithAlpha(Color.FromArgb(38, 24, 38), alpha)))
                    using (SolidBrush sparkB = new SolidBrush(WithAlpha(Color.White, alpha)))
                    {
                        g.FillEllipse(eyeB, -eyeOffX - er + lookX, eyeY - er * 1.08f + lookY, er * 2f, er * 2.16f);
                        g.FillEllipse(eyeB, eyeOffX - er + lookX, eyeY - er * 1.08f + lookY, er * 2f, er * 2.16f);

                        // Big top-left sparkle + tiny bottom-right sparkle
                        float sr = er * 0.44f;
                        g.FillEllipse(sparkB, -eyeOffX - er * 0.55f + lookX, eyeY - er * 0.65f + lookY, sr * 2f, sr * 2f);
                        g.FillEllipse(sparkB, eyeOffX - er * 0.55f + lookX, eyeY - er * 0.65f + lookY, sr * 2f, sr * 2f);
                    }
                }

                // --- CUTE MOUTH ('ω' cat/bunny/bear or cute smile for frog) ---
                float mouthY = (mascotIndex == 3) ? r * 0.02f : r * 0.11f;
                using (Pen mouthPen = new Pen(WithAlpha(Color.FromArgb(85, 45, 62), alpha), Math.Max(1.3f, r * 0.085f)))
                {
                    mouthPen.StartCap = LineCap.Round;
                    mouthPen.EndCap = LineCap.Round;
                    if (mascotIndex == 3)
                    {
                        g.DrawArc(mouthPen, -r * 0.24f, mouthY - r * 0.12f, r * 0.48f, r * 0.28f, 15, 150);
                    }
                    else
                    {
                        g.DrawArc(mouthPen, -r * 0.20f, mouthY - r * 0.06f, r * 0.20f, r * 0.18f, 10, 165);
                        g.DrawArc(mouthPen, 0f, mouthY - r * 0.06f, r * 0.20f, r * 0.18f, 5, 165);
                    }
                }
            }

            // Cute tiny study glasses when Pomodoro Focus is running!
            if (pomoRunning)
            {
                using (Pen glassPen = new Pen(WithAlpha(themes[themeIndex].Accent, alpha * 0.9f), Math.Max(1.2f, r * 0.075f)))
                {
                    float gr = r * 0.28f;
                    g.DrawEllipse(glassPen, -eyeOffX - gr, eyeY - gr, gr * 2f, gr * 2f);
                    g.DrawEllipse(glassPen, eyeOffX - gr, eyeY - gr, gr * 2f, gr * 2f);
                    g.DrawLine(glassPen, -eyeOffX + gr, eyeY, eyeOffX - gr, eyeY);
                }
            }

            g.Restore(state);
        }

        private void DrawParticles(Graphics g)
        {
            for (int i = 0; i < particles.Count; i++)
            {
                FloatingParticle p = particles[i];
                float t = p.Life / p.MaxLife;
                float a = (t < 0.2f) ? (t / 0.2f) : (1f - (t - 0.2f) / 0.8f);
                a = Math.Max(0f, Math.Min(1f, a));

                if (p.Symbol == "heart")
                {
                    float r = Px(p.Size * 0.42f);
                    using (SolidBrush pb = new SolidBrush(WithAlpha(p.Color, a)))
                    {
                        g.FillEllipse(pb, p.X - r, p.Y - r * 0.6f, r * 1.1f, r * 1.1f);
                        g.FillEllipse(pb, p.X - r * 0.1f, p.Y - r * 0.6f, r * 1.1f, r * 1.1f);
                        PointF[] tip =
                        {
                            new PointF(p.X - r * 0.95f, p.Y + r * 0.05f),
                            new PointF(p.X + r * 0.95f, p.Y + r * 0.05f),
                            new PointF(p.X, p.Y + r * 1.25f)
                        };
                        g.FillPolygon(pb, tip);
                    }
                }
                else if (p.Symbol == "sparkle")
                {
                    float r = Px(p.Size * 0.48f);
                    using (SolidBrush pb = new SolidBrush(WithAlpha(p.Color, a)))
                    {
                        PointF[] star =
                        {
                            new PointF(p.X, p.Y - r),
                            new PointF(p.X + r * 0.28f, p.Y - r * 0.28f),
                            new PointF(p.X + r, p.Y),
                            new PointF(p.X + r * 0.28f, p.Y + r * 0.28f),
                            new PointF(p.X, p.Y + r),
                            new PointF(p.X - r * 0.28f, p.Y + r * 0.28f),
                            new PointF(p.X - r, p.Y),
                            new PointF(p.X - r * 0.28f, p.Y - r * 0.28f)
                        };
                        g.FillPolygon(pb, star);
                    }
                }
                else
                {
                    { Font pf = UiFont(p.Size, FontStyle.Bold);
                    using (SolidBrush pb = new SolidBrush(WithAlpha(p.Color, a)))
                    {
                        g.DrawString(p.Symbol, pf, pb, p.X, p.Y);
                    } }
                }
            }
        }

        private static Color WithAlpha(Color c, float factor)
        {
            int a = (int)Math.Round(c.A * Math.Max(0f, Math.Min(1f, factor)));
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        private static Color LerpColor(Color a, Color b, float t)
        {
            float k = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * k),
                (int)Math.Round(a.R + (b.R - a.R) * k),
                (int)Math.Round(a.G + (b.G - a.G) * k),
                (int)Math.Round(a.B + (b.B - a.B) * k));
        }

        // v1.12.14 RAM fix: releases the cached layered-window DC/DIBSection (created in
        // PushBitmapToLayeredWindow). Safe to call repeatedly / when never created.
        private void ReleaseLayeredCache()
        {
            try { if (layeredGraphics != null) layeredGraphics.Dispose(); } catch { }
            layeredGraphics = null;
            if (layeredMemDc != IntPtr.Zero && layeredOldBitmap != IntPtr.Zero)
            {
                try { NativeMethods.SelectObject(layeredMemDc, layeredOldBitmap); } catch { }
            }
            layeredOldBitmap = IntPtr.Zero;
            if (layeredBitmap != IntPtr.Zero)
            {
                try { NativeMethods.DeleteObject(layeredBitmap); } catch { }
                layeredBitmap = IntPtr.Zero;
            }
            if (layeredMemDc != IntPtr.Zero)
            {
                try { NativeMethods.DeleteDC(layeredMemDc); } catch { }
                layeredMemDc = IntPtr.Zero;
            }
        }

        private bool TryInitLayeredCache(Bitmap bmp, IntPtr screenDc)
        {
            layeredMemDc = NativeMethods.CreateCompatibleDC(screenDc);
            if (layeredMemDc == IntPtr.Zero) return false;

            NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = bmp.Width;
            bmi.bmiHeader.biHeight = -bmp.Height; // top-down rows
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = NativeMethods.BI_RGB;

            IntPtr bits;
            layeredBitmap = NativeMethods.CreateDIBSection(layeredMemDc, ref bmi, NativeMethods.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
            if (layeredBitmap == IntPtr.Zero)
            {
                ReleaseLayeredCache();
                return false;
            }

            layeredOldBitmap = NativeMethods.SelectObject(layeredMemDc, layeredBitmap);
            layeredGraphics = Graphics.FromHdc(layeredMemDc);
            layeredGraphics.Clear(Color.Transparent);
            return true;
        }

        private void PushBitmapToLayeredWindow(Bitmap bmp)
        {
            if (!IsHandleCreated || IsDisposed) return;

            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);

            try
            {
                NativeMethods.SIZE size = new NativeMethods.SIZE(bmp.Width, bmp.Height);
                NativeMethods.POINT ptSrc = new NativeMethods.POINT(0, 0);
                NativeMethods.POINT ptDst = new NativeMethods.POINT(Left, Top);
                NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION
                {
                    BlendOp = NativeMethods.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = NativeMethods.AC_SRC_ALPHA
                };

                bool pushed = false;
                try
                {
                    if (layeredMemDc == IntPtr.Zero)
                        TryInitLayeredCache(bmp, screenDc);

                    if (layeredMemDc != IntPtr.Zero && layeredGraphics != null)
                    {
                        // Clear first so transparent pixels replace (not blend with) last frame.
                        layeredGraphics.Clear(Color.Transparent);
                        layeredGraphics.DrawImage(bmp, 0, 0);
                        NativeMethods.UpdateLayeredWindow(
                            Handle, screenDc, ref ptDst, ref size,
                            layeredMemDc, ref ptSrc, 0, ref blend, NativeMethods.ULW_ALPHA);
                        pushed = true;
                    }
                }
                catch
                {
                    pushed = false;
                    ReleaseLayeredCache();
                }

                if (!pushed)
                {
                    // Fallback: original per-frame GetHbitmap path (only if DIBSection failed).
                    IntPtr memDc = NativeMethods.CreateCompatibleDC(screenDc);
                    IntPtr hBitmap = IntPtr.Zero;
                    IntPtr oldBitmap = IntPtr.Zero;
                    try
                    {
                        hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                        oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);
                        NativeMethods.UpdateLayeredWindow(
                            Handle, screenDc, ref ptDst, ref size,
                            memDc, ref ptSrc, 0, ref blend, NativeMethods.ULW_ALPHA);
                    }
                    finally
                    {
                        if (oldBitmap != IntPtr.Zero)
                            NativeMethods.SelectObject(memDc, oldBitmap);
                        if (hBitmap != IntPtr.Zero)
                            NativeMethods.DeleteObject(hBitmap);
                        if (memDc != IntPtr.Zero)
                            NativeMethods.DeleteDC(memDc);
                    }
                }
            }
            finally
            {
                if (screenDc != IntPtr.Zero)
                    NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void StartBrowserTabScanner()
        {
            browserScannerThread = new Thread(BrowserTabScannerLoop);
            browserScannerThread.IsBackground = true;
            browserScannerThread.SetApartmentState(ApartmentState.MTA);
            browserScannerThread.Start();
        }

        private void BrowserTabScannerLoop()
        {
            int clearDebounceTicks = 0;
            while (!scannerStopping)
            {
                try
                {
                    int mode = browserHideMode;
                    bool fsHide = autoHideOnFullscreen;
                    if ((mode < 0 && !fsHide) || isHiddenToTray)
                    {
                        detectedBrowserAutoHide = false;
                        detectedFullscreenHide = false;
                        detectedBrowserTabCount = 0;
                        Thread.Sleep(550);
                        continue;
                    }

                    IntPtr selfHwnd = cachedSelfHwnd;
                    int centerX = notchScreenCenterX;
                    int topY = monTopScreen;
                    Rectangle monBounds = currentMonBounds;
                    int leftEdge = notchCompactLeft - PxI(38);  // +38px left buffer for '+' New Tab button!
                    int rightEdge = notchCompactRight + PxI(24);

                    NativeMethods.RECT topWinRect;
                    IntPtr topAppHwnd = FindFrontmostTopWindow(selfHwnd, centerX, topY, out topWinRect);
                    bool shouldHideNow = false;
                    bool thisTickFullscreen = false;
                    int tabCount = 0;

                    if (topAppHwnd != IntPtr.Zero)
                    {
                        // Fullscreen games & fullscreen video players (YouTube/Netflix/VLC/DirectX/Borderless games) have NO top tab strip!
                        // Never mistake game/movie frames or hidden background tabs for crowding tabs!
                        if (IsWindowTrueFullscreen(topAppHwnd, topWinRect, monBounds))
                        {
                            detectedBrowserTabCount = 0;
                            thisTickFullscreen = true;
                            shouldHideNow = fsHide;
                        }
                        else if (mode >= 0)
                        {
                            bool overlapsNotch = false;
                            bool anyTabBounds = false;
                            InspectWindowTopTabs(topAppHwnd, topWinRect, topY, leftEdge, rightEdge,
                                out tabCount, out overlapsNotch, out anyTabBounds);
                            detectedBrowserTabCount = tabCount;

                            if (mode == 0) // Smart Auto: tabs reach notch OR >= 5 tabs
                                shouldHideNow = overlapsNotch || (tabCount >= 5);
                            else if (mode == 1) // Sensitive: >= 3 tabs
                                shouldHideNow = overlapsNotch || (tabCount >= 3);
                            else if (mode == 2) // Medium: >= 5 tabs
                                shouldHideNow = overlapsNotch || (tabCount >= 5);
                            else if (mode == 3) // Many: >= 8 tabs
                                shouldHideNow = overlapsNotch || (tabCount >= 8);
                            else if (mode == 4) // Only when tabs physically reach notch
                                shouldHideNow = overlapsNotch || (!anyTabBounds && tabCount >= 6);
                        }
                    }
                    else
                    {
                        detectedBrowserTabCount = 0;
                    }

                    // Remember whether the current tuck is fullscreen-driven so the render tick can
                    // honor it even when the tab auto-hide mode itself is set to Off (v1.12.11).
                    detectedFullscreenHide = thisTickFullscreen && fsHide;

                    if (shouldHideNow)
                    {
                        clearDebounceTicks = 0;
                        detectedBrowserAutoHide = true;
                    }
                    else
                    {
                        if (detectedBrowserAutoHide)
                        {
                            clearDebounceTicks++;
                            if (clearDebounceTicks >= 2)
                            {
                                detectedBrowserAutoHide = false;
                                clearDebounceTicks = 0;
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore transient Win32 / UIA errors when windows close mid-enumeration
                }

                Thread.Sleep(550); // browser-tab scan 420ms -> 550ms (auto-hide reaction still sub-second)
            }
        }

        private static bool IsWindowTrueFullscreen(IntPtr hWnd, NativeMethods.RECT wr, Rectangle monBounds)
        {
            if (hWnd == IntPtr.Zero || monBounds.Width <= 0 || monBounds.Height <= 0)
                return false;

            // Must cover all 4 edges of the full monitor (not stopping above a visible taskbar)
            if (wr.Left > monBounds.Left || wr.Top > monBounds.Top ||
                wr.Right < monBounds.Right || wr.Bottom < monBounds.Bottom)
                return false;

            // Standard maximized desktop windows on Windows 10/11 have IsZoomed == true AND ~7-8px invisible DWM resize overhang
            bool zoomed = NativeMethods.IsZoomed(hWnd);
            bool hasDwmMaximizedOverhang = (wr.Top <= monBounds.Top - 4) && (wr.Left <= monBounds.Left - 4);
            if (zoomed && hasDwmMaximizedOverhang)
                return false;

            int style = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);
            bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
            if (!zoomed || !hasCaption)
                return true;

            return false;
        }

        private IntPtr FindFrontmostTopWindow(IntPtr selfHwnd, int probeX, int monTop, out NativeMethods.RECT foundRect)
        {
            IntPtr foundHwnd = IntPtr.Zero;
            NativeMethods.RECT matchedRect = new NativeMethods.RECT();
            int probeY = monTop + PxI(18);
            int maxTopAllowed = monTop + PxI(26);
            StringBuilder clsBuf = new StringBuilder(128);

            NativeMethods.EnumWindows((hWnd, lParam) =>
            {
                if (hWnd == IntPtr.Zero || hWnd == selfHwnd) return true;
                if (!NativeMethods.IsWindowVisible(hWnd) || NativeMethods.IsIconic(hWnd)) return true;

                int cloaked = 0;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0)
                    return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                if ((exStyle & NativeMethods.WS_EX_TRANSPARENT) != 0 || (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0)
                    return true;

                NativeMethods.RECT wr;
                if (!NativeMethods.GetWindowRect(hWnd, out wr)) return true;
                if ((wr.Right - wr.Left) < 260 || (wr.Bottom - wr.Top) < 140) return true;

                clsBuf.Length = 0;
                NativeMethods.GetClassName(hWnd, clsBuf, clsBuf.Capacity);
                string cls = clsBuf.ToString();
                // Ignore Desktop Wallpaper & Windows Taskbar shells
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                    return true;

                // Frontmost visible application window covering the top-center notch zone (any app: Browser, File Explorer, Terminal, Notepad, IDE, etc.)
                if (probeX >= wr.Left && probeX <= wr.Right && probeY >= wr.Top && probeY <= wr.Bottom)
                {
                    if (wr.Top <= maxTopAllowed)
                    {
                        foundHwnd = hWnd;
                        matchedRect = wr;
                    }
                    // Stop walking Z-order: this is the frontmost window at the notch position
                    return false;
                }

                return true;
            }, IntPtr.Zero);

            foundRect = matchedRect;
            return foundHwnd;
        }

        private void InspectWindowTopTabs(
            IntPtr appHwnd, NativeMethods.RECT winRect,
            int monTop, int overlapLeft, int overlapRight,
            out int tabCount, out bool overlapsNotch, out bool anyTabBounds)
        {
            tabCount = 0;
            overlapsNotch = false;
            anyTabBounds = false;

            // Pass 1: Inspect top-level window UIA hierarchy (Chrome, Edge, Firefox, Brave, WPF, Electron, Qt, etc.)
            try
            {
                AutomationElement root = AutomationElement.FromHandle(appHwnd);
                if (root != null)
                {
                    InspectAutomationRootForTopTabs(root, monTop, overlapLeft, overlapRight,
                        ref tabCount, ref overlapsNotch, ref anyTabBounds);
                }
            }
            catch
            {
            }

            // Pass 2: Inspect top-strip Child HWNDs (crosses WinUI 3 / XAML Islands boundary in Windows 11 File Explorer, Notepad, Windows Terminal!)
            if (tabCount == 0)
            {
                try
                {
                    List<IntPtr> topChildHwnds = new List<IntPtr>();
                    int maxChildTop = monTop + PxI(64);
                    int maxChildHeight = PxI(135);

                    NativeMethods.EnumChildWindows(appHwnd, (childHwnd, lParam) =>
                    {
                        if (childHwnd == IntPtr.Zero || !NativeMethods.IsWindowVisible(childHwnd))
                            return true;

                        NativeMethods.RECT cr;
                        if (!NativeMethods.GetWindowRect(childHwnd, out cr))
                            return true;

                        int cw = cr.Right - cr.Left;
                        int ch = cr.Bottom - cr.Top;
                        if (cw >= PxI(180) && ch >= PxI(20) && ch <= maxChildHeight && cr.Top <= maxChildTop)
                        {
                            topChildHwnds.Add(childHwnd);
                            if (topChildHwnds.Count >= 10)
                                return false;
                        }
                        return true;
                    }, IntPtr.Zero);

                    for (int i = 0; i < topChildHwnds.Count; i++)
                    {
                        try
                        {
                            AutomationElement childRoot = AutomationElement.FromHandle(topChildHwnds[i]);
                            if (childRoot != null)
                            {
                                int subCount = 0;
                                bool subOverlap = false;
                                bool subBounds = false;
                                InspectAutomationRootForTopTabs(childRoot, monTop, overlapLeft, overlapRight,
                                    ref subCount, ref subOverlap, ref subBounds);
                                if (subCount > tabCount)
                                {
                                    tabCount = subCount;
                                    overlapsNotch = overlapsNotch || subOverlap;
                                    anyTabBounds = anyTabBounds || subBounds;
                                }
                                else if (subOverlap)
                                {
                                    overlapsNotch = true;
                                }
                            }
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }
            }

            // Pass 3: Opera / Opera GX custom Chromium UI exposes tabs as Buttons (not TabItems),
            // so Pass 1/2 count 0 and the notch never tucks away. Targeted by process name only.
            if (tabCount == 0)
            {
                try
                {
                    string procName = GetProcessNameFast(appHwnd);
                    string pLow = (procName ?? "").ToLowerInvariant();
                    if (pLow.Contains("opera"))
                    {
                        AutomationElement operaRoot = AutomationElement.FromHandle(appHwnd);
                        if (operaRoot != null)
                        {
                            CountOperaStyleTopTabs(operaRoot, monTop, winRect.Right, overlapLeft, overlapRight,
                                ref tabCount, ref overlapsNotch, ref anyTabBounds);
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private void InspectAutomationRootForTopTabs(
            AutomationElement root, int monTop, int overlapLeft, int overlapRight,
            ref int tabCount, ref bool overlapsNotch, ref bool anyTabBounds)
        {
            TreeWalker walker = TreeWalker.ControlViewWalker;
            Queue<AutomationElement> queue = new Queue<AutomationElement>();
            Queue<int> depths = new Queue<int>();
            queue.Enqueue(root);
            depths.Enqueue(0);

            int visited = 0;
            float maxContainerTop = monTop + Px(88);
            float maxTabTop = monTop + Px(64);
            float maxTabHeight = Px(68);

            // Check root itself in case childHwnd IS a Tab control directly
            try
            {
                if (root.Current.ControlType == ControlType.Tab)
                {
                    CountTabItemsInStrip(root, maxTabTop, maxTabHeight, overlapLeft, overlapRight,
                        ref tabCount, ref overlapsNotch, ref anyTabBounds);
                    if (tabCount > 0) return;
                }
            }
            catch
            {
            }

            while (queue.Count > 0 && visited < 260)
            {
                AutomationElement cur = queue.Dequeue();
                int depth = depths.Dequeue();
                if (depth > 9) continue;

                AutomationElement child = null;
                try { child = walker.GetFirstChild(cur); } catch { continue; }

                while (child != null && visited < 260)
                {
                    visited++;
                    try
                    {
                        ControlType ct = child.Current.ControlType;
                        if (ct != ControlType.Document && ct != ControlType.List && ct != ControlType.DataGrid && ct != ControlType.Tree)
                        {
                            System.Windows.Rect r = child.Current.BoundingRectangle;
                            bool hasRect = !r.IsEmpty &&
                                           !double.IsNaN(r.Left) && !double.IsInfinity(r.Left) &&
                                           (r.Width > 1.0 || r.Height > 1.0);

                            if (ct == ControlType.Tab)
                            {
                                if (!hasRect || r.Top <= maxContainerTop)
                                {
                                    CountTabItemsInStrip(child, maxTabTop, maxTabHeight, overlapLeft, overlapRight,
                                        ref tabCount, ref overlapsNotch, ref anyTabBounds);
                                }
                            }
                            else if (ct == ControlType.TabItem)
                            {
                                bool isOffscreen = false;
                                try { isOffscreen = child.Current.IsOffscreen; } catch { }
                                if (!isOffscreen && hasRect &&
                                    r.Width >= Px(18) && r.Height >= Px(12) && r.Height <= maxTabHeight &&
                                    r.Top >= (monTop - Px(10)) && r.Top <= maxTabTop && r.Bottom >= (monTop + Px(12)))
                                {
                                    tabCount++;
                                    anyTabBounds = true;
                                    if (r.Right >= overlapLeft && r.Left <= overlapRight)
                                        overlapsNotch = true;
                                }
                            }
                            else if (!hasRect || r.Top <= maxContainerTop)
                            {
                                // Prune large body content panes starting below the top tab strip (e.g. Explorer folder file view or web viewport)
                                bool isBodyPane = hasRect &&
                                                  r.Top >= (monTop + Px(48)) &&
                                                  r.Height > Px(180);
                                if (!isBodyPane)
                                {
                                    queue.Enqueue(child);
                                    depths.Enqueue(depth + 1);
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    try { child = walker.GetNextSibling(child); } catch { break; }
                }
            }
        }

        private void CountTabItemsInStrip(
            AutomationElement stripEl, float maxTabTop, float maxTabHeight,
            int overlapLeft, int overlapRight,
            ref int tabCount, ref bool overlapsNotch, ref bool anyTabBounds)
        {
            int monTop = monTopScreen;
            TreeWalker walker = TreeWalker.ControlViewWalker;
            Queue<AutomationElement> q = new Queue<AutomationElement>();
            q.Enqueue(stripEl);
            int guard = 0;

            while (q.Count > 0 && guard < 180)
            {
                AutomationElement cur = q.Dequeue();
                AutomationElement ch = null;
                try { ch = walker.GetFirstChild(cur); } catch { continue; }

                while (ch != null && guard < 180)
                {
                    guard++;
                    try
                    {
                        ControlType ct = ch.Current.ControlType;
                        System.Windows.Rect r = ch.Current.BoundingRectangle;
                        bool hasRect = !r.IsEmpty &&
                                       !double.IsNaN(r.Left) && !double.IsInfinity(r.Left) &&
                                       (r.Width > 1.0 || r.Height > 1.0);

                        if (ct == ControlType.TabItem)
                        {
                            bool isOffscreen = false;
                            try { isOffscreen = ch.Current.IsOffscreen; } catch { }
                            if (!isOffscreen && hasRect &&
                                r.Width >= Px(18) && r.Height >= Px(12) && r.Height <= maxTabHeight &&
                                r.Top >= (monTop - Px(10)) && r.Top <= maxTabTop && r.Bottom >= (monTop + Px(12)))
                            {
                                tabCount++;
                                anyTabBounds = true;
                                if (r.Right >= overlapLeft && r.Left <= overlapRight)
                                    overlapsNotch = true;
                            }
                        }
                        else if (ct != ControlType.Document && ct != ControlType.Button)
                        {
                            q.Enqueue(ch);
                        }
                    }
                    catch
                    {
                    }

                    try { ch = walker.GetNextSibling(ch); } catch { break; }
                }
            }
        }

        // Pass 3 for Opera / Opera GX: their custom Chromium UI exposes tabs as Buttons/ListItems
        // (not TabItems), so the generic TabItem passes find 0 and the notch never tucks away.
        // Targeted strictly by process name so other apps are unaffected. Tab candidates must be
        // wide, named, on-screen buttons in the top strip, away from the window caption buttons.
        private void CountOperaStyleTopTabs(
            AutomationElement root, int monTop, int winRight, int overlapLeft, int overlapRight,
            ref int tabCount, ref bool overlapsNotch, ref bool anyTabBounds)
        {
            TreeWalker walker = TreeWalker.ControlViewWalker;
            Queue<AutomationElement> queue = new Queue<AutomationElement>();
            Queue<int> depths = new Queue<int>();
            queue.Enqueue(root);
            depths.Enqueue(0);
            HashSet<string> seen = new HashSet<string>();

            int visited = 0;
            float maxContainerTop = monTop + Px(88);
            float maxTabTop = monTop + Px(64);

            while (queue.Count > 0 && visited < 700)
            {
                AutomationElement cur = queue.Dequeue();
                int depth = depths.Dequeue();
                if (depth > 10) continue;

                AutomationElement child = null;
                try { child = walker.GetFirstChild(cur); } catch { continue; }

                while (child != null && visited < 700)
                {
                    visited++;
                    try
                    {
                        ControlType ct = child.Current.ControlType;
                        if (ct != ControlType.Document && ct != ControlType.List && ct != ControlType.DataGrid && ct != ControlType.Tree)
                        {
                            System.Windows.Rect r = child.Current.BoundingRectangle;
                            bool hasRect = !r.IsEmpty &&
                                           !double.IsNaN(r.Left) && !double.IsInfinity(r.Left) &&
                                           (r.Width > 1.0 || r.Height > 1.0);

                            bool isCandidateType = (ct == ControlType.Button || ct == ControlType.ListItem || ct == ControlType.TabItem);
                            if (isCandidateType && hasRect)
                            {
                                bool isOffscreen = false;
                                string elName = null;
                                try { isOffscreen = child.Current.IsOffscreen; } catch { }
                                try { elName = child.Current.Name; } catch { }

                                if (!isOffscreen && !string.IsNullOrEmpty(elName) &&
                                    r.Width >= Px(40) && r.Width <= Px(430) &&
                                    r.Height >= Px(18) && r.Height <= Px(56) &&
                                    r.Top >= (monTop - Px(10)) && r.Top <= maxTabTop &&
                                    r.Bottom >= (monTop + Px(14)) &&
                                    r.Left < winRight - Px(150))
                                {
                                    string key = ((int)Math.Round(r.Left)).ToString() + ":" + ((int)Math.Round(r.Top)).ToString();
                                    if (seen.Add(key))
                                    {
                                        tabCount++;
                                        anyTabBounds = true;
                                        if (r.Right >= overlapLeft && r.Left <= overlapRight)
                                            overlapsNotch = true;
                                    }
                                }
                            }
                            else if (!hasRect || r.Top <= maxContainerTop)
                            {
                                bool isBodyPane = hasRect &&
                                                  r.Top >= (monTop + Px(48)) &&
                                                  r.Height > Px(180);
                                if (!isBodyPane)
                                {
                                    queue.Enqueue(child);
                                    depths.Enqueue(depth + 1);
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    try { child = walker.GetNextSibling(child); } catch { break; }
                }
            }
        }

        private void StartMediaSessionScanner()
        {
            mediaScannerThread = new Thread(MediaScannerLoop);
            mediaScannerThread.IsBackground = true;
            mediaScannerThread.SetApartmentState(ApartmentState.MTA);
            mediaScannerThread.Start();
        }

        private void EnsureSmtcInitialized()
        {
            if (smtcInitTried) return;
            smtcInitTried = true;
            try
            {
                winRtAsyncInfoType =
                    Type.GetType("Windows.Foundation.IAsyncInfo, Windows.Foundation, ContentType=WindowsRuntime") ??
                    Type.GetType("Windows.Foundation.IAsyncInfo, Windows, ContentType=WindowsRuntime");

                smtcManagerType =
                    Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media, ContentType=WindowsRuntime") ??
                    Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows, ContentType=WindowsRuntime");

                if (smtcManagerType != null && winRtAsyncInfoType != null)
                {
                    MethodInfo reqMethod = smtcManagerType.GetMethod("RequestAsync", BindingFlags.Public | BindingFlags.Static);
                    if (reqMethod != null)
                    {
                        object asyncOp = reqMethod.Invoke(null, null);
                        smtcSessionManager = WaitWinRtOperation(asyncOp, reqMethod.ReturnType, 600);
                    }
                }
            }
            catch
            {
                smtcSessionManager = null;
            }
        }

        private object WaitWinRtOperation(object asyncOp, Type asyncOpInterfaceType, int timeoutMs)
        {
            if (asyncOp == null || winRtAsyncInfoType == null || asyncOpInterfaceType == null)
                return null;

            PropertyInfo statusProp = winRtAsyncInfoType.GetProperty("Status");
            MethodInfo getResults = asyncOpInterfaceType.GetMethod("GetResults");
            if (statusProp == null || getResults == null)
                return null;

            int waited = 0;
            while (waited < timeoutMs)
            {
                object stVal = statusProp.GetValue(asyncOp, null);
                int st = Convert.ToInt32(stVal);
                if (st == 1) // Completed
                {
                    return getResults.Invoke(asyncOp, null);
                }
                if (st == 2 || st == 3) // Canceled or Error
                {
                    return null;
                }
                Thread.Sleep(15);
                waited += 15;
            }
            return null;
        }

        private bool TryControlSmtcSession(string methodName)
        {
            try
            {
                if (smtcSessionManager == null || smtcManagerType == null)
                    return false;

                MethodInfo getSession = smtcManagerType.GetMethod("GetCurrentSession");
                if (getSession == null) return false;

                object session = getSession.Invoke(smtcSessionManager, null);
                if (session == null) return false;

                Type sessionType = getSession.ReturnType;
                MethodInfo actionMethod = sessionType.GetMethod(methodName);
                if (actionMethod == null) return false;

                object asyncOp = actionMethod.Invoke(session, null);
                object res = WaitWinRtOperation(asyncOp, actionMethod.ReturnType, 300);
                if (res is bool)
                    return (bool)res;
            }
            catch
            {
            }
            return false;
        }

        private static NativeMethods.IAudioMeterInformation TryCreateDefaultAudioMeter(ref NativeMethods.IMMDeviceEnumerator enumerator)
        {
            try
            {
                if (enumerator == null)
                {
                    enumerator = (NativeMethods.IMMDeviceEnumerator)(new NativeMethods.MMDeviceEnumeratorComObject());
                }

                NativeMethods.IMMDevice device = null;
                // eRender = 0, eMultimedia = 1 (fallback eConsole = 0)
                int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out device);
                if (hr != 0 || device == null)
                {
                    hr = enumerator.GetDefaultAudioEndpoint(0, 0, out device);
                }
                if (hr != 0 || device == null)
                    return null;

                try
                {
                    Guid iidMeter = typeof(NativeMethods.IAudioMeterInformation).GUID;
                    object meterObj;
                    int actHr = device.Activate(ref iidMeter, 23, IntPtr.Zero, out meterObj);
                    if (actHr == 0 && meterObj != null)
                    {
                        return meterObj as NativeMethods.IAudioMeterInformation;
                    }
                }
                finally
                {
                    try { Marshal.ReleaseComObject(device); } catch { }
                }
            }
            catch
            {
            }
            return null;
        }

        private void MediaScannerLoop()
        {
            EnsureSmtcInitialized();

            NativeMethods.IMMDeviceEnumerator audioEnumerator = null;
            NativeMethods.IAudioMeterInformation audioMeter = null;
            int endpointRefreshCounter = 0;
            int audioPeakHoldSlices = 0;

            try
            {
                while (!scannerStopping)
                {
                    // Refresh default Windows playback audio endpoint every ~3.2s (auto-tracks speaker/headphone switches!)
                    if (audioMeter == null || endpointRefreshCounter <= 0)
                    {
                        endpointRefreshCounter = 3;
                        NativeMethods.IAudioMeterInformation freshMeter = TryCreateDefaultAudioMeter(ref audioEnumerator);
                        if (freshMeter != null)
                        {
                            if (audioMeter != null && ! object.ReferenceEquals(audioMeter, freshMeter))
                            {
                                try { Marshal.ReleaseComObject(audioMeter); } catch { }
                            }
                            audioMeter = freshMeter;
                            audioMeterAvailable = true;
                        }
                        else if (audioMeter == null)
                        {
                            audioMeterAvailable = false;
                            systemAudioPeakActive = false;
                            liveAudioPeak = 0f;
                        }
                    }
                    else
                    {
                        endpointRefreshCounter--;
                    }

                    // Sample peak right before SMTC/Window title scan so paused tabs don't report active!
                    if (audioMeter != null)
                    {
                        float p0;
                        if (audioMeter.GetPeakValue(out p0) == 0 && p0 >= 0f)
                        {
                            liveAudioPeak = Math.Min(1f, p0);
                            if (p0 > 0.003f)
                                audioPeakHoldSlices = 7;
                            systemAudioPeakActive = (audioPeakHoldSlices > 0);
                        }
                        else
                        {
                            try { Marshal.ReleaseComObject(audioMeter); } catch { }
                            audioMeter = null;
                            audioMeterAvailable = false;
                        }
                    }

                    try
                    {
                        string foundTitle = "";
                        string foundArtist = "";
                        bool isPlaying = false;
                        bool usedSmtc = false;

                        // Layer 1: Native Windows 10/11 System Media Transport Controls (SMTC)
                        if (QuerySmtcNowPlaying(out foundTitle, out foundArtist, out isPlaying))
                        {
                            usedSmtc = true;
                            nowPlayingTitle = foundTitle;
                            nowPlayingArtist = foundArtist;
                            nowPlayingActive = audioMeterAvailable ? (isPlaying && systemAudioPeakActive) : isPlaying;
                        }
                        else if (QueryWindowTitleNowPlaying(out foundTitle, out foundArtist))
                        {
                            // Layer 2: Win32 Window Title Fallback (only mark active if real audio is playing!)
                            nowPlayingTitle = foundTitle;
                            nowPlayingArtist = foundArtist;
                            nowPlayingActive = audioMeterAvailable ? systemAudioPeakActive : false;
                        }
                        else
                        {
                            nowPlayingTitle = "";
                            nowPlayingArtist = "";
                            nowPlayingActive = false;
                        }

                        HandleTrackTimelineAndLyricsTrigger(foundTitle, foundArtist, usedSmtc);
                    }
                    catch
                    {
                    }

                    // Poll Core Audio peak meter at ~22 Hz (24 x 45ms = 1.08s) + fast SMTC seek check every ~270ms!
                    for (int slice = 0; slice < 24 && !scannerStopping; slice++)
                    {
                        if (audioMeter != null)
                        {
                            float peakVal;
                            int mHr = audioMeter.GetPeakValue(out peakVal);
                            if (mHr == 0 && peakVal >= 0f)
                            {
                                float clamped = Math.Min(1f, peakVal);
                                liveAudioPeak = clamped;
                                if (clamped > 0.003f)
                                {
                                    audioPeakHoldSlices = 7; // ~0.31s hold across micro-gaps between beats
                                }
                                else if (audioPeakHoldSlices > 0)
                                {
                                    audioPeakHoldSlices--;
                                }
                                systemAudioPeakActive = (audioPeakHoldSlices > 0);
                            }
                            else
                            {
                                try { Marshal.ReleaseComObject(audioMeter); } catch { }
                                audioMeter = null;
                                audioMeterAvailable = false;
                                systemAudioPeakActive = false;
                                liveAudioPeak = 0f;
                            }
                        }

                        AdvanceFallbackTrackClock();
                        if ((slice == 6 || slice == 12 || slice == 18) && !string.IsNullOrEmpty(nowPlayingTitle))
                        {
                            PollSmtcTimelineOnlyFast();
                        }

                        Thread.Sleep(45);
                    }
                }
            }
            finally
            {
                if (audioMeter != null)
                {
                    try { Marshal.ReleaseComObject(audioMeter); } catch { }
                }
                if (audioEnumerator != null)
                {
                    try { Marshal.ReleaseComObject(audioEnumerator); } catch { }
                }
            }
        }

        private bool QuerySmtcNowPlaying(out string title, out string artist, out bool isPlaying)
        {
            title = "";
            artist = "";
            isPlaying = false;

            if (smtcSessionManager == null || smtcManagerType == null)
                return false;

            try
            {
                MethodInfo getSession = smtcManagerType.GetMethod("GetCurrentSession");
                if (getSession == null) return false;

                object session = getSession.Invoke(smtcSessionManager, null);
                if (session == null) return false;

                Type sessionType = getSession.ReturnType;

                // Playback status: 4 = Playing, 5 = Paused
                MethodInfo getPb = sessionType.GetMethod("GetPlaybackInfo");
                if (getPb != null)
                {
                    object pbInfo = getPb.Invoke(session, null);
                    if (pbInfo != null)
                    {
                        PropertyInfo pbStatusProp = getPb.ReturnType.GetProperty("PlaybackStatus");
                        if (pbStatusProp != null)
                        {
                            int statusVal = Convert.ToInt32(pbStatusProp.GetValue(pbInfo, null));
                            isPlaying = (statusVal == 4);
                        }
                    }
                }

                UpdateSmtcTimelineFromSession(session, sessionType, isPlaying);

                MethodInfo tryGetProps = sessionType.GetMethod("TryGetMediaPropertiesAsync");
                if (tryGetProps == null) return false;

                object asyncProps = tryGetProps.Invoke(session, null);
                object props = WaitWinRtOperation(asyncProps, tryGetProps.ReturnType, 300);
                if (props == null) return false;

                Type propsType = props.GetType();
                // Resolve via interface/projected return type of GetResults()
                MethodInfo gr = tryGetProps.ReturnType.GetMethod("GetResults");
                if (gr != null && gr.ReturnType != null)
                    propsType = gr.ReturnType;

                PropertyInfo titleProp = propsType.GetProperty("Title");
                PropertyInfo artistProp = propsType.GetProperty("Artist");

                if (titleProp != null)
                    title = (titleProp.GetValue(props, null) as string ?? "").Trim();
                if (artistProp != null)
                    artist = (artistProp.GetValue(props, null) as string ?? "").Trim();

                if (string.IsNullOrEmpty(artist))
                {
                    PropertyInfo appProp = sessionType.GetProperty("SourceAppUserModelId");
                    if (appProp != null)
                    {
                        string appId = (appProp.GetValue(session, null) as string ?? "").Trim();
                        artist = CleanSourceAppName(appId);
                    }
                }

                return !string.IsNullOrEmpty(title);
            }
            catch
            {
                return false;
            }
        }

        // =========================================================================
        // REAL-TIME SYNCED LYRICS ENGINE (SMTC Timeline + LRCLIB + .LRC Parser)
        // =========================================================================

        private bool HasActiveCompactMiniLyric()
        {
            return showCompactLyrics &&
                   IsAudioCurrentlyPlaying() &&
                   !string.IsNullOrEmpty(nowPlayingTitle) &&
                   !string.IsNullOrEmpty(currentLyricText) &&
                   currentLyricText != "♪ • • • ♪";
        }

        private static string FormatMmSs(double sec)
        {
            if (double.IsNaN(sec) || double.IsInfinity(sec) || sec < 0.0) sec = 0.0;
            int total = (int)Math.Floor(sec);
            int mins = total / 60;
            int secs = total % 60;
            return string.Format("{0:00}:{1:00}", mins, secs);
        }

        private static string FormatSignedOffset(double sec)
        {
            if (sec >= 0.0) return string.Format("+{0:0.0}s", sec);
            return string.Format("{0:0.0}s", sec);
        }

        private void UpdateSmtcTimelineFromSession(object session, Type sessionType, bool isPlaying)
        {
            try
            {
                MethodInfo getTl = sessionType.GetMethod("GetTimelineProperties");
                if (getTl == null) return;

                object tlObj = getTl.Invoke(session, null);
                if (tlObj == null) return;

                Type tlType = getTl.ReturnType;
                PropertyInfo posProp = tlType.GetProperty("Position");
                PropertyInfo startProp = tlType.GetProperty("StartTime");
                PropertyInfo endProp = tlType.GetProperty("EndTime");
                PropertyInfo updProp = tlType.GetProperty("LastUpdatedTime");

                double posSec = (posProp != null) ? ((TimeSpan)posProp.GetValue(tlObj, null)).TotalSeconds : 0.0;
                double startSec = (startProp != null) ? ((TimeSpan)startProp.GetValue(tlObj, null)).TotalSeconds : 0.0;
                double endSec = (endProp != null) ? ((TimeSpan)endProp.GetValue(tlObj, null)).TotalSeconds : 0.0;
                DateTimeOffset lastUpd = (updProp != null) ? (DateTimeOffset)updProp.GetValue(tlObj, null) : DateTimeOffset.MinValue;

                double dur = Math.Max(0.0, endSec - startSec);
                double relPos = Math.Max(0.0, posSec - startSec);

                lock (timelineLock)
                {
                    if (dur <= 0.1 && relPos <= 0.01)
                    {
                        smtcHasTimeline = false;
                        smtcIsPlayingState = isPlaying;
                        return;
                    }

                    DateTime nowUtc = DateTime.UtcNow;
                    bool usedSdkTimestamp = false;

                    if (lastUpd.Year >= 2015)
                    {
                        double age = (nowUtc - lastUpd.UtcDateTime).TotalSeconds;
                        double projected = isPlaying ? (relPos + Math.Max(0.0, age)) : relPos;
                        if (age >= -2.0 && age <= 3600.0 && (dur <= 1.0 || projected <= dur + 5.0))
                        {
                            smtcAnchorPosSec = projected;
                            smtcAnchorUtc = nowUtc;
                            lastRawSmtcPosSec = relPos;
                            usedSdkTimestamp = true;
                        }
                    }

                    if (!usedSdkTimestamp)
                    {
                        if (!smtcHasTimeline || Math.Abs(relPos - lastRawSmtcPosSec) > 0.08 || smtcIsPlayingState != isPlaying)
                        {
                            lastRawSmtcPosSec = relPos;
                            smtcAnchorPosSec = relPos;
                            smtcAnchorUtc = nowUtc;
                        }
                    }

                    smtcDurationSec = dur;
                    smtcHasTimeline = true;
                    smtcIsPlayingState = isPlaying;
                }
            }
            catch
            {
            }
        }

        private void PollSmtcTimelineOnlyFast()
        {
            if (smtcSessionManager == null || smtcManagerType == null) return;
            try
            {
                MethodInfo getSession = smtcManagerType.GetMethod("GetCurrentSession");
                if (getSession == null) return;

                object session = getSession.Invoke(smtcSessionManager, null);
                if (session == null) return;

                Type sessionType = getSession.ReturnType;
                bool isPlaying = false;
                MethodInfo getPb = sessionType.GetMethod("GetPlaybackInfo");
                if (getPb != null)
                {
                    object pbInfo = getPb.Invoke(session, null);
                    if (pbInfo != null)
                    {
                        PropertyInfo pbStatusProp = getPb.ReturnType.GetProperty("PlaybackStatus");
                        if (pbStatusProp != null)
                        {
                            isPlaying = (Convert.ToInt32(pbStatusProp.GetValue(pbInfo, null)) == 4);
                        }
                    }
                }
                UpdateSmtcTimelineFromSession(session, sessionType, isPlaying);
            }
            catch
            {
            }
        }

        private void AdvanceFallbackTrackClock()
        {
            DateTime nowUtc = DateTime.UtcNow;
            lock (timelineLock)
            {
                double dt = (nowUtc - fallbackLastUtc).TotalSeconds;
                fallbackLastUtc = nowUtc;
                if (!smtcHasTimeline && !string.IsNullOrEmpty(timelineTrackKey) && dt > 0.0 && dt < 2.0)
                {
                    if (IsAudioCurrentlyPlaying())
                    {
                        fallbackTrackPosSec += dt;
                    }
                }
            }
        }

        private void HandleTrackTimelineAndLyricsTrigger(string title, string artist, bool usedSmtc)
        {
            if (string.IsNullOrEmpty(title))
            {
                lock (timelineLock)
                {
                    timelineTrackKey = "";
                    smtcHasTimeline = false;
                    smtcDurationSec = 0.0;
                    smtcAnchorPosSec = 0.0;
                    fallbackTrackPosSec = 0.0;
                }
                lock (lyricsLock)
                {
                    lyricsCurrentKey = "";
                    lyricsSourceName = "";
                    activeLyricsList.Clear();
                    activeRomaLyricsList.Clear();
                    lyricsIsFetching = false;
                    lyricsIsInstrumental = false;
                    lyricsNotFound = false;
                }
                return;
            }

            string trackKey = title.Trim() + "||" + (artist ?? "").Trim();
            double knownDuration = 0.0;
            bool isNewTrack = false;

            lock (timelineLock)
            {
                if (!usedSmtc)
                    smtcHasTimeline = false;

                if (!string.Equals(timelineTrackKey, trackKey, StringComparison.OrdinalIgnoreCase))
                {
                    timelineTrackKey = trackKey;
                    fallbackTrackPosSec = 0.0;
                    fallbackLastUtc = DateTime.UtcNow;
                    if (!usedSmtc)
                    {
                        smtcDurationSec = 0.0;
                        smtcAnchorPosSec = 0.0;
                    }
                    isNewTrack = true;
                }
                knownDuration = smtcDurationSec;
            }

            if (isNewTrack)
            {
                lyricOffsetSec = 0.0;
            }

            EnsureLyricsForTrack(title, artist, knownDuration, false);
        }

        private double GetCurrentPlaybackPositionSec(out double totalDurationSec)
        {
            lock (timelineLock)
            {
                totalDurationSec = smtcDurationSec;
                if (smtcHasTimeline)
                {
                    double pos = smtcAnchorPosSec;
                    bool advancing = smtcIsPlayingState && (!audioMeterAvailable || systemAudioPeakActive);
                    if (advancing)
                    {
                        pos += Math.Max(0.0, (DateTime.UtcNow - smtcAnchorUtc).TotalSeconds);
                    }
                    if (smtcDurationSec > 1.0 && pos > smtcDurationSec)
                        pos = smtcDurationSec;
                    return Math.Max(0.0, pos);
                }
                return Math.Max(0.0, fallbackTrackPosSec);
            }
        }

        private void UpdateActiveSyncedLyricFrame(float dt)
        {
            if (lyricSlideAnim < 1f)
                lyricSlideAnim = Math.Min(1f, lyricSlideAnim + dt * 4.4f);

            if (IsAudioCurrentlyPlaying())
                lyricMarqueeTimer += dt;

            if (string.IsNullOrEmpty(nowPlayingTitle))
            {
                currentLyricIndex = -1;
                prevLyricText = "";
                currentLyricText = "";
                currentOrigSubText = "";
                nextLyricText = "";
                liveDisplayPosSec = 0.0;
                liveDisplayDurSec = 0.0;
                return;
            }

            double durSec;
            double posSec = GetCurrentPlaybackPositionSec(out durSec);
            liveDisplayPosSec = posSec;
            liveDisplayDurSec = durSec;

            double effectiveTime = posSec + lyricOffsetSec + 0.08;

            lock (lyricsLock)
            {
                bool useRoma = preferRomanizedLyrics && (activeRomaLyricsList.Count > 0);
                List<LyricEntry> primaryList = useRoma ? activeRomaLyricsList : activeLyricsList;
                int count = primaryList.Count;
                if (count == 0)
                {
                    currentLyricIndex = -1;
                    prevLyricText = "";
                    currentLyricText = "";
                    currentOrigSubText = "";
                    nextLyricText = "";
                    return;
                }

                int foundIdx = BinarySearchLyricIndex(primaryList, effectiveTime);
                if (foundIdx != currentLyricIndex)
                {
                    currentLyricIndex = foundIdx;
                    lyricSlideAnim = 0f;
                    lyricMarqueeTimer = 0f;
                }

                prevLyricText = (foundIdx > 0) ? primaryList[foundIdx - 1].Text : "";
                currentLyricText = (foundIdx >= 0) ? primaryList[foundIdx].Text : "♪ • • • ♪";
                nextLyricText = (foundIdx + 1 < count) ? primaryList[foundIdx + 1].Text : "";

                if (useRoma && activeLyricsList.Count > 0)
                {
                    int origIdx = BinarySearchLyricIndex(activeLyricsList, effectiveTime);
                    string origLine = (origIdx >= 0) ? activeLyricsList[origIdx].Text : "";
                    currentOrigSubText = (origLine != "♪ • • • ♪" && !string.Equals(origLine, currentLyricText, StringComparison.OrdinalIgnoreCase))
                        ? origLine
                        : "";
                }
                else
                {
                    currentOrigSubText = "";
                }
            }
        }

        private static int BinarySearchLyricIndex(List<LyricEntry> lines, double effectiveTime)
        {
            int lo = 0;
            int hi = lines.Count - 1;
            int foundIdx = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (lines[mid].TimeSec <= effectiveTime)
                {
                    foundIdx = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return foundIdx;
        }

        private void EnsureLyricsForTrack(string rawTitle, string rawArtist, double durationSec, bool forceRefetch)
        {
            if (string.IsNullOrEmpty(rawTitle)) return;
            string key = rawTitle.Trim() + "||" + (rawArtist ?? "").Trim();

            int myGen;
            lock (lyricsLock)
            {
                if (!forceRefetch && string.Equals(lyricsCurrentKey, key, StringComparison.OrdinalIgnoreCase))
                    return;

                lyricsCurrentKey = key;
                if (!forceRefetch && lyricsCache.ContainsKey(key))
                {
                    ApplyCachedLyricsLocked(lyricsCache[key]);
                    return;
                }

                activeLyricsList.Clear();
                activeRomaLyricsList.Clear();
                lyricsSourceName = "";
                lyricsIsFetching = true;
                lyricsIsSynced = false;
                lyricsIsInstrumental = false;
                lyricsNotFound = false;
                currentLyricIndex = -1;
                prevLyricText = "";
                currentLyricText = "";
                currentOrigSubText = "";
                nextLyricText = "";
                myGen = ++lyricsRequestGen;
            }

            Thread fetchThread = new Thread(() =>
            {
                CachedLyricsData fetched = FetchBestLyricsMultiSource(rawTitle, rawArtist, durationSec);
                lock (lyricsLock)
                {
                    // Bound lyrics RAM: keep at most 24 tracks, evict one entry at a time
                    // instead of the old ">40 then clear everything" spike. (Safe subset of v1.12.2, kept in v1.12.4)
                    if (!lyricsCache.ContainsKey(key))
                    {
                        while (lyricsCache.Count >= 24)
                        {
                            string victim = null;
                            foreach (string k in lyricsCache.Keys) { victim = k; break; }
                            if (victim == null) break;
                            lyricsCache.Remove(victim);
                        }
                    }
                    lyricsCache[key] = fetched;

                    if (myGen == lyricsRequestGen && string.Equals(lyricsCurrentKey, key, StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyCachedLyricsLocked(fetched);
                    }
                }
            });
            fetchThread.IsBackground = true;
            fetchThread.Start();
        }

        private void ApplyCachedLyricsLocked(CachedLyricsData data)
        {
            lyricsIsFetching = false;
            activeLyricsList.Clear();
            activeRomaLyricsList.Clear();
            lyricsSourceName = (data != null && !string.IsNullOrEmpty(data.SourceName)) ? data.SourceName : "";
            if (data != null && data.IsInstrumental)
            {
                lyricsIsInstrumental = true;
                lyricsIsSynced = true;
                lyricsNotFound = false;
                return;
            }
            if (data != null && data.Found && data.Lines != null && data.Lines.Count > 0)
            {
                activeLyricsList.AddRange(data.Lines);
                if (data.RomaLines != null && data.RomaLines.Count > 0)
                    activeRomaLyricsList.AddRange(data.RomaLines);
                lyricsIsSynced = data.IsSynced;
                lyricsIsInstrumental = false;
                lyricsNotFound = false;
            }
            else
            {
                lyricsSourceName = "";
                lyricsIsSynced = false;
                lyricsIsInstrumental = false;
                lyricsNotFound = true;
            }
        }

        private static bool ContainsJapaneseOrKorean(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                // Hiragana, Katakana, CJK Kanji, Hangul Jamo, Hangul Syllables
                if ((c >= '\u3040' && c <= '\u30FF') ||
                    (c >= '\u4E00' && c <= '\u9FFF') ||
                    (c >= '\u3130' && c <= '\u318F') ||
                    (c >= '\uAC00' && c <= '\uD7AF'))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool LyricsContainJapaneseOrKorean(List<LyricEntry> lines)
        {
            if (lines == null) return false;
            for (int i = 0; i < lines.Count && i < 16; i++)
            {
                if (ContainsJapaneseOrKorean(lines[i].Text))
                    return true;
            }
            return false;
        }

        private static CachedLyricsData FetchBestLyricsMultiSource(string rawTitle, string rawArtist, double durationSec)
        {
            EnableTls12();
            string cleanTrack;
            string cleanArtist;
            string altTrackNoFeat;
            CleanTrackAndArtistForLyrics(rawTitle, rawArtist, out cleanTrack, out cleanArtist, out altTrackNoFeat);

            if (string.IsNullOrEmpty(cleanTrack))
                return new CachedLyricsData { Found = false };

            bool isAsianScriptQuery = ContainsJapaneseOrKorean(cleanTrack) ||
                                      ContainsJapaneseOrKorean(cleanArtist) ||
                                      ContainsJapaneseOrKorean(rawTitle) ||
                                      ContainsJapaneseOrKorean(rawArtist);

            CachedLyricsData bestPlainFallback = null;

            // 1. If query contains Japanese / Korean script (J-Pop / K-Pop / Anime / Vocaloid), query NetEase FIRST
            //    because NetEase has massive millisecond-synced J-Pop & K-Pop LRC + Romaji/Romanized lyrics (romalrc)!
            if (isAsianScriptQuery)
            {
                CachedLyricsData neteaseRes = FetchLyricsFromNetEase(cleanTrack, cleanArtist, altTrackNoFeat, durationSec);
                if (neteaseRes != null && neteaseRes.Found && neteaseRes.IsSynced)
                    return neteaseRes;
                if (neteaseRes != null && neteaseRes.Found && bestPlainFallback == null)
                    bestPlainFallback = neteaseRes;
            }

            // 2. Query LRCLIB (fast global open-source LRC database)
            CachedLyricsData lrcLibRes = FetchBestLyricsFromLrclib(cleanTrack, cleanArtist, altTrackNoFeat, durationSec);
            if (lrcLibRes != null && lrcLibRes.Found && lrcLibRes.IsSynced)
            {
                // If LRCLIB returned Japanese/Korean lyrics (e.g. Spotify title was Romanized "YOASOBI - Idol" or "aespa - Supernova"),
                // enrich with NetEase's Romanized sing-along lyrics (romalrc) if available!
                if (!lrcLibRes.IsInstrumental && LyricsContainJapaneseOrKorean(lrcLibRes.Lines))
                {
                    CachedLyricsData neRoma = FetchLyricsFromNetEase(cleanTrack, cleanArtist, altTrackNoFeat, durationSec);
                    if (neRoma != null && neRoma.RomaLines != null && neRoma.RomaLines.Count >= 2)
                    {
                        lrcLibRes.RomaLines = neRoma.RomaLines;
                    }
                }
                return lrcLibRes;
            }
            if (lrcLibRes != null && lrcLibRes.Found && bestPlainFallback == null)
                bestPlainFallback = lrcLibRes;

            // 3. Query NetEase Cloud Music if not queried yet (catches English-titled J-Pop & K-Pop like "ILLIT - Magnetic", "LE SSERAFIM - CRAZY", "YOASOBI - Idol")
            if (!isAsianScriptQuery)
            {
                CachedLyricsData neteaseRes = FetchLyricsFromNetEase(cleanTrack, cleanArtist, altTrackNoFeat, durationSec);
                if (neteaseRes != null && neteaseRes.Found && neteaseRes.IsSynced)
                    return neteaseRes;
                if (neteaseRes != null && neteaseRes.Found && bestPlainFallback == null)
                    bestPlainFallback = neteaseRes;
            }

            // 4. Query KuGou Music LRC API (third independent J-Pop / K-Pop / Anime / Global synced LRC catalog!)
            CachedLyricsData kugouRes = FetchLyricsFromKuGou(cleanTrack, cleanArtist, altTrackNoFeat, durationSec);
            if (kugouRes != null && kugouRes.Found && kugouRes.IsSynced)
                return kugouRes;

            if (bestPlainFallback != null)
                return bestPlainFallback;

            return new CachedLyricsData { Found = false };
        }

        private static int ScoreCandidateSong(string candTrack, string candArtist, double candDurSec, string cleanTrack, string cleanArtist, string altTrackNoFeat, double targetDurSec)
        {
            int score = 0;
            if (!string.IsNullOrEmpty(candTrack))
            {
                string ct = candTrack.Trim();
                if (string.Equals(ct, cleanTrack, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(altTrackNoFeat) && string.Equals(ct, altTrackNoFeat, StringComparison.OrdinalIgnoreCase)))
                {
                    score += 260;
                }
                else if (ct.IndexOf(cleanTrack, StringComparison.OrdinalIgnoreCase) >= 0 ||
                         cleanTrack.IndexOf(ct, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score += 145;
                }

                // Penalize live/cover/remix/inst variants if original query didn't ask for them
                bool queryWantsLive = cleanTrack.IndexOf("live", StringComparison.OrdinalIgnoreCase) >= 0;
                bool queryWantsInst = cleanTrack.IndexOf("inst", StringComparison.OrdinalIgnoreCase) >= 0;
                bool queryWantsRemix = cleanTrack.IndexOf("remix", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!queryWantsLive && ct.IndexOf("live", StringComparison.OrdinalIgnoreCase) >= 0) score -= 75;
                if (!queryWantsInst && (ct.IndexOf("inst", StringComparison.OrdinalIgnoreCase) >= 0 || ct.IndexOf("off vocal", StringComparison.OrdinalIgnoreCase) >= 0)) score -= 180;
                if (!queryWantsRemix && ct.IndexOf("remix", StringComparison.OrdinalIgnoreCase) >= 0) score -= 90;
            }

            if (!string.IsNullOrEmpty(cleanArtist) && !string.IsNullOrEmpty(candArtist))
            {
                if (candArtist.IndexOf(cleanArtist, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cleanArtist.IndexOf(candArtist, StringComparison.OrdinalIgnoreCase) >= 0)
                    score += 240;
                else
                    score -= 85;
            }

            if (targetDurSec > 10.0 && candDurSec > 10.0)
            {
                double diff = Math.Abs(candDurSec - targetDurSec);
                if (diff <= 3.5) score += 280;
                else if (diff <= 10.0) score += 150;
                else if (diff <= 22.0) score += 40;
                else score -= 110;
            }

            return score;
        }

        private static CachedLyricsData FetchLyricsFromNetEase(string cleanTrack, string cleanArtist, string altTrackNoFeat, double durationSec)
        {
            try
            {
                List<string> queries = new List<string>(2);
                if (!string.IsNullOrEmpty(cleanArtist))
                    queries.Add(cleanArtist + " " + cleanTrack);
                queries.Add(cleanTrack);

                CachedLyricsData bestPlain = null;

                for (int qIdx = 0; qIdx < queries.Count; qIdx++)
                {
                    string postBody = "s=" + Uri.EscapeDataString(queries[qIdx]) + "&type=1&offset=0&limit=6";
                    string searchJson = HttpPostFormJson("https://music.163.com/api/search/get", postBody, "https://music.163.com/");
                    if (string.IsNullOrEmpty(searchJson)) continue;

                    List<string> songs = ExtractJsonArrayObjects(searchJson, "songs");
                    if (songs.Count == 0) continue;

                    // Sort candidate songs by relevance + duration match
                    int bestSongScore = int.MinValue;
                    List<KeyValuePair<int, long>> rankedIds = new List<KeyValuePair<int, long>>();

                    for (int i = 0; i < songs.Count; i++)
                    {
                        string sObj = songs[i];
                        long sid = ReadJsonLongField(sObj, "id");
                        if (sid <= 0) continue;

                        string sName = ReadJsonStringField(sObj, "name") ?? "";
                        double sDurSec = ReadJsonDoubleField(sObj, "duration") / 1000.0;

                        string sArtist = "";
                        List<string> artistObjs = ExtractJsonArrayObjects(sObj, "artists");
                        for (int a = 0; a < artistObjs.Count; a++)
                        {
                            string an = ReadJsonStringField(artistObjs[a], "name");
                            if (!string.IsNullOrEmpty(an))
                                sArtist = string.IsNullOrEmpty(sArtist) ? an : (sArtist + "/" + an);
                        }

                        int sc = ScoreCandidateSong(sName, sArtist, sDurSec, cleanTrack, cleanArtist, altTrackNoFeat, durationSec);
                        rankedIds.Add(new KeyValuePair<int, long>(sc, sid));
                        if (sc > bestSongScore) bestSongScore = sc;
                    }

                    rankedIds.Sort((a, b) => b.Key.CompareTo(a.Key));

                    // Check top 3 highest-scoring songs on NetEase for synced LRC + romalrc
                    for (int r = 0; r < rankedIds.Count && r < 3; r++)
                    {
                        if (rankedIds[r].Key < -60) continue;
                        long songId = rankedIds[r].Value;
                        string lyricUrl = "https://music.163.com/api/song/lyric?os=pc&id=" + songId + "&lv=-1&kv=-1&tv=-1&rv=-1";
                        string lyricJson = HttpGetJsonWithHeaders(lyricUrl, "https://music.163.com/");
                        if (string.IsNullOrEmpty(lyricJson)) continue;

                        string lrcSub = ExtractJsonNamedObject(lyricJson, "lrc");
                        string rawLrc = !string.IsNullOrEmpty(lrcSub) ? ReadJsonStringField(lrcSub, "lyric") : null;
                        if (string.IsNullOrEmpty(rawLrc)) continue;

                        string romaSub = ExtractJsonNamedObject(lyricJson, "romalrc");
                        string rawRoma = !string.IsNullOrEmpty(romaSub) ? ReadJsonStringField(romaSub, "lyric") : null;
                        List<LyricEntry> parsedRoma = !string.IsNullOrEmpty(rawRoma) ? ParseSyncedLrc(rawRoma) : new List<LyricEntry>();
                        // Discard sparse/empty roma lists
                        if (parsedRoma.Count < 2) parsedRoma.Clear();

                        List<LyricEntry> parsedLrc = ParseSyncedLrc(rawLrc);
                        if (parsedLrc.Count >= 2)
                        {
                            return new CachedLyricsData
                            {
                                Found = true,
                                IsSynced = true,
                                IsInstrumental = false,
                                SourceName = "NetEase",
                                Lines = parsedLrc,
                                RomaLines = parsedRoma
                            };
                        }
                        else if (bestPlain == null)
                        {
                            double estDur = (durationSec > 20.0) ? durationSec : 200.0;
                            List<LyricEntry> plainLines = BuildEstimatedLinesFromPlainLyrics(rawLrc, estDur);
                            if (plainLines.Count >= 2)
                            {
                                bestPlain = new CachedLyricsData
                                {
                                    Found = true,
                                    IsSynced = false,
                                    IsInstrumental = false,
                                    SourceName = "NetEase",
                                    Lines = plainLines
                                };
                            }
                        }
                    }
                }

                return bestPlain;
            }
            catch
            {
                return null;
            }
        }

        private static CachedLyricsData FetchLyricsFromKuGou(string cleanTrack, string cleanArtist, string altTrackNoFeat, double durationSec)
        {
            try
            {
                string keyword = string.IsNullOrEmpty(cleanArtist) ? cleanTrack : (cleanArtist + " " + cleanTrack);
                string searchUrl = "http://mobilecdn.kugou.com/api/v3/search/song?format=json&keyword=" +
                                   Uri.EscapeDataString(keyword) + "&page=1&pagesize=5&showtype=1";
                string searchJson = HttpGetJsonWithHeaders(searchUrl, null);
                if (string.IsNullOrEmpty(searchJson)) return null;

                List<string> infos = ExtractJsonArrayObjects(searchJson, "info");
                if (infos.Count == 0) return null;

                int bestScore = int.MinValue;
                string bestHash = null;
                int bestDurMs = 0;

                for (int i = 0; i < infos.Count; i++)
                {
                    string item = infos[i];
                    string sName = ReadJsonStringField(item, "songname") ?? "";
                    string sSinger = ReadJsonStringField(item, "singername") ?? "";
                    double sDur = ReadJsonDoubleField(item, "duration");
                    string sHash = ReadJsonStringField(item, "hash");
                    if (string.IsNullOrEmpty(sHash)) continue;

                    int sc = ScoreCandidateSong(sName, sSinger, sDur, cleanTrack, cleanArtist, altTrackNoFeat, durationSec);
                    if (sc > bestScore)
                    {
                        bestScore = sc;
                        bestHash = sHash;
                        bestDurMs = (int)Math.Round(Math.Max(1.0, sDur) * 1000.0);
                    }
                }

                if (string.IsNullOrEmpty(bestHash) || bestScore < -60)
                    return null;

                string krcSearchUrl = "https://krcs.kugou.com/search?ver=1&man=yes&client=mobi&keyword=&duration=" +
                                      bestDurMs + "&hash=" + Uri.EscapeDataString(bestHash) + "&album_audio_id=";
                string krcJson = HttpGetJsonWithHeaders(krcSearchUrl, null);
                if (string.IsNullOrEmpty(krcJson)) return null;

                List<string> cands = ExtractJsonArrayObjects(krcJson, "candidates");
                if (cands.Count == 0) return null;

                string candId = ReadJsonStringOrScalarField(cands[0], "id");
                string accessKey = ReadJsonStringField(cands[0], "accesskey");
                if (string.IsNullOrEmpty(candId) || string.IsNullOrEmpty(accessKey))
                    return null;

                string dlUrl = "https://lyrics.kugou.com/download?ver=1&client=pc&id=" + Uri.EscapeDataString(candId) +
                               "&accesskey=" + Uri.EscapeDataString(accessKey) + "&fmt=lrc&charset=utf8";
                string dlJson = HttpGetJsonWithHeaders(dlUrl, null);
                if (string.IsNullOrEmpty(dlJson)) return null;

                string b64Content = ReadJsonStringField(dlJson, "content");
                if (string.IsNullOrEmpty(b64Content)) return null;

                byte[] rawBytes = Convert.FromBase64String(b64Content);
                string decodedLrc = Encoding.UTF8.GetString(rawBytes).TrimStart('\uFEFF');
                List<LyricEntry> parsed = ParseSyncedLrc(decodedLrc);
                if (parsed.Count >= 2)
                {
                    return new CachedLyricsData
                    {
                        Found = true,
                        IsSynced = true,
                        IsInstrumental = false,
                        SourceName = "KuGou",
                        Lines = parsed
                    };
                }
            }
            catch
            {
            }
            return null;
        }

        private static CachedLyricsData FetchBestLyricsFromLrclib(string cleanTrack, string cleanArtist, string altTrackNoFeat, double durationSec)
        {
            CachedLyricsData emptyResult = new CachedLyricsData { Found = false };
            try
            {
                if (string.IsNullOrEmpty(cleanTrack))
                    return emptyResult;

                List<string> urls = new List<string>(3);
                if (!string.IsNullOrEmpty(cleanArtist))
                {
                    urls.Add("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(cleanTrack) +
                             "&artist_name=" + Uri.EscapeDataString(cleanArtist));
                    urls.Add("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(cleanArtist + " " + cleanTrack));
                }
                else
                {
                    urls.Add("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(cleanTrack));
                }

                if (!string.IsNullOrEmpty(altTrackNoFeat) && !string.Equals(altTrackNoFeat, cleanTrack, StringComparison.OrdinalIgnoreCase))
                {
                    string qAlt = string.IsNullOrEmpty(cleanArtist) ? altTrackNoFeat : (cleanArtist + " " + altTrackNoFeat);
                    urls.Add("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(qAlt));
                }

                CachedLyricsData bestPlainFallback = null;

                for (int u = 0; u < urls.Count; u++)
                {
                    string json = HttpGetLrclibJson(urls[u]);
                    if (string.IsNullOrEmpty(json)) continue;

                    List<string> objects = SplitTopLevelJsonObjects(json);
                    if (objects.Count == 0) continue;

                    int bestScore = int.MinValue;
                    CachedLyricsData bestSynced = null;

                    for (int i = 0; i < objects.Count; i++)
                    {
                        string obj = objects[i];
                        bool instrumental = ReadJsonBoolField(obj, "instrumental");
                        string candTrack = ReadJsonStringField(obj, "trackName");
                        string candArtist = ReadJsonStringField(obj, "artistName");
                        double candDur = ReadJsonDoubleField(obj, "duration");
                        string syncedLrc = ReadJsonStringField(obj, "syncedLyrics");
                        string plainLrc = ReadJsonStringField(obj, "plainLyrics");

                        int score = ScoreCandidateSong(candTrack, candArtist, candDur, cleanTrack, cleanArtist, altTrackNoFeat, durationSec);

                        if (!string.IsNullOrEmpty(syncedLrc))
                        {
                            List<LyricEntry> parsed = ParseSyncedLrc(syncedLrc);
                            if (parsed.Count >= 2)
                            {
                                int totalScore = score + 1000;
                                if (totalScore > bestScore)
                                {
                                    bestScore = totalScore;
                                    bestSynced = new CachedLyricsData
                                    {
                                        Found = true,
                                        IsSynced = true,
                                        IsInstrumental = false,
                                        SourceName = "LRCLIB",
                                        Lines = parsed
                                    };
                                }
                            }
                        }
                        else if (instrumental && score >= 220 && bestSynced == null)
                        {
                            bestSynced = new CachedLyricsData
                            {
                                Found = true,
                                IsSynced = true,
                                IsInstrumental = true,
                                SourceName = "LRCLIB"
                            };
                        }
                        else if (!string.IsNullOrEmpty(plainLrc) && bestPlainFallback == null && score >= 120)
                        {
                            double estDur = (durationSec > 20.0) ? durationSec : ((candDur > 20.0) ? candDur : 200.0);
                            List<LyricEntry> plainParsed = BuildEstimatedLinesFromPlainLyrics(plainLrc, estDur);
                            if (plainParsed.Count >= 2)
                            {
                                bestPlainFallback = new CachedLyricsData
                                {
                                    Found = true,
                                    IsSynced = false,
                                    IsInstrumental = false,
                                    SourceName = "LRCLIB",
                                    Lines = plainParsed
                                };
                            }
                        }
                    }

                    if (bestSynced != null)
                        return bestSynced;
                }

                if (bestPlainFallback != null)
                    return bestPlainFallback;
            }
            catch
            {
            }
            return emptyResult;
        }

        private static string HttpGetLrclibJson(string url)
        {
            return HttpGetJsonWithHeaders(url, null);
        }

        private static string HttpGetJsonWithHeaders(string url, string referer)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = string.IsNullOrEmpty(referer)
                    ? ("MochiNotch-Windows/" + AppVersionString + " (https://github.com/jovan-rgb/mochi-notch)")
                    : "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
                if (!string.IsNullOrEmpty(referer))
                    req.Referer = referer;
                req.Accept = "application/json";
                req.Timeout = 7500;
                req.ReadWriteTimeout = 7500;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch
            {
                return null;
            }
        }

        private static string HttpPostFormJson(string url, string formBody, string referer)
        {
            try
            {
                byte[] bodyBytes = Encoding.UTF8.GetBytes(formBody ?? "");
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
                if (!string.IsNullOrEmpty(referer))
                    req.Referer = referer;
                req.ContentType = "application/x-www-form-urlencoded";
                req.ContentLength = bodyBytes.Length;
                req.Accept = "application/json";
                req.Timeout = 7500;
                req.ReadWriteTimeout = 7500;

                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch
            {
                return null;
            }
        }

        private static void CleanTrackAndArtistForLyrics(
            string rawTitle, string rawArtist,
            out string cleanTrack, out string cleanArtist, out string altTrackNoFeat)
        {
            string t = StripBmpSafe(rawTitle ?? "").Trim();
            string a = StripBmpSafe(rawArtist ?? "").Trim();

            // Strip common audio/video file extensions if playing in VLC / PotPlayer / foobar2000
            string[] exts = { ".mp3", ".flac", ".m4a", ".wav", ".ogg", ".opus", ".mp4", ".mkv", ".webm", ".avi" };
            for (int i = 0; i < exts.Length; i++)
            {
                if (t.EndsWith(exts[i], StringComparison.OrdinalIgnoreCase))
                {
                    t = t.Substring(0, t.Length - exts[i].Length).Trim();
                    break;
                }
            }

            // Strip leading track numbers like "01. " or "03 - "
            t = Regex.Replace(t, @"^\d{1,2}\s*[\.\-]\s+", "");

            // Strip YouTube / MV / Remaster noise tags in parentheses or brackets
            t = Regex.Replace(t,
                @"[\(\[\{][^\)\]\}]*\b(official|lyric|lyrics|lirik|video|audio|mv|m\/v|visualizer|live|hd|4k|hq|remaster|remastered|karaoke|terjemahan|sub\s+indo|color\s+coded|performance|dance\s+practice|special\s+clip|explicit|clean|version|ver\.)\b[^\)\]\}]*[\)\]\}]",
                "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\s+[\|\-]\s+(official\s+.*|remastered.*|lyric\s+video.*|music\s+video.*)$", "", RegexOptions.IgnoreCase);
            // Strip trailing unbracketed MV suffixes (e.g. "YOASOBI「アイドル」Official Music Video", "aespa 'Supernova' MV", "TWICE \"Strategy\" M/V")
            t = Regex.Replace(t, @"(?:\s+|(?<=[\u300D\u300F\u3011'""\u201D\u2019]))(official\s+music\s+video|official\s+lyric\s+video|official\s+m\/v|official\s+mv|official\s+video|official\s+audio|music\s+video|performance\s+video|special\s+clip|dance\s+practice|lyric\s+video|m\/v|mv)\s*$", "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\s+", " ").Trim();

            // Ignore generic platform/player/label channel names as artist when artist can be extracted from title
            string[] platformNames =
            {
                "youtube", "youtube music", "spotify", "spotify web", "soundcloud",
                "chrome", "edge", "firefox", "brave", "opera", "vivaldi",
                "vlc", "media player", "potplayer", "potplayermini64", "potplayermini",
                "mpv", "foobar2000", "aimp", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64", "musicbee", "twitch", "netflix",
                "hybe labels", "smtown", "jyp entertainment", "yg entertainment", "starship", "1thek (원더케이)", "1thek", "stone music entertainment", "genie music"
            };
            for (int i = 0; i < platformNames.Length; i++)
            {
                if (string.Equals(a, platformNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    a = "";
                    break;
                }
            }

            // Clean YouTube channel suffixes like " - Topic", "VEVO", " Official"
            if (!string.IsNullOrEmpty(a))
            {
                a = Regex.Replace(a, @"\s*-\s*Topic$", "", RegexOptions.IgnoreCase).Trim();
                if (a.Length > 5 && a.EndsWith("VEVO", StringComparison.OrdinalIgnoreCase))
                    a = a.Substring(0, a.Length - 4).Trim();
                a = Regex.Replace(a, @"\s+Official(\s+Channel)?$", "", RegexOptions.IgnoreCase).Trim();
            }

            // 1. J-Pop corner-bracket pattern: e.g. "YOASOBI「アイドル」" or "Mrs. GREEN APPLE『ライラック』"
            Match jpCorner = Regex.Match(t, @"^([^\u300C\u300E\u3010]+?)\s*[\u300C\u300E]([^\u300D\u300F]+)[\u300D\u300F]\s*$");
            // 2. J-Pop / Utaite / Vocaloid lenticular bracket pattern: e.g. "【Ado】唱"
            Match jpUtaite = Regex.Match(t, @"^\u3010([^\u3011]+)\u3011\s*(.+)$");
            // 3. K-Pop quoted MV pattern: e.g. "ILLIT (아일릿) 'Magnetic'" or "aespa 에스파 'Supernova'" or "Stray Kids \"Chk Chk Boom\""
            Match kpQuoted = Regex.Match(t, @"^(.+?)\s+['""\u201C\u2018]([^'""\u201D\u2019]{1,80})['""\u201D\u2019]\s*$");

            if (jpCorner.Success)
            {
                string extArt = jpCorner.Groups[1].Value.Trim();
                string extTrk = jpCorner.Groups[2].Value.Trim();
                if (!string.IsNullOrEmpty(extArt)) a = extArt;
                t = extTrk;
            }
            else if (jpUtaite.Success)
            {
                string extArt = jpUtaite.Groups[1].Value.Trim();
                string extTrk = jpUtaite.Groups[2].Value.Trim();
                if (!string.IsNullOrEmpty(extArt) && string.IsNullOrEmpty(a)) a = extArt;
                t = extTrk;
            }
            else if (kpQuoted.Success)
            {
                string extArt = Regex.Replace(kpQuoted.Groups[1].Value.Trim(), @"\s*\([^\)]+\)\s*$", "").Trim();
                Match dualName = Regex.Match(extArt, @"^([A-Za-z0-9\.\-&! ]{2,}?)\s+[\uAC00-\uD7AF\u3130-\u318F ]+$");
                if (dualName.Success)
                    extArt = dualName.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(extArt)) a = extArt;
                t = kpQuoted.Groups[2].Value.Trim();
            }
            else
            {
                // 4. Standard "Artist - Song Title"
                string[] dashSeps = { " - ", " \u2013 ", " \u2014 " };
                for (int i = 0; i < dashSeps.Length; i++)
                {
                    int sep = t.IndexOf(dashSeps[i], StringComparison.Ordinal);
                    if (sep > 1 && sep < t.Length - dashSeps[i].Length - 1)
                    {
                        string left = t.Substring(0, sep).Trim();
                        string right = t.Substring(sep + dashSeps[i].Length).Trim();
                        if (string.IsNullOrEmpty(a))
                        {
                            a = left;
                            t = right;
                        }
                        else if (left.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 a.IndexOf(left, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            t = right;
                        }
                        break;
                    }
                }
            }

            // Clean dual-script artist like "米津玄師 Kenshi Yonezu" or "NewJeans (뉴진스)"
            if (!string.IsNullOrEmpty(a))
            {
                a = Regex.Replace(a, @"\s*\([^\)]+\)\s*$", "").Trim();
            }

            t = t.Trim(' ', '"', '\'', '\u300C', '\u300D', '\u300E', '\u300F');
            cleanTrack = t;
            cleanArtist = a;

            // Secondary query without "(feat. ...)" / "ft. ..."
            string noFeat = Regex.Replace(t, @"[\(\[]?\b(feat\.?|ft\.?|featuring)\b[^\)\]]*[\)\]]?", "", RegexOptions.IgnoreCase);
            altTrackNoFeat = Regex.Replace(noFeat, @"\s+", " ").Trim();
        }

        private static string StripBmpSafe(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                // Omit UTF-16 surrogate pairs (> U+FFFF) so Windows GDI+ never draws square boxes
                if (!char.IsSurrogate(ch))
                    sb.Append(ch);
            }
            return sb.ToString();
        }

        private static List<LyricEntry> ParseSyncedLrc(string rawLrc)
        {
            List<LyricEntry> list = new List<LyricEntry>();
            if (string.IsNullOrEmpty(rawLrc)) return list;

            double globalOffsetSec = 0.0;
            Match offMatch = Regex.Match(rawLrc, @"\[offset:\s*([+\-]?\d+)\s*\]", RegexOptions.IgnoreCase);
            if (offMatch.Success)
            {
                int ms;
                if (int.TryParse(offMatch.Groups[1].Value, out ms))
                    globalOffsetSec = -ms / 1000.0;
            }

            Regex tagRx = new Regex(@"\[(\d{1,3}):(\d{2})(?:[\.:](\d{1,3}))?\]");
            Regex inlineWordTagRx = new Regex(@"<\d{1,3}:\d{2}(?:[\.:]\d{1,3})?>");
            Regex creditLineRx = new Regex(@"^\s*(作词|作詞|作曲|编曲|編曲|制作人|製作人|混音|母带|母帶|录音|錄音|和声|和聲|吉他|贝斯|鼓|弦乐|监制|出品|词|曲|歌|プロデューサー|작사|작곡|편곡|lyrics\s+by|composed\s+by|arranged\s+by|produced\s+by)\s*[:：]", RegexOptions.IgnoreCase);

            string[] lines = rawLrc.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) continue;

                MatchCollection matches = tagRx.Matches(line);
                if (matches.Count == 0) continue;

                Match lastTag = matches[matches.Count - 1];
                string lyricBody = line.Substring(lastTag.Index + lastTag.Length);
                lyricBody = inlineWordTagRx.Replace(lyricBody, "");
                lyricBody = StripBmpSafe(lyricBody).Trim();

                // Skip header credit lines (e.g. "作词 : Ayase", "作曲 : KENZIE") that Asian LRC files place at 00:00..00:04
                if (!string.IsNullOrEmpty(lyricBody) && creditLineRx.IsMatch(lyricBody))
                    continue;

                for (int m = 0; m < matches.Count; m++)
                {
                    Match tm = matches[m];
                    int mins = int.Parse(tm.Groups[1].Value, CultureInfo.InvariantCulture);
                    int secs = int.Parse(tm.Groups[2].Value, CultureInfo.InvariantCulture);
                    double frac = 0.0;
                    if (tm.Groups[3].Success)
                    {
                        string fs = tm.Groups[3].Value;
                        int fVal = int.Parse(fs, CultureInfo.InvariantCulture);
                        if (fs.Length == 1) frac = fVal / 10.0;
                        else if (fs.Length == 2) frac = fVal / 100.0;
                        else frac = fVal / 1000.0;
                    }
                    double tSec = Math.Max(0.0, mins * 60.0 + secs + frac + globalOffsetSec);
                    list.Add(new LyricEntry
                    {
                        TimeSec = tSec,
                        Text = lyricBody
                    });
                }
            }

            list.Sort((x, y) => x.TimeSec.CompareTo(y.TimeSec));

            // Clean up empty timestamp markers (turn long >=4s instrumental breaks into cute musical notes, drop tiny blank duplicates)
            List<LyricEntry> cleaned = new List<LyricEntry>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                LyricEntry cur = list[i];
                if (string.IsNullOrEmpty(cur.Text))
                {
                    double nextTime = (i + 1 < list.Count) ? list[i + 1].TimeSec : (cur.TimeSec + 10.0);
                    if ((nextTime - cur.TimeSec) >= 4.0 && (cleaned.Count == 0 || cleaned[cleaned.Count - 1].Text != "♪ • • • ♪"))
                    {
                        cleaned.Add(new LyricEntry { TimeSec = cur.TimeSec, Text = "♪ • • • ♪" });
                    }
                }
                else
                {
                    cleaned.Add(cur);
                }
            }

            return cleaned;
        }

        private static List<LyricEntry> BuildEstimatedLinesFromPlainLyrics(string plainLyrics, double durationSec)
        {
            List<LyricEntry> result = new List<LyricEntry>();
            if (string.IsNullOrEmpty(plainLyrics)) return result;

            string[] rawLines = plainLyrics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<string> valid = new List<string>();
            for (int i = 0; i < rawLines.Length; i++)
            {
                string s = StripBmpSafe(rawLines[i]).Trim();
                if (!string.IsNullOrEmpty(s))
                    valid.Add(s);
            }

            if (valid.Count == 0) return result;
            double span = Math.Max(60.0, durationSec - 10.0);
            double step = span / valid.Count;
            for (int i = 0; i < valid.Count; i++)
            {
                result.Add(new LyricEntry
                {
                    TimeSec = 4.0 + i * step,
                    Text = valid[i]
                });
            }
            return result;
        }

        private static List<string> SplitTopLevelJsonObjects(string json)
        {
            List<string> objs = new List<string>();
            if (string.IsNullOrEmpty(json)) return objs;

            int depth = 0;
            int objStart = -1;
            bool inStr = false;
            bool esc = false;

            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }

                if (c == '"')
                {
                    inStr = true;
                }
                else if (c == '{')
                {
                    if (depth == 0) objStart = i;
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0 && objStart >= 0)
                    {
                        objs.Add(json.Substring(objStart, i - objStart + 1));
                        objStart = -1;
                    }
                }
            }
            return objs;
        }

        private static int FindJsonFieldValueStart(string jsonObj, string fieldName)
        {
            if (string.IsNullOrEmpty(jsonObj)) return -1;
            string needle = "\"" + fieldName + "\"";
            bool inStr = false;
            bool esc = false;
            int braceDepth = 0;
            int bracketDepth = 0;

            for (int i = 0; i <= jsonObj.Length - needle.Length; i++)
            {
                char c = jsonObj[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }

                if (c == '{') { braceDepth++; continue; }
                if (c == '}') { braceDepth--; continue; }
                if (c == '[') { bracketDepth++; continue; }
                if (c == ']') { bracketDepth--; continue; }

                if (c == '"')
                {
                    // Match only top-level fields of jsonObj (depth 1) so nested sub-objects don't shadow top-level keys!
                    if (braceDepth <= 1 && bracketDepth == 0 &&
                        string.CompareOrdinal(jsonObj, i, needle, 0, needle.Length) == 0)
                    {
                        int k = i + needle.Length;
                        while (k < jsonObj.Length && char.IsWhiteSpace(jsonObj[k])) k++;
                        if (k < jsonObj.Length && jsonObj[k] == ':')
                        {
                            k++;
                            while (k < jsonObj.Length && char.IsWhiteSpace(jsonObj[k])) k++;
                            return k;
                        }
                    }
                    inStr = true;
                }
            }
            return -1;
        }

        private static int FindJsonAnyDepthFieldValueStart(string json, string fieldName)
        {
            if (string.IsNullOrEmpty(json)) return -1;
            string needle = "\"" + fieldName + "\"";
            bool inStr = false;
            bool esc = false;

            for (int i = 0; i <= json.Length - needle.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }

                if (c == '"')
                {
                    if (string.CompareOrdinal(json, i, needle, 0, needle.Length) == 0)
                    {
                        int k = i + needle.Length;
                        while (k < json.Length && char.IsWhiteSpace(json[k])) k++;
                        if (k < json.Length && json[k] == ':')
                        {
                            k++;
                            while (k < json.Length && char.IsWhiteSpace(json[k])) k++;
                            return k;
                        }
                    }
                    inStr = true;
                }
            }
            return -1;
        }

        private static string ExtractJsonNamedObject(string json, string fieldName)
        {
            int pos = FindJsonAnyDepthFieldValueStart(json, fieldName);
            if (pos < 0 || pos >= json.Length || json[pos] != '{')
                return null;

            int depth = 0;
            bool inStr = false;
            bool esc = false;
            for (int i = pos; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') inStr = true;
                else if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                        return json.Substring(pos, i - pos + 1);
                }
            }
            return null;
        }

        private static List<string> ExtractJsonArrayObjects(string json, string arrayFieldName)
        {
            List<string> list = new List<string>();
            int pos = FindJsonAnyDepthFieldValueStart(json, arrayFieldName);
            if (pos < 0 || pos >= json.Length || json[pos] != '[')
                return list;

            int arrDepth = 0;
            int braceDepth = 0;
            int objStart = -1;
            bool inStr = false;
            bool esc = false;

            for (int i = pos; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }

                if (c == '"')
                {
                    inStr = true;
                }
                else if (c == '[' && braceDepth == 0)
                {
                    arrDepth++;
                }
                else if (c == ']' && braceDepth == 0)
                {
                    arrDepth--;
                    if (arrDepth == 0) break;
                }
                else if (c == '{')
                {
                    if (arrDepth == 1 && braceDepth == 0)
                        objStart = i;
                    braceDepth++;
                }
                else if (c == '}')
                {
                    braceDepth--;
                    if (arrDepth == 1 && braceDepth == 0 && objStart >= 0)
                    {
                        list.Add(json.Substring(objStart, i - objStart + 1));
                        objStart = -1;
                    }
                }
            }
            return list;
        }

        private static string ReadJsonStringField(string jsonObj, string fieldName)
        {
            int pos = FindJsonFieldValueStart(jsonObj, fieldName);
            if (pos < 0 || pos >= jsonObj.Length || jsonObj[pos] != '"')
                return null;

            StringBuilder sb = new StringBuilder(128);
            for (int i = pos + 1; i < jsonObj.Length; i++)
            {
                char c = jsonObj[i];
                if (c == '"')
                    return sb.ToString();

                if (c == '\\' && i + 1 < jsonObj.Length)
                {
                    i++;
                    char n = jsonObj[i];
                    switch (n)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 4 < jsonObj.Length)
                            {
                                string hex = jsonObj.Substring(i + 1, 4);
                                int code;
                                if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                {
                                    char uch = (char)code;
                                    if (!char.IsSurrogate(uch))
                                        sb.Append(uch);
                                }
                                i += 4;
                            }
                            break;
                        default:
                            sb.Append(n);
                            break;
                    }
                }
                else
                {
                    if (!char.IsSurrogate(c))
                        sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static double ReadJsonDoubleField(string jsonObj, string fieldName)
        {
            int pos = FindJsonFieldValueStart(jsonObj, fieldName);
            if (pos < 0 || pos >= jsonObj.Length) return 0.0;
            int end = pos;
            while (end < jsonObj.Length && (char.IsDigit(jsonObj[end]) || jsonObj[end] == '.' || jsonObj[end] == '-' || jsonObj[end] == '+' || jsonObj[end] == 'e' || jsonObj[end] == 'E'))
                end++;
            if (end == pos) return 0.0;
            double val;
            if (double.TryParse(jsonObj.Substring(pos, end - pos), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                return val;
            return 0.0;
        }

        private static long ReadJsonLongField(string jsonObj, string fieldName)
        {
            int pos = FindJsonFieldValueStart(jsonObj, fieldName);
            if (pos < 0 || pos >= jsonObj.Length) return 0L;
            int end = pos;
            while (end < jsonObj.Length && (char.IsDigit(jsonObj[end]) || jsonObj[end] == '-'))
                end++;
            if (end == pos) return 0L;
            long val;
            if (long.TryParse(jsonObj.Substring(pos, end - pos), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                return val;
            return 0L;
        }

        private static string ReadJsonStringOrScalarField(string jsonObj, string fieldName)
        {
            string asStr = ReadJsonStringField(jsonObj, fieldName);
            if (asStr != null) return asStr;
            int pos = FindJsonFieldValueStart(jsonObj, fieldName);
            if (pos < 0 || pos >= jsonObj.Length) return null;
            int end = pos;
            while (end < jsonObj.Length && jsonObj[end] != ',' && jsonObj[end] != '}' && !char.IsWhiteSpace(jsonObj[end]))
                end++;
            return (end > pos) ? jsonObj.Substring(pos, end - pos) : null;
        }

        private static bool ReadJsonBoolField(string jsonObj, string fieldName)
        {
            int pos = FindJsonFieldValueStart(jsonObj, fieldName);
            if (pos < 0 || pos + 4 > jsonObj.Length) return false;
            return string.Compare(jsonObj, pos, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0;
        }

        private static string CleanSourceAppName(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return "";
            string low = appId.ToLowerInvariant();
            if (low.Contains("spotify")) return "Spotify";
            if (low.Contains("chrome")) return "Chrome";
            if (low.Contains("msedge") || low.Contains("edge")) return "Edge";
            if (low.Contains("firefox")) return "Firefox";
            if (low.Contains("brave")) return "Brave";
            if (low.Contains("opera")) return "Opera";
            if (low.Contains("vivaldi")) return "Vivaldi";
            if (low.Contains("vlc")) return "VLC";
            if (low.Contains("applemusic") || low.Contains("itunes")) return "Apple Music";
            if (low.Contains("zune") || low.Contains("music.ui")) return "Media Player";
            string baseName = Path.GetFileNameWithoutExtension(appId);
            return string.IsNullOrEmpty(baseName) ? appId : baseName;
        }

        private bool QueryWindowTitleNowPlaying(out string title, out string artist)
        {
            string bestTitle = "";
            string bestArtist = "";
            StringBuilder titleBuf = new StringBuilder(512);

            NativeMethods.EnumWindows((hWnd, lParam) =>
            {
                if (hWnd == IntPtr.Zero || !NativeMethods.IsWindowVisible(hWnd))
                    return true;

                int len = NativeMethods.GetWindowTextLength(hWnd);
                if (len <= 1 || len > 450)
                    return true;

                titleBuf.Length = 0;
                NativeMethods.GetWindowText(hWnd, titleBuf, titleBuf.Capacity);
                string winTitle = titleBuf.ToString().Trim();
                if (string.IsNullOrEmpty(winTitle))
                    return true;

                string proc = GetProcessNameFast(hWnd);
                if (string.IsNullOrEmpty(proc))
                    return true;

                string pLow = proc.ToLowerInvariant();

                // 1. Spotify Desktop ("Artist - Track Title" when playing; "Spotify Free"/"Spotify Premium" when idle)
                if (pLow == "spotify")
                {
                    if (!winTitle.Equals("Spotify", StringComparison.OrdinalIgnoreCase) &&
                        !winTitle.StartsWith("Spotify ", StringComparison.OrdinalIgnoreCase) &&
                        winTitle.Contains(" - "))
                    {
                        int sep = winTitle.IndexOf(" - ", StringComparison.Ordinal);
                        bestArtist = winTitle.Substring(0, sep).Trim();
                        bestTitle = winTitle.Substring(sep + 3).Trim();
                        return false;
                    }
                }
                // 2. Desktop Media Players (VLC, foobar2000, AIMP, MPC-HC, PotPlayer, mpv, MusicBee)
                else if (pLow == "vlc" || pLow == "foobar2000" || pLow == "aimp" ||
                         pLow == "mpc-hc" || pLow == "mpc-hc64" || pLow == "mpc-be" || pLow == "mpc-be64" ||
                         pLow == "potplayermini64" || pLow == "potplayermini" || pLow == "mpv" || pLow == "musicbee")
                {
                    string[] suffixes = { " - VLC media player", " - PotPlayer", " - mpv", " - MusicBee", " [foobar2000]" };
                    string cleaned = winTitle;
                    for (int i = 0; i < suffixes.Length; i++)
                    {
                        if (cleaned.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                            cleaned = cleaned.Substring(0, cleaned.Length - suffixes[i].Length).Trim();
                    }
                    if (!string.IsNullOrEmpty(cleaned) &&
                        !cleaned.Equals("VLC media player", StringComparison.OrdinalIgnoreCase) &&
                        !cleaned.Equals("PotPlayer", StringComparison.OrdinalIgnoreCase))
                    {
                        bestTitle = cleaned;
                        bestArtist = proc.ToUpperInvariant();
                        return false;
                    }
                }
                // 3. Web Browsers (YouTube, YouTube Music, SoundCloud, Spotify Web, Apple Music, Twitch, Netflix)
                else if (KnownBrowserProcesses.Contains(pLow))
                {
                    string cleaned = StripLeadingNotificationCount(winTitle);
                    string[] browserSuffixes =
                    {
                        " - Google Chrome", " - Microsoft\u200B Edge", " - Microsoft Edge",
                        " - Brave", " - Mozilla Firefox", " \u2014 Mozilla Firefox",
                        " - Opera", " - Vivaldi", " - Zen Browser", " - Arc"
                    };
                    for (int i = 0; i < browserSuffixes.Length; i++)
                    {
                        if (cleaned.EndsWith(browserSuffixes[i], StringComparison.OrdinalIgnoreCase))
                        {
                            cleaned = cleaned.Substring(0, cleaned.Length - browserSuffixes[i].Length).Trim();
                            break;
                        }
                    }

                    string[,] mediaSites =
                    {
                        { " - YouTube Music", "YouTube Music" },
                        { " - YouTube", "YouTube" },
                        { " | Spotify", "Spotify Web" },
                        { " - Spotify", "Spotify Web" },
                        { " - SoundCloud", "SoundCloud" },
                        { " | SoundCloud", "SoundCloud" },
                        { " - Twitch", "Twitch" },
                        { " - Netflix", "Netflix" }
                    };

                    for (int i = 0; i < mediaSites.GetLength(0); i++)
                    {
                        string siteSuf = mediaSites[i, 0];
                        string siteName = mediaSites[i, 1];
                        if (cleaned.EndsWith(siteSuf, StringComparison.OrdinalIgnoreCase))
                        {
                            string mediaName = cleaned.Substring(0, cleaned.Length - siteSuf.Length).Trim();
                            if (!string.IsNullOrEmpty(mediaName) &&
                                !mediaName.Equals("YouTube", StringComparison.OrdinalIgnoreCase) &&
                                !mediaName.Equals("Home", StringComparison.OrdinalIgnoreCase))
                            {
                                bestTitle = mediaName;
                                bestArtist = siteName;
                                return false;
                            }
                        }
                    }
                }

                return true;
            }, IntPtr.Zero);

            title = bestTitle;
            artist = bestArtist;
            return !string.IsNullOrEmpty(bestTitle);
        }

        private static string StripLeadingNotificationCount(string s)
        {
            // Strips "(1) " or "(24) " at the start of YouTube/browser titles
            if (string.IsNullOrEmpty(s) || s[0] != '(') return s;
            int close = s.IndexOf(')');
            if (close > 1 && close <= 6)
            {
                for (int i = 1; i < close; i++)
                {
                    if (!char.IsDigit(s[i])) return s;
                }
                return s.Substring(close + 1).TrimStart();
            }
            return s;
        }

        private static string GetProcessNameFast(IntPtr hWnd)
        {
            uint pid;
            NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
            if (pid == 0) return null;

            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero) return null;
            try
            {
                StringBuilder buf = new StringBuilder(512);
                int sz = buf.Capacity;
                if (NativeMethods.QueryFullProcessImageName(hProc, 0, buf, ref sz))
                {
                    return Path.GetFileNameWithoutExtension(buf.ToString());
                }
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
            return null;
        }

        private static string[] TryQueryActiveExplorerSelection()
        {
            try
            {
                IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
                if (fgHwnd == IntPtr.Zero) return null;

                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return null;

                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object windows = shellType.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                    if (windows == null) return null;

                    try
                    {
                        int count = Convert.ToInt32(windows.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, windows, null));
                        for (int i = 0; i < count; i++)
                        {
                            object win = null;
                            try
                            {
                                win = windows.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, windows, new object[] { i });
                                if (win == null) continue;

                                long hwndVal = Convert.ToInt64(win.GetType().InvokeMember("HWND", BindingFlags.GetProperty, null, win, null));
                                if (new IntPtr(hwndVal) != fgHwnd)
                                    continue;

                                object doc = win.GetType().InvokeMember("Document", BindingFlags.GetProperty, null, win, null);
                                if (doc == null) continue;

                                object selItems = doc.GetType().InvokeMember("SelectedItems", BindingFlags.InvokeMethod, null, doc, null);
                                if (selItems == null) continue;

                                int selCount = Convert.ToInt32(selItems.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, selItems, null));
                                if (selCount <= 0) return null;

                                List<string> paths = new List<string>(Math.Min(selCount, 64));
                                for (int sIdx = 0; sIdx < selCount && sIdx < 64; sIdx++)
                                {
                                    object folderItem = selItems.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, selItems, new object[] { sIdx });
                                    if (folderItem != null)
                                    {
                                        string p = folderItem.GetType().InvokeMember("Path", BindingFlags.GetProperty, null, folderItem, null) as string;
                                        if (!string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)))
                                            paths.Add(p);
                                        Marshal.FinalReleaseComObject(folderItem);
                                    }
                                }
                                Marshal.FinalReleaseComObject(selItems);
                                Marshal.FinalReleaseComObject(doc);
                                return paths.Count > 0 ? paths.ToArray() : null;
                            }
                            catch
                            {
                            }
                            finally
                            {
                                if (win != null)
                                {
                                    try { Marshal.FinalReleaseComObject(win); } catch { }
                                }
                            }
                        }
                    }
                    finally
                    {
                        try { Marshal.FinalReleaseComObject(windows); } catch { }
                    }
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
            catch
            {
            }
            return null;
        }

        private static void EnableTls12()
        {
            try
            {
                // 3072 = SecurityProtocolType.Tls12
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            }
            catch
            {
            }
        }

        // =========================================================================
        // 60 FPS HARDWARE STATUS EVENT ANIMATIONS & CONNECTIVITY WATCHER
        // (Charger Plug/Unplug, Wi-Fi Connect/Disconnect, Bluetooth Connect/Disconnect)
        // =========================================================================

        private void EnqueueHardwareEvent(HardwareEventKind kind, string detail)
        {
            lock (hwEventQueueLock)
            {
                if (pendingHwEvents.Count < 6)
                {
                    pendingHwEvents.Enqueue(new PendingHwEvent { Kind = kind, Detail = detail ?? "" });
                }
            }
        }

        private void TriggerHardwareEventToast(HardwareEventKind kind, string detail)
        {
            activeHwEventKind = kind;
            hwEventTimer = HwEventDurationSec;
            hwEventElapsed = 0f;
            isBrowserPeekAwake = true;

            bool isPositive = (kind == HardwareEventKind.ChargerPlugged ||
                               kind == HardwareEventKind.WifiConnected ||
                               kind == HardwareEventKind.BluetoothConnected ||
                               kind == HardwareEventKind.CalendarReminder ||
                               kind == HardwareEventKind.WeatherAlert);

            if (isPositive)
            {
                happyTimer = 2.0f;
                TriggerPetBounce(0.36f);
            }
            else
            {
                TriggerPetBounce(0.24f);
            }

            switch (kind)
            {
                case HardwareEventKind.ChargerPlugged:
                    activeHwEventColor = Color.FromArgb(78, 236, 152);
                    activeHwEventBadge = batteryPercent + "%";
                    activeHwEventTitle = L("Mengisi Daya • " + batteryPercent + "% ⚡", "Charging • " + batteryPercent + "% ⚡", "充電中 • " + batteryPercent + "% ⚡", "충전 중 • " + batteryPercent + "% ⚡");
                    activeHwEventSub = L("Adaptor Daya Tersambung ♥", "Power Adapter Connected ♥", "電源アダプタ接続完了 ♥", "전원 어댑터 연결됨 ♥");
                    SpawnColoredBurst(activeHwEventColor, "✦", 8);
                    break;

                case HardwareEventKind.ChargerUnplugged:
                    activeHwEventColor = Color.FromArgb(255, 184, 88);
                    activeHwEventBadge = batteryPercent + "%";
                    activeHwEventTitle = L("Charger Dilepas • " + batteryPercent + "%", "Unplugged • " + batteryPercent + "%", "電源オフ • " + batteryPercent + "%", "충전기 분리됨 • " + batteryPercent + "%");
                    activeHwEventSub = L("Beralih ke Mode Baterai", "Running on Battery Power", "バッテリー駆動に切替", "배터리 모드로 전환");
                    SpawnColoredBurst(activeHwEventColor, "•", 5);
                    break;

                case HardwareEventKind.WifiConnected:
                    activeHwEventColor = Color.FromArgb(88, 206, 255);
                    activeHwEventBadge = "ON";
                    activeHwEventTitle = L("Wi-Fi Tersambung", "Wi-Fi Connected", "Wi-Fi 接続完了", "Wi-Fi 연결됨");
                    activeHwEventSub = (!string.IsNullOrEmpty(detail) ? detail : "Wi-Fi") + L(" • Online ♥", " • Online ♥", " • オンライン ♥", " • 온라인 ♥");
                    SpawnColoredBurst(activeHwEventColor, "✦", 7);
                    break;

                case HardwareEventKind.WifiDisconnected:
                    activeHwEventColor = Color.FromArgb(255, 118, 144);
                    activeHwEventBadge = "OFF";
                    activeHwEventTitle = L("Wi-Fi Terputus", "Wi-Fi Disconnected", "Wi-Fi 切断", "Wi-Fi 연결 끊김");
                    activeHwEventSub = L("Koneksi Nirkabel Terputus", "Wireless Network Offline", "ワイヤレス接続オフ", "무선 네트워크 오프라인");
                    SpawnColoredBurst(activeHwEventColor, "•", 5);
                    break;

                case HardwareEventKind.BluetoothConnected:
                    activeHwEventColor = Color.FromArgb(124, 166, 255);
                    activeHwEventBadge = "BT";
                    activeHwEventTitle = L("Bluetooth Tersambung", "Bluetooth Connected", "Bluetooth 接続完了", "Bluetooth 연결됨");
                    activeHwEventSub = (!string.IsNullOrEmpty(detail) ? detail : "Bluetooth") + " ♥";
                    SpawnColoredBurst(activeHwEventColor, "✦", 7);
                    break;

                case HardwareEventKind.BluetoothDisconnected:
                    activeHwEventColor = Color.FromArgb(255, 130, 164);
                    activeHwEventBadge = "OFF";
                    activeHwEventTitle = L("Bluetooth Terputus", "Bluetooth Disconnected", "Bluetooth 切断", "Bluetooth 연결 해제");
                    activeHwEventSub = !string.IsNullOrEmpty(detail)
                        ? detail
                        : L("Perangkat Bluetooth Lepas", "Bluetooth Device Disconnected", "デバイス切断", "기기 연결 해제됨");
                    SpawnColoredBurst(activeHwEventColor, "•", 5);
                    break;

                case HardwareEventKind.CalendarReminder:
                    activeHwEventColor = Color.FromArgb(255, 198, 108);
                    activeHwEventBadge = "PLAN";
                    activeHwEventTitle = L("Agenda Hari Ini!", "Today's Agenda!", "今日の予定！", "오늘의 일정!");
                    activeHwEventSub = !string.IsNullOrEmpty(detail)
                        ? detail
                        : L("Ada aktivitas terjadwal hari ini~ ♥", "Scheduled activity today~ ♥", "今日の予定があるよ~ ♥", "오늘 일정이 있어요~ ♥");
                    SpawnColoredBurst(activeHwEventColor, "✦", 8);
                    break;

                case HardwareEventKind.WeatherAlert:
                    activeHwEventColor = Color.FromArgb(96, 165, 250);
                    activeHwEventBadge = "☂";
                    activeHwEventTitle = L("Info Cuaca MochiNotch", "MochiNotch Weather Info", "天気情報", "날씨 정보");
                    activeHwEventSub = !string.IsNullOrEmpty(detail)
                        ? detail
                        : L("Cuaca berubah, cek tab Sistem yaa~ ☁", "Weather changed, check the System tab~ ☁", "天気が変わったよ~ システムタブを見てね ☁", "날씨가 바뀌었어요~ 시스템 탭을 확인하세요 ☁");
                    SpawnColoredBurst(activeHwEventColor, "•", 6);
                    break;

                case HardwareEventKind.BatteryLow:
                    bool isCritical = (detail == "10");
                    activeHwEventColor = isCritical ? Color.FromArgb(255, 82, 82) : Color.FromArgb(255, 170, 60);
                    activeHwEventBadge = isCritical ? "10%" : "20%";
                    activeHwEventTitle = isCritical
                        ? L("Baterai Kritis • 10%!", "Critical Battery • 10%!", "バッテリー残量わずか • 10%!", "배터리 매우 부족 • 10%!")
                        : L("Baterai Lemah • 20% ♥", "Low Battery • 20% ♥", "バッテリー残量低下 • 20% ♥", "배터리 부족 • 20% ♥");
                    activeHwEventSub = isCritical
                        ? L("Segera colok charger sekarang juga~!", "Plug in the charger right now~!", "今すぐ充電してください!", "지금 바로 충전하세요!")
                        : L("Colok charger sebentar lagi yaa~ ♥", "Plug in the charger soon~ ♥", "もうすぐ充電してね~ ♥", "곧 충전하세요~ ♥");
                    SpawnColoredBurst(activeHwEventColor, isCritical ? "⚡" : "♥", isCritical ? 9 : 7);
                    break;
            }

            SetSpeech(activeHwEventTitle + " — " + activeHwEventSub);
        }

        private void SpawnColoredBurst(Color col, string sym, int count)
        {
            float cx = canvasW * 0.5f;
            float baseY = isExpanded ? Px(54) : Px(26);
            for (int i = 0; i < count; i++)
            {
                particles.Add(new FloatingParticle
                {
                    X = cx + (float)(rng.NextDouble() - 0.5) * Px(150),
                    Y = baseY + (float)(rng.NextDouble() - 0.5) * Px(14),
                    VX = (float)(rng.NextDouble() - 0.5) * Px(56),
                    VY = -Px(20 + (float)rng.NextDouble() * 34),
                    Life = 0f,
                    MaxLife = 0.9f + (float)rng.NextDouble() * 0.7f,
                    Symbol = sym,
                    Color = col,
                    Size = 8.5f + (float)rng.NextDouble() * 3.5f
                });
            }
        }

        private void DrawHardwareEventToastCompact(Graphics g, NotchTheme th, float left, float right, float w, float h, Point clientMouse, float alpha)
        {
            float midY = h * 0.50f;
            float popIn = Math.Min(1f, hwEventElapsed / 0.24f);
            float fadeOut = Math.Min(1f, hwEventTimer / 0.25f);
            float effAlpha = alpha * Math.Min(popIn, fadeOut);
            if (effAlpha <= 0.02f) return;

            // Left: Cute Mascot reacting
            DrawKawaiiMascot(g, left + Px(28), midY + Px(1), Px(14.5f), clientMouse, effAlpha);

            // Animated 60 FPS Hardware Vector Icon Badge
            float iconCX = left + Px(68);
            DrawHardwareEventVectorIcon(g, activeHwEventKind, iconCX, midY, Px(15.5f), activeHwEventColor, hwEventElapsed, effAlpha);

            // Right status pill badge
            float badgeW = Px(44);
            RectangleF pillR = new RectangleF(right - badgeW - Px(14), midY - Px(10.5f), badgeW, Px(21));
            using (GraphicsPath pp = BuildRoundRect(pillR, Px(10)))
            using (SolidBrush pb = new SolidBrush(WithAlpha(Color.FromArgb(52, activeHwEventColor.R, activeHwEventColor.G, activeHwEventColor.B), effAlpha)))
            using (Pen ppen = new Pen(WithAlpha(activeHwEventColor, effAlpha * 0.65f), Px(1f)))
            { Font bf = UiFont(7.8f, FontStyle.Bold);
            using (SolidBrush bb = new SolidBrush(WithAlpha(activeHwEventColor, effAlpha)))
            {
                g.FillPath(pb, pp);
                g.DrawPath(ppen, pp);
                StringFormat cfmt = fmtCenterCenter;
                g.DrawString(activeHwEventBadge, bf, bb, pillR, cfmt);
            } }

            // Center Title & Subtitle
            float txtX = iconCX + Px(22);
            float txtW = Math.Max(Px(60), pillR.X - txtX - Px(8));
            float slideY = (1f - (1f - (float)Math.Pow(1f - popIn, 3.0))) * Px(5f);
            { Font tf = UiFont(8.8f, FontStyle.Bold);
            { Font sf = UiFont(7.3f, FontStyle.Bold);
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, effAlpha)))
            using (SolidBrush sb = new SolidBrush(WithAlpha(activeHwEventColor, effAlpha * 0.92f)))
            {
                StringFormat el = fmtNearTopEllipsisNoWrap;
                g.DrawString(activeHwEventTitle, tf, tb, new RectangleF(txtX, midY - Px(15) + slideY, txtW, Px(16)), el);
                g.DrawString(activeHwEventSub, sf, sb, new RectangleF(txtX, midY + Px(1) + slideY, txtW, Px(15)), el);
            } } }

            // Sleek shrinking bottom time-progress glow bar
            float remainFrac = Math.Max(0f, Math.Min(1f, hwEventTimer / HwEventDurationSec));
            float barFullW = Math.Max(Px(40), w - Px(46));
            RectangleF barR = new RectangleF(left + Px(23), h - Px(3.8f), barFullW * remainFrac, Px(2.2f));
            if (barR.Width > 2f)
            {
                using (SolidBrush gb = new SolidBrush(WithAlpha(activeHwEventColor, effAlpha * 0.85f)))
                {
                    g.FillRectangle(gb, barR);
                }
            }
        }

        private void DrawHardwareEventVectorIcon(Graphics g, HardwareEventKind kind, float cx, float cy, float r, Color col, float elapsed, float alpha)
        {
            bool isDisconnect = (kind == HardwareEventKind.ChargerUnplugged ||
                                 kind == HardwareEventKind.WifiDisconnected ||
                                 kind == HardwareEventKind.BluetoothDisconnected);

            // Gentle damped horizontal shake on unplug/disconnect; soft pulse on connect/plug!
            float shakeX = isDisconnect
                ? (float)(Math.Exp(-elapsed * 4.5) * Math.Sin(elapsed * 30.0)) * Px(3.2f)
                : 0f;
            float pulse = isDisconnect
                ? 1.0f
                : (1.0f + 0.08f * (float)Math.Sin(elapsed * 7.5));

            cx += shakeX;

            // Outer pulsing aura ring
            float haloExpand = (elapsed * 1.4f) % 1.0f;
            if (!isDisconnect)
            {
                float hr = r * (0.95f + 0.42f * haloExpand);
                using (Pen haloPen = new Pen(WithAlpha(col, alpha * (1f - haloExpand) * 0.55f), Px(1.4f)))
                {
                    g.DrawEllipse(haloPen, cx - hr, cy - hr, hr * 2f, hr * 2f);
                }
            }

            float cr = r * pulse;
            using (SolidBrush bg = new SolidBrush(WithAlpha(Color.FromArgb(56, col.R, col.G, col.B), alpha)))
            using (Pen ring = new Pen(WithAlpha(col, alpha * 0.82f), Px(1.3f)))
            {
                g.FillEllipse(bg, cx - cr, cy - cr, cr * 2f, cr * 2f);
                g.DrawEllipse(ring, cx - cr, cy - cr, cr * 2f, cr * 2f);
            }

            if (kind == HardwareEventKind.ChargerPlugged || kind == HardwareEventKind.ChargerUnplugged)
            {
                // Crisp Vector Battery + Animated Liquid Charge Fill + Lightning Bolt (or Unplug motion)
                float bw = r * 1.02f;
                float bh = r * 0.58f;
                RectangleF batBody = new RectangleF(cx - bw * 0.54f, cy - bh * 0.5f, bw, bh);
                using (Pen bp = new Pen(WithAlpha(Color.White, alpha * 0.92f), Px(1.35f)))
                using (SolidBrush capB = new SolidBrush(WithAlpha(Color.White, alpha * 0.88f)))
                {
                    g.DrawRectangle(bp, batBody.X, batBody.Y, batBody.Width, batBody.Height);
                    g.FillRectangle(capB, batBody.Right + Px(1.0f), cy - bh * 0.24f, Px(2.0f), bh * 0.48f);
                }

                float targetFill = Math.Max(0.15f, Math.Min(1f, batteryPercent / 100f));
                float animFill = (kind == HardwareEventKind.ChargerPlugged)
                    ? targetFill * Math.Min(1f, 0.25f + (elapsed * 1.15f) % 0.95f)
                    : targetFill;
                float innerMaxW = Math.Max(2f, batBody.Width - Px(3.2f));
                using (SolidBrush fillB = new SolidBrush(WithAlpha(col, alpha * 0.95f)))
                {
                    g.FillRectangle(fillB, batBody.X + Px(1.6f), batBody.Y + Px(1.6f), innerMaxW * Math.Min(1f, animFill), Math.Max(1f, batBody.Height - Px(3.2f)));
                }

                if (kind == HardwareEventKind.ChargerPlugged)
                {
                    // Glowing Golden-White Lightning Bolt over center of battery!
                    PointF[] bolt =
                    {
                        new PointF(cx + r * 0.08f, cy - r * 0.48f),
                        new PointF(cx - r * 0.24f, cy + r * 0.04f),
                        new PointF(cx - r * 0.01f, cy + r * 0.04f),
                        new PointF(cx - r * 0.12f, cy + r * 0.50f),
                        new PointF(cx + r * 0.24f, cy - r * 0.04f),
                        new PointF(cx + r * 0.01f, cy - r * 0.04f)
                    };
                    using (SolidBrush boltB = new SolidBrush(WithAlpha(Color.FromArgb(255, 255, 236, 150), alpha)))
                    {
                        g.FillPolygon(boltB, bolt);
                    }
                }
            }
            else if (kind == HardwareEventKind.WifiConnected || kind == HardwareEventKind.WifiDisconnected)
            {
                // Crisp Vector Wi-Fi Dot + 3 Concentric Signal Arcs (Rippling upward on Connect, Slashed on Disconnect!)
                float baseY = cy + r * 0.36f;
                float dotR = Px(1.9f);
                using (SolidBrush dotB = new SolidBrush(WithAlpha(Color.White, alpha * 0.95f)))
                {
                    g.FillEllipse(dotB, cx - dotR, baseY - dotR, dotR * 2f, dotR * 2f);
                }

                float ripple = (elapsed * 2.8f) % 3.4f;
                for (int arc = 1; arc <= 3; arc++)
                {
                    float ar = r * (0.26f * arc);
                    float waveGlow = (kind == HardwareEventKind.WifiConnected)
                        ? Math.Max(0.28f, Math.Min(1.0f, 1.15f - Math.Abs(ripple - arc) * 0.65f))
                        : 0.36f;
                    using (Pen ap = new Pen(WithAlpha(Color.White, alpha * waveGlow), Px(1.55f)))
                    {
                        ap.StartCap = LineCap.Round;
                        ap.EndCap = LineCap.Round;
                        g.DrawArc(ap, cx - ar, baseY - ar, ar * 2f, ar * 2f, 222f, 96f);
                    }
                }

                if (kind == HardwareEventKind.WifiDisconnected)
                {
                    float slashProg = Math.Min(1f, elapsed / 0.25f);
                    using (Pen sp = new Pen(WithAlpha(col, alpha), Px(1.9f)))
                    {
                        sp.StartCap = LineCap.Round;
                        sp.EndCap = LineCap.Round;
                        g.DrawLine(sp,
                            cx - r * 0.45f, cy - r * 0.42f,
                            cx - r * 0.45f + (r * 0.90f) * slashProg, cy - r * 0.42f + (r * 0.84f) * slashProg);
                    }
                }
            }
            else if (kind == HardwareEventKind.BluetoothConnected || kind == HardwareEventKind.BluetoothDisconnected)
            {
                // Crisp Geometric Bluetooth Rune ('B' Nordic rune) + Animated Wireless Signal Waves!
                float rh = r * 0.56f;
                float rw = r * 0.34f;
                PointF[] rune =
                {
                    new PointF(cx - rw * 0.85f, cy - rh * 0.52f),
                    new PointF(cx + rw, cy + rh * 0.50f),
                    new PointF(cx, cy + rh),
                    new PointF(cx, cy - rh),
                    new PointF(cx + rw, cy - rh * 0.50f),
                    new PointF(cx - rw * 0.85f, cy + rh * 0.52f)
                };
                using (Pen rp = new Pen(WithAlpha(Color.White, alpha * (isDisconnect ? 0.52f : 0.96f)), Px(1.5f)))
                {
                    rp.StartCap = LineCap.Round;
                    rp.EndCap = LineCap.Round;
                    rp.LineJoin = LineJoin.Round;
                    g.DrawLines(rp, rune);
                }

                if (kind == HardwareEventKind.BluetoothConnected)
                {
                    float wavePulse = 0.45f + 0.55f * Math.Abs((float)Math.Sin(elapsed * 6.5));
                    float wr = r * 0.62f;
                    using (Pen wp = new Pen(WithAlpha(col, alpha * wavePulse), Px(1.35f)))
                    {
                        wp.StartCap = LineCap.Round;
                        wp.EndCap = LineCap.Round;
                        g.DrawArc(wp, cx - wr, cy - wr, wr * 2f, wr * 2f, -38f, 76f);
                        g.DrawArc(wp, cx - wr, cy - wr, wr * 2f, wr * 2f, 142f, 76f);
                    }
                }
                else
                {
                    using (Pen xp = new Pen(WithAlpha(col, alpha), Px(1.8f)))
                    {
                        xp.StartCap = LineCap.Round;
                        xp.EndCap = LineCap.Round;
                        float bx = cx + r * 0.42f;
                        float by = cy + r * 0.36f;
                        float d = Px(2.5f);
                        g.DrawLine(xp, bx - d, by - d, bx + d, by + d);
                        g.DrawLine(xp, bx + d, by - d, bx - d, by + d);
                    }
                }
            }
            else if (kind == HardwareEventKind.CalendarReminder)
            {
                float cw = r * 0.96f;
                float ch = r * 0.88f;
                RectangleF calBox = new RectangleF(cx - cw * 0.5f, cy - ch * 0.44f, cw, ch);
                using (Pen cp = new Pen(WithAlpha(Color.White, alpha * 0.95f), Px(1.35f)))
                using (SolidBrush topB = new SolidBrush(WithAlpha(col, alpha * 0.92f)))
                using (SolidBrush dotB = new SolidBrush(WithAlpha(Color.White, alpha * 0.96f)))
                {
                    g.FillRectangle(topB, calBox.X + Px(0.5f), calBox.Y + Px(0.5f), calBox.Width - Px(1f), ch * 0.30f);
                    g.DrawRectangle(cp, calBox.X, calBox.Y, calBox.Width, calBox.Height);
                    g.DrawLine(cp, calBox.X + cw * 0.28f, calBox.Y - Px(2.2f), calBox.X + cw * 0.28f, calBox.Y + Px(1.5f));
                    g.DrawLine(cp, calBox.X + cw * 0.72f, calBox.Y - Px(2.2f), calBox.X + cw * 0.72f, calBox.Y + Px(1.5f));
                    float dotR = Px(2.0f);
                    g.FillEllipse(dotB, cx - dotR, cy + ch * 0.14f - dotR, dotR * 2f, dotR * 2f);
                }
            }
            else if (kind == HardwareEventKind.WeatherAlert)
            {
                // Cute cloud with rain drops
                using (SolidBrush cloudB = new SolidBrush(WithAlpha(Color.White, alpha * 0.95f)))
                using (Pen rainP = new Pen(WithAlpha(col, alpha * 0.95f), Px(1.6f)))
                {
                    rainP.StartCap = LineCap.Round;
                    rainP.EndCap = LineCap.Round;
                    g.FillEllipse(cloudB, cx - r * 0.62f, cy - r * 0.42f, r * 0.78f, r * 0.62f);
                    g.FillEllipse(cloudB, cx - r * 0.18f, cy - r * 0.66f, r * 0.85f, r * 0.82f);
                    g.FillEllipse(cloudB, cx + r * 0.22f, cy - r * 0.40f, r * 0.70f, r * 0.58f);
                    g.FillRectangle(cloudB, cx - r * 0.62f, cy - r * 0.18f, r * 1.54f, r * 0.42f);
                    float dropY = cy + r * 0.42f;
                    g.DrawLine(rainP, cx - r * 0.42f, dropY, cx - r * 0.54f, dropY + r * 0.34f);
                    g.DrawLine(rainP, cx, dropY, cx - r * 0.12f, dropY + r * 0.34f);
                    g.DrawLine(rainP, cx + r * 0.42f, dropY, cx + r * 0.30f, dropY + r * 0.34f);
                }
            }
            else if (kind == HardwareEventKind.BatteryLow)
            {
                // Battery outline with a low red/orange fill, no bolt (this is the not-charging warning)
                float bw = r * 1.02f;
                float bh = r * 0.58f;
                RectangleF batBody = new RectangleF(cx - bw * 0.54f, cy - bh * 0.5f, bw, bh);
                using (Pen bp = new Pen(WithAlpha(Color.White, alpha * 0.92f), Px(1.35f)))
                using (SolidBrush capB = new SolidBrush(WithAlpha(Color.White, alpha * 0.88f)))
                {
                    g.DrawRectangle(bp, batBody.X, batBody.Y, batBody.Width, batBody.Height);
                    g.FillRectangle(capB, batBody.Right + Px(1.0f), cy - bh * 0.24f, Px(2.0f), bh * 0.48f);
                }
                float flash = 0.72f + 0.28f * (float)Math.Sin(elapsed * 9.0f);
                float frac = (activeHwEventBadge == "10%") ? 0.10f : 0.20f;
                float innerMaxW = Math.Max(2f, batBody.Width - Px(3.2f));
                using (SolidBrush fillB = new SolidBrush(WithAlpha(col, alpha * flash)))
                {
                    g.FillRectangle(fillB, batBody.X + Px(1.6f), batBody.Y + Px(1.6f), Math.Max(Px(2f), innerMaxW * frac), Math.Max(1f, batBody.Height - Px(3.2f)));
                }
            }
        }

        // =========================================================================
        // Calendar & Daily Activity + Date Notification Engine (Windows)
        // =========================================================================

        private string GetCalendarFilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MochiNotch");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "activities.tsv");
        }

        private void LoadCalendarActivities()
        {
            calendarActivities.Clear();
            try
            {
                string path = GetCalendarFilePath();
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 6) continue;
                    calendarActivities.Add(new CalendarActivity
                    {
                        Id = p[0],
                        DateIso = p[1],
                        TimeText = p[2],
                        IsDone = (p[3] == "1"),
                        NotifiedDay = p[4],
                        NotifiedTime = p.Length > 6 ? p[5] : "",
                        Title = p.Length > 6 ? p[6] : p[5]
                    });
                }
            }
            catch
            {
            }
        }

        private void SaveCalendarActivities()
        {
            try
            {
                string path = GetCalendarFilePath();
                List<string> lines = new List<string>(calendarActivities.Count);
                for (int i = 0; i < calendarActivities.Count; i++)
                {
                    CalendarActivity a = calendarActivities[i];
                    string cleanTitle = (a.Title ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
                    lines.Add(string.Join("\t", new string[]
                    {
                        a.Id ?? "",
                        a.DateIso ?? "",
                        a.TimeText ?? "",
                        a.IsDone ? "1" : "0",
                        a.NotifiedDay ?? "",
                        a.NotifiedTime ?? "",
                        cleanTitle
                    }));
                }
                File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private List<CalendarActivity> GetActivitiesForDate(DateTime date)
        {
            string iso = date.ToString("yyyy-MM-dd");
            List<CalendarActivity> list = new List<CalendarActivity>();
            for (int i = 0; i < calendarActivities.Count; i++)
            {
                if (calendarActivities[i].DateIso == iso)
                    list.Add(calendarActivities[i]);
            }
            list.Sort((a, b) =>
            {
                bool aHasTime = !string.IsNullOrEmpty(a.TimeText);
                bool bHasTime = !string.IsNullOrEmpty(b.TimeText);
                if (aHasTime && bHasTime) return string.CompareOrdinal(a.TimeText, b.TimeText);
                if (aHasTime != bHasTime) return aHasTime ? -1 : 1;
                return string.CompareOrdinal(a.Id, b.Id);
            });
            return list;
        }

        private int CountPendingActivitiesForDate(DateTime date)
        {
            string iso = date.ToString("yyyy-MM-dd");
            int cnt = 0;
            for (int i = 0; i < calendarActivities.Count; i++)
            {
                if (calendarActivities[i].DateIso == iso && !calendarActivities[i].IsDone)
                    cnt++;
            }
            return cnt;
        }

        private void ToggleCalendarActivityDone(string id)
        {
            for (int i = 0; i < calendarActivities.Count; i++)
            {
                if (calendarActivities[i].Id == id)
                {
                    calendarActivities[i].IsDone = !calendarActivities[i].IsDone;
                    SaveCalendarActivities();
                    if (calendarActivities[i].IsDone)
                    {
                        affectionPoints += 5;
                        if (affectionPoints >= 100)
                        {
                            affectionPoints -= 100;
                            affectionLevel = Math.Min(99, affectionLevel + 1);
                        }
                        SaveUserSettings();
                        SpawnSparkles(5);
                        SetSpeech(L("Yeay! Aktivitas selesai~ (^ω^) ♥", "Yay! Activity completed~ (^ω^) ♥", "やった！予定完了だよ~ (^ω^) ♥", "야호! 일정 완료했어요~ (^ω^) ♥"));
                    }
                    break;
                }
            }
        }

        private void DeleteCalendarActivity(string id)
        {
            for (int i = calendarActivities.Count - 1; i >= 0; i--)
            {
                if (calendarActivities[i].Id == id)
                {
                    calendarActivities.RemoveAt(i);
                    SaveCalendarActivities();
                    calListScroll = Math.Max(0, calListScroll - 1);
                    break;
                }
            }
        }

        private void CheckCalendarNotifications()
        {
            if (calendarActivities.Count == 0) return;
            DateTime now = DateTime.Now;
            string todayIso = now.ToString("yyyy-MM-dd");
            string nowHm = now.ToString("HH:mm");
            string nowStamp = todayIso + " " + nowHm;
            bool changed = false;

            // Midnight rollover reset helper
            if (lastCheckedCalendarDay != todayIso)
            {
                lastCheckedCalendarDay = todayIso;
            }

            // 1. Exact time reminders for today
            for (int i = 0; i < calendarActivities.Count; i++)
            {
                CalendarActivity a = calendarActivities[i];
                if (!a.IsDone && a.DateIso == todayIso && !string.IsNullOrEmpty(a.TimeText) && a.TimeText == nowHm && a.NotifiedTime != nowStamp)
                {
                    a.NotifiedTime = nowStamp;
                    a.NotifiedDay = todayIso;
                    changed = true;
                    string detail = a.TimeText + " • " + a.Title;
                    EnqueueHardwareEvent(HardwareEventKind.CalendarReminder, detail);
                    try
                    {
                        if (trayIcon != null)
                            trayIcon.ShowBalloonTip(6000, L("MochiNotch • Pengingat Jam!", "MochiNotch • Time Reminder!", "MochiNotch • 時間リマインダー", "MochiNotch • 시간 알림"), detail, ToolTipIcon.Info);
                        System.Media.SystemSounds.Asterisk.Play();
                    }
                    catch { }
                }
            }

            // 2. Date-arrival summary reminder (fires once per day per unfinished activity)
            List<CalendarActivity> dueToday = new List<CalendarActivity>();
            for (int i = 0; i < calendarActivities.Count; i++)
            {
                CalendarActivity a = calendarActivities[i];
                if (!a.IsDone && a.DateIso == todayIso && a.NotifiedDay != todayIso)
                {
                    a.NotifiedDay = todayIso;
                    changed = true;
                    dueToday.Add(a);
                }
            }
            if (dueToday.Count > 0)
            {
                CalendarActivity first = dueToday[0];
                string prefix = string.IsNullOrEmpty(first.TimeText) ? "" : (first.TimeText + " ");
                string summary = dueToday.Count == 1
                    ? (prefix + first.Title)
                    : (prefix + first.Title + L(" (+" + (dueToday.Count - 1) + " agenda lagi)", " (+" + (dueToday.Count - 1) + " more)", " (他" + (dueToday.Count - 1) + "件)", " (외 " + (dueToday.Count - 1) + "건)"));
                EnqueueHardwareEvent(HardwareEventKind.CalendarReminder, summary);
                try
                {
                    if (trayIcon != null)
                        trayIcon.ShowBalloonTip(6000, L("MochiNotch • Agenda Hari Ini!", "MochiNotch • Today's Agenda!", "MochiNotch • 今日の予定！", "MochiNotch • 오늘의 일정!"), summary, ToolTipIcon.Info);
                    System.Media.SystemSounds.Asterisk.Play();
                }
                catch { }
            }

            if (changed) SaveCalendarActivities();
        }

        private void OpenAddActivityDialog()
        {
            if (isShowingCalendarDialog) return;
            isShowingCalendarDialog = true;
            try
            {
                NotchTheme th = themes[themeIndex];
                using (Form dlg = new Form())
                {
                    dlg.Text = L("Tambah Aktivitas Harian", "Add Daily Activity", "毎日の予定を追加", "일일 활동 추가");
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.StartPosition = FormStartPosition.CenterScreen;
                    dlg.ClientSize = new Size(340, 175);
                    dlg.TopMost = true;
                    dlg.BackColor = Color.FromArgb(28, 22, 38);
                    dlg.ForeColor = Color.White;

                    Label lblDate = new Label
                    {
                        Text = L("Tanggal: ", "Date: ", "日付: ", "날짜: ") + calSelectedDate.ToString("ddd, dd MMM yyyy"),
                        Location = new Point(16, 14),
                        Size = new Size(308, 20),
                        Font = UiFontOwned(9.5f, FontStyle.Bold),
                        ForeColor = th.Accent
                    };
                    Label lblTitle = new Label
                    {
                        Text = L("Nama Aktivitas / Pengingat:", "Activity / Reminder Title:", "予定タイトル:", "활동 / 알림 제목:"),
                        Location = new Point(16, 40),
                        Size = new Size(308, 18),
                        Font = UiFontOwned(8.5f)
                    };
                    TextBox txtTitle = new TextBox
                    {
                        Location = new Point(16, 61),
                        Size = new Size(308, 24),
                        Font = UiFontOwned(9.5f),
                        BackColor = Color.FromArgb(44, 36, 58),
                        ForeColor = Color.White,
                        BorderStyle = BorderStyle.FixedSingle
                    };

                    CheckBox chkTime = new CheckBox
                    {
                        Text = L("Atur Jam Notif:", "Reminder Time:", "通知時刻:", "알림 시간:"),
                        Location = new Point(16, 97),
                        Size = new Size(132, 22),
                        Font = UiFontOwned(8.8f),
                        Checked = false
                    };
                    DateTimePicker dtpTime = new DateTimePicker
                    {
                        Location = new Point(154, 95),
                        Size = new Size(86, 24),
                        Format = DateTimePickerFormat.Custom,
                        CustomFormat = "HH:mm",
                        ShowUpDown = true,
                        Enabled = false,
                        Value = DateTime.Today.AddHours(9)
                    };
                    chkTime.CheckedChanged += (s, e) => { dtpTime.Enabled = chkTime.Checked; };

                    Button btnSave = new Button
                    {
                        Text = L("Simpan ♥", "Save ♥", "保存 ♥", "저장 ♥"),
                        DialogResult = DialogResult.OK,
                        Location = new Point(146, 134),
                        Size = new Size(86, 28),
                        BackColor = th.Accent,
                        ForeColor = Color.FromArgb(24, 16, 28),
                        FlatStyle = FlatStyle.Flat,
                        Font = UiFontOwned(9f, FontStyle.Bold)
                    };
                    btnSave.FlatAppearance.BorderSize = 0;

                    Button btnCancel = new Button
                    {
                        Text = L("Batal", "Cancel", "キャンセル", "취소"),
                        DialogResult = DialogResult.Cancel,
                        Location = new Point(238, 134),
                        Size = new Size(86, 28),
                        BackColor = Color.FromArgb(56, 48, 70),
                        ForeColor = Color.White,
                        FlatStyle = FlatStyle.Flat,
                        Font = UiFontOwned(9f)
                    };
                    btnCancel.FlatAppearance.BorderSize = 0;

                    dlg.Controls.AddRange(new Control[] { lblDate, lblTitle, txtTitle, chkTime, dtpTime, btnSave, btnCancel });
                    dlg.AcceptButton = btnSave;
                    dlg.CancelButton = btnCancel;
                    dlg.Shown += (s, e) => { dlg.Activate(); txtTitle.Focus(); };

                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        string title = (txtTitle.Text ?? "").Trim();
                        if (!string.IsNullOrEmpty(title))
                        {
                            string timeStr = chkTime.Checked ? dtpTime.Value.ToString("HH:mm") : "";
                            calendarActivities.Add(new CalendarActivity
                            {
                                Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                                DateIso = calSelectedDate.ToString("yyyy-MM-dd"),
                                TimeText = timeStr,
                                Title = title,
                                IsDone = false,
                                NotifiedDay = "",
                                NotifiedTime = ""
                            });
                            SaveCalendarActivities();
                            calListScroll = 0;
                            SpawnSparkles(5);
                            TriggerPetBounce(0.24f);
                            SetSpeech(L(
                                "Oke! \"" + title + "\" dicatat utk " + calSelectedDate.ToString("dd MMM") + "~ ♥",
                                "Saved! \"" + title + "\" on " + calSelectedDate.ToString("MMM dd") + "~ ♥",
                                "了解！「" + title + "」を " + calSelectedDate.ToString("MM/dd") + " に登録したよ~ ♥",
                                "저장 완료! " + calSelectedDate.ToString("MM/dd") + "에 \"" + title + "\" 추가했어요~ ♥"));
                            if (calSelectedDate.Date == DateTime.Today)
                            {
                                CheckCalendarNotifications();
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                isShowingCalendarDialog = false;
            }
        }

        private void DrawCalendarTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            float leftW = Px(196);
            float gap = Px(6);
            RectangleF calCard = new RectangleF(area.X, area.Y, leftW, area.Height);
            RectangleF actCard = new RectangleF(calCard.Right + gap, area.Y, area.Width - leftW - gap, area.Height);

            using (GraphicsPath cp = BuildRoundRect(calCard, Px(12)))
            using (GraphicsPath ap = BuildRoundRect(actCard, Px(12)))
            using (SolidBrush cb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(cb, cp);
                g.FillPath(cb, ap);
            }

            // --- LEFT: MINI MONTH CALENDAR ---
            float cx = calCard.X + Px(6);
            float cw = calCard.Width - Px(12);
            float navY = calCard.Y + Px(4);
            float navH = Px(15);

            RectangleF prevR = new RectangleF(cx, navY, Px(18), navH);
            RectangleF nextR = new RectangleF(cx + cw - Px(18), navY, Px(18), navH);
            RectangleF monthR = new RectangleF(prevR.Right + Px(2), navY, cw - Px(40), navH);
            hitZones.Add(new HitZone("cal_prev_month", prevR));
            hitZones.Add(new HitZone("cal_next_month", nextR));
            hitZones.Add(new HitZone("cal_today", monthR));

            { Font nf = UiFont(7.3f, FontStyle.Bold);
            using (SolidBrush nb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            using (SolidBrush ab = new SolidBrush(WithAlpha(th.Accent, alpha)))
            {
                StringFormat cfmt = fmtCenterCenter;
                g.DrawString("<", nf, hoveredZoneId == "cal_prev_month" ? ab : nb, prevR, cfmt);
                g.DrawString(">", nf, hoveredZoneId == "cal_next_month" ? ab : nb, nextR, cfmt);
                g.DrawString(calDisplayMonth.ToString("MMM yyyy"), nf, hoveredZoneId == "cal_today" ? ab : nb, monthR, cfmt);
            } }

            string[] wkLabels =
            {
                L("M", "S", "日", "일"),
                L("S", "M", "月", "월"),
                L("S", "T", "火", "화"),
                L("R", "W", "水", "수"),
                L("K", "T", "木", "목"),
                L("J", "F", "金", "금"),
                L("S", "S", "土", "토")
            };
            float colW = cw / 7f;
            float wkY = navY + navH + Px(1);
            { Font wf = UiFont(6.2f, FontStyle.Bold);
            using (SolidBrush wb = new SolidBrush(WithAlpha(th.TextSecondary, alpha * 0.85f)))
            {
                StringFormat cfmt = fmtCenterCenter;
                for (int c = 0; c < 7; c++)
                {
                    g.DrawString(wkLabels[c], wf, wb, new RectangleF(cx + c * colW, wkY, colW, Px(10)), cfmt);
                }
            } }

            DateTime firstDay = new DateTime(calDisplayMonth.Year, calDisplayMonth.Month, 1);
            int startOffset = (int)firstDay.DayOfWeek; // 0=Sunday
            DateTime gridStart = firstDay.AddDays(-startOffset);
            float gridTop = wkY + Px(10.5f);
            float rowH = Px(11.2f);
            { Font df = UiFont(6.6f, FontStyle.Bold);
            {
                StringFormat cfmt = fmtCenterCenter;
                for (int r = 0; r < 6; r++)
                {
                    for (int c = 0; c < 7; c++)
                    {
                        DateTime d = gridStart.AddDays(r * 7 + c);
                        RectangleF cell = new RectangleF(cx + c * colW + Px(1), gridTop + r * rowH, colW - Px(2), rowH - Px(0.5f));
                        string iso = d.ToString("yyyy-MM-dd");
                        string zid = "cal_day_" + iso;
                        hitZones.Add(new HitZone(zid, cell));

                        bool inMonth = (d.Month == calDisplayMonth.Month);
                        bool isSel = (d.Date == calSelectedDate.Date);
                        bool isToday = (d.Date == DateTime.Today);
                        int pendingCnt = CountPendingActivitiesForDate(d);
                        bool hasAny = pendingCnt > 0 || GetActivitiesForDate(d).Count > 0;

                        if (isSel)
                        {
                            using (GraphicsPath sp = BuildRoundRect(cell, Px(4)))
                            using (SolidBrush sb = new SolidBrush(WithAlpha(th.Accent, alpha * 0.92f)))
                            {
                                g.FillPath(sb, sp);
                            }
                        }
                        else if (isToday)
                        {
                            using (GraphicsPath tp = BuildRoundRect(cell, Px(4)))
                            using (Pen tpen = new Pen(WithAlpha(th.Accent, alpha * 0.85f), Px(1f)))
                            {
                                g.DrawPath(tpen, tp);
                            }
                        }
                        else if (hoveredZoneId == zid)
                        {
                            using (GraphicsPath hp = BuildRoundRect(cell, Px(4)))
                            using (SolidBrush hb = new SolidBrush(WithAlpha(th.CardHover, alpha)))
                            {
                                g.FillPath(hb, hp);
                            }
                        }

                        Color txtCol = isSel ? Color.FromArgb(24, 16, 28) : (inMonth ? th.TextPrimary : th.TextSecondary);
                        float txtAlpha = inMonth ? alpha : alpha * 0.42f;
                        using (SolidBrush tb = new SolidBrush(WithAlpha(txtCol, txtAlpha)))
                        {
                            g.DrawString(d.Day.ToString(), df, tb, cell, cfmt);
                        }

                        if (hasAny)
                        {
                            Color dotCol = pendingCnt > 0
                                ? (isSel ? Color.FromArgb(24, 16, 28) : Color.FromArgb(255, 198, 108))
                                : th.TextSecondary;
                            using (SolidBrush db = new SolidBrush(WithAlpha(dotCol, alpha * 0.95f)))
                            {
                                float ds = Px(2.6f);
                                g.FillEllipse(db, cell.Right - ds - Px(1.5f), cell.Bottom - ds - Px(0.5f), ds, ds);
                            }
                        }
                    }
                }
            } }

            // --- RIGHT: SELECTED DATE ACTIVITIES ---
            float ax = actCard.X + Px(8);
            float aw = actCard.Width - Px(16);
            float topY = actCard.Y + Px(6);

            List<CalendarActivity> dayList = GetActivitiesForDate(calSelectedDate);
            if (calListScroll > Math.Max(0, dayList.Count - 3)) calListScroll = Math.Max(0, dayList.Count - 3);

            string dayHeader = (calSelectedDate.Date == DateTime.Today)
                ? L("Hari Ini • ", "Today • ", "今日 • ", "오늘 • ") + calSelectedDate.ToString("dd MMM")
                : calSelectedDate.ToString("ddd, dd MMM");
            RectangleF addBtn = new RectangleF(actCard.Right - Px(68), topY, Px(60), Px(18));
            hitZones.Add(new HitZone("cal_add", addBtn));
            using (GraphicsPath ap2 = BuildRoundRect(addBtn, Px(8)))
            using (SolidBrush ab2 = new SolidBrush(WithAlpha(hoveredZoneId == "cal_add" ? th.Accent : th.AccentSoft, alpha)))
            { Font hf = UiFont(7.6f, FontStyle.Bold);
            { Font bf = UiFont(7.1f, FontStyle.Bold);
            using (SolidBrush hb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            using (SolidBrush abTxt = new SolidBrush(WithAlpha(hoveredZoneId == "cal_add" ? Color.FromArgb(24, 16, 28) : th.Accent, alpha)))
            {
                g.DrawString(dayHeader + " (" + dayList.Count + ")", hf, hb, new RectangleF(ax, topY, aw - Px(64), Px(18)));
                g.FillPath(ab2, ap2);
                StringFormat cfmt = fmtCenterCenter;
                g.DrawString(L("+ Tambah", "+ Add", "+ 追加", "+ 추가"), bf, abTxt, addBtn, cfmt);
            } } }

            float listY = topY + Px(21);
            if (dayList.Count == 0)
            {
                { Font ef = UiFont(7.6f, FontStyle.Regular);
                using (SolidBrush eb = new SolidBrush(WithAlpha(th.TextSecondary, alpha * 0.85f)))
                {
                    StringFormat cfmt = fmtCenterCenter;
                    g.DrawString(
                        L("Belum ada aktivitas di tanggal ini~\nKlik '+ Tambah' untuk buat pengingat!",
                          "No activities on this date~\nClick '+ Add' to schedule a reminder!",
                          "この日の予定はありません~\n「+ 追加」から登録できるよ！",
                          "이 날짜에 일정이 없어요~\n'+ 추가'를 눌러 알림을 등록해보세요!"),
                        ef, eb, new RectangleF(ax, listY, aw, Px(64)), cfmt);
                } }
                return;
            }

            float itemH = Px(21);
            float itemGap = Px(2.5f);
            bool hasMore = dayList.Count > 3;
            float rowW = hasMore ? (aw - Px(16)) : aw;

            for (int r = 0; r < 3 && (calListScroll + r) < dayList.Count; r++)
            {
                CalendarActivity act = dayList[calListScroll + r];
                float ry = listY + r * (itemH + itemGap);
                RectangleF rowR = new RectangleF(ax, ry, rowW, itemH);
                RectangleF chkR = new RectangleF(rowR.X + Px(2), ry + Px(2), Px(17), Px(17));
                RectangleF delR = new RectangleF(rowR.Right - Px(19), ry + Px(2), Px(17), Px(17));
                hitZones.Add(new HitZone("cal_toggle_" + act.Id, chkR));
                hitZones.Add(new HitZone("cal_del_" + act.Id, delR));

                using (GraphicsPath rp = BuildRoundRect(rowR, Px(7)))
                using (SolidBrush rb = new SolidBrush(WithAlpha(Color.FromArgb(30, 255, 255, 255), alpha * 0.55f)))
                {
                    g.FillPath(rb, rp);
                }

                { Font cf = UiFont(8.0f, FontStyle.Bold);
                using (SolidBrush cbTxt = new SolidBrush(WithAlpha(act.IsDone ? Color.FromArgb(118, 232, 168) : th.Accent, alpha)))
                using (SolidBrush dbTxt = new SolidBrush(WithAlpha(hoveredZoneId == ("cal_del_" + act.Id) ? Color.FromArgb(255, 118, 144) : th.TextSecondary, alpha)))
                {
                    StringFormat cfmt = fmtCenterCenter;
                    g.DrawString(act.IsDone ? "✓" : "○", cf, cbTxt, chkR, cfmt);
                    g.DrawString("×", cf, dbTxt, delR, cfmt);
                } }

                float textLeft = chkR.Right + Px(3);
                if (!string.IsNullOrEmpty(act.TimeText))
                {
                    RectangleF timePill = new RectangleF(textLeft, ry + Px(3), Px(34), Px(15));
                    using (GraphicsPath tp = BuildRoundRect(timePill, Px(5)))
                    using (SolidBrush tpb = new SolidBrush(WithAlpha(th.AccentSoft, alpha)))
                    { Font tf = UiFont(6.6f, FontStyle.Bold);
                    using (SolidBrush ttb = new SolidBrush(WithAlpha(th.Accent, alpha)))
                    {
                        g.FillPath(tpb, tp);
                        StringFormat cfmt = fmtCenterCenter;
                        g.DrawString(act.TimeText, tf, ttb, timePill, cfmt);
                    } }
                    textLeft = timePill.Right + Px(4);
                }

                RectangleF titleR = new RectangleF(textLeft, ry + Px(2), Math.Max(Px(30), delR.X - textLeft - Px(2)), Px(17));
                { Font tf = UiFont(7.4f, act.IsDone ? FontStyle.Strikeout : FontStyle.Regular);
                using (SolidBrush tb = new SolidBrush(WithAlpha(act.IsDone ? th.TextSecondary : th.TextPrimary, alpha)))
                {
                    StringFormat lfmt = fmtNearCenterEllipsisNoWrap;
                    g.DrawString(act.Title, tf, tb, titleR, lfmt);
                } }
            }

            if (hasMore)
            {
                RectangleF upR = new RectangleF(actCard.Right - Px(20), listY, Px(14), Px(30));
                RectangleF dnR = new RectangleF(actCard.Right - Px(20), listY + Px(34), Px(14), Px(30));
                hitZones.Add(new HitZone("cal_scroll_up", upR));
                hitZones.Add(new HitZone("cal_scroll_down", dnR));
                { Font sf = UiFont(6.8f, FontStyle.Bold);
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    StringFormat cfmt = fmtCenterCenter;
                    g.DrawString("▲", sf, sb, upR, cfmt);
                    g.DrawString("▼", sf, sb, dnR, cfmt);
                } }
            }
        }

        private void StartConnectivityWatcherThread()
        {
            connectivityWatcherThread = new Thread(ConnectivityWatcherLoop);
            connectivityWatcherThread.IsBackground = true;
            connectivityWatcherThread.Start();
        }

        private void ConnectivityWatcherLoop()
        {
            bool baselineReady = false;
            bool prevWifiConnected = false;
            string prevWifiSsid = "";
            int wifiDownConfirmTicks = 0;

            bool prevBtRadioPresent = false;
            Dictionary<string, string> prevBtDevices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // Initial settle so startup baseline captures current power, Wi-Fi, and Bluetooth state cleanly
            CheckPowerPlugTransition();
            for (int i = 0; i < 8 && !scannerStopping; i++)
                Thread.Sleep(150);

            while (!scannerStopping)
            {
                try
                {
                    // 1. Check Wi-Fi connection state & SSID / Profile Name
                    string curSsid;
                    bool curWifi = QueryWindowsWifiState(out curSsid);

                    if (!baselineReady)
                    {
                        prevWifiConnected = curWifi;
                        prevWifiSsid = curSsid;
                    }
                    else
                    {
                        if (curWifi && !prevWifiConnected)
                        {
                            wifiDownConfirmTicks = 0;
                            prevWifiConnected = true;
                            prevWifiSsid = curSsid;
                            EnqueueHardwareEvent(HardwareEventKind.WifiConnected, curSsid);
                        }
                        else if (!curWifi && prevWifiConnected)
                        {
                            wifiDownConfirmTicks++;
                            if (wifiDownConfirmTicks >= 2) // ~2.4s confirm avoids false alarm during mesh roaming
                            {
                                wifiDownConfirmTicks = 0;
                                prevWifiConnected = false;
                                prevWifiSsid = "";
                                EnqueueHardwareEvent(HardwareEventKind.WifiDisconnected, "");
                            }
                        }
                        else
                        {
                            wifiDownConfirmTicks = 0;
                            if (curWifi && !string.IsNullOrEmpty(curSsid))
                                prevWifiSsid = curSsid;
                        }
                    }

                    // 2. Check Bluetooth Radio & Connected Classic + BLE Devices
                    bool curBtRadio;
                    Dictionary<string, string> curBtDevices = QueryWindowsBluetoothConnectedDevices(out curBtRadio);

                    if (!baselineReady)
                    {
                        prevBtRadioPresent = curBtRadio;
                        prevBtDevices = curBtDevices;
                        baselineReady = true;
                    }
                    else
                    {
                        // Check newly connected Bluetooth devices
                        string newlyConnectedName = null;
                        foreach (KeyValuePair<string, string> kv in curBtDevices)
                        {
                            if (!prevBtDevices.ContainsKey(kv.Key))
                            {
                                newlyConnectedName = kv.Value;
                                break;
                            }
                        }

                        // Check newly disconnected Bluetooth devices
                        string newlyDisconnectedName = null;
                        foreach (KeyValuePair<string, string> kv in prevBtDevices)
                        {
                            if (!curBtDevices.ContainsKey(kv.Key))
                            {
                                newlyDisconnectedName = kv.Value;
                                break;
                            }
                        }

                        if (!string.IsNullOrEmpty(newlyConnectedName))
                        {
                            EnqueueHardwareEvent(HardwareEventKind.BluetoothConnected, newlyConnectedName);
                        }
                        else if (!string.IsNullOrEmpty(newlyDisconnectedName))
                        {
                            EnqueueHardwareEvent(HardwareEventKind.BluetoothDisconnected, newlyDisconnectedName);
                        }
                        else if (curBtRadio != prevBtRadioPresent)
                        {
                            EnqueueHardwareEvent(
                                curBtRadio ? HardwareEventKind.BluetoothConnected : HardwareEventKind.BluetoothDisconnected,
                                curBtRadio ? L("Bluetooth Aktif", "Bluetooth Enabled", "Bluetooth オン", "Bluetooth 켜짐")
                                           : L("Bluetooth Dimatikan", "Bluetooth Turned Off", "Bluetooth オフ", "Bluetooth 꺼짐"));
                        }

                        prevBtRadioPresent = curBtRadio;
                        prevBtDevices = curBtDevices;
                    }
                }
                catch
                {
                }

                deviceChangeHint = false;
                for (int s = 0; s < 13 && !scannerStopping; s++)
                {
                    if (deviceChangeHint) break;
                    Thread.Sleep(100);
                }
            }
        }

        private static bool QueryWindowsWifiState(out string ssidOrName)
        {
            ssidOrName = "";

            // Layer 1: Native wlanapi.dll (detects exact connected state + Wi-Fi Profile / SSID name!)
            try
            {
                uint negVer;
                IntPtr hClient;
                if (NativeMethods.WlanOpenHandle(2, IntPtr.Zero, out negVer, out hClient) == 0 && hClient != IntPtr.Zero)
                {
                    try
                    {
                        IntPtr pList;
                        if (NativeMethods.WlanEnumInterfaces(hClient, IntPtr.Zero, out pList) == 0 && pList != IntPtr.Zero)
                        {
                            try
                            {
                                int count = Marshal.ReadInt32(pList, 0);
                                int infoSize = Marshal.SizeOf(typeof(NativeMethods.WLAN_INTERFACE_INFO));
                                long basePtr = pList.ToInt64() + 8;

                                for (int i = 0; i < count && i < 8; i++)
                                {
                                    IntPtr itemPtr = new IntPtr(basePtr + (long)i * infoSize);
                                    NativeMethods.WLAN_INTERFACE_INFO info =
                                        (NativeMethods.WLAN_INTERFACE_INFO)Marshal.PtrToStructure(itemPtr, typeof(NativeMethods.WLAN_INTERFACE_INFO));
                                    if (info.isState == 1) // wlan_interface_state_connected = 1
                                    {
                                        Guid guid = info.InterfaceGuid;
                                        uint dataSize;
                                        IntPtr pConn;
                                        // 7 = wlan_intf_opcode_current_connection; strProfileName is WCHAR[256] at offset +8
                                        if (NativeMethods.WlanQueryInterface(hClient, ref guid, 7, IntPtr.Zero, out dataSize, out pConn, IntPtr.Zero) == 0 &&
                                            pConn != IntPtr.Zero)
                                        {
                                            try
                                            {
                                                if (dataSize >= 520)
                                                {
                                                    string prof = Marshal.PtrToStringUni(new IntPtr(pConn.ToInt64() + 8));
                                                    if (!string.IsNullOrEmpty(prof))
                                                        ssidOrName = prof.Trim();
                                                }
                                            }
                                            finally
                                            {
                                                NativeMethods.WlanFreeMemory(pConn);
                                            }
                                        }
                                        if (string.IsNullOrEmpty(ssidOrName))
                                            ssidOrName = "Wi-Fi";
                                        return true;
                                    }
                                }
                                if (count > 0)
                                    return false;
                            }
                            finally
                            {
                                NativeMethods.WlanFreeMemory(pList);
                            }
                        }
                    }
                    finally
                    {
                        NativeMethods.WlanCloseHandle(hClient, IntPtr.Zero);
                    }
                }
            }
            catch
            {
            }

            // Layer 2: Managed NetworkInterface fallback
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface ni = nics[i];
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                        ni.OperationalStatus == OperationalStatus.Up)
                    {
                        ssidOrName = string.IsNullOrEmpty(ni.Name) ? "Wi-Fi" : ni.Name;
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static Dictionary<string, string> QueryWindowsBluetoothConnectedDevices(out bool radioPresent)
        {
            radioPresent = false;
            Dictionary<string, string> connected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 1. Check Bluetooth Radio + Paired Classic Bluetooth devices (Headphones, TWS, Speakers, Controllers) via bthprops.cpl
            try
            {
                NativeMethods.BLUETOOTH_FIND_RADIO_PARAMS rp = new NativeMethods.BLUETOOTH_FIND_RADIO_PARAMS
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BLUETOOTH_FIND_RADIO_PARAMS))
                };
                IntPtr hRadio;
                IntPtr hRadioFind = NativeMethods.BluetoothFindFirstRadio(ref rp, out hRadio);
                if (hRadioFind != IntPtr.Zero)
                {
                    radioPresent = true;
                    try { if (hRadio != IntPtr.Zero) NativeMethods.CloseHandle(hRadio); } catch { }
                    try { NativeMethods.BluetoothFindRadioClose(hRadioFind); } catch { }
                }

                if (radioPresent)
                {
                    NativeMethods.BLUETOOTH_DEVICE_SEARCH_PARAMS sp = new NativeMethods.BLUETOOTH_DEVICE_SEARCH_PARAMS
                    {
                        dwSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BLUETOOTH_DEVICE_SEARCH_PARAMS)),
                        fReturnAuthenticated = 1,
                        fReturnRemembered = 1,
                        fReturnUnknown = 0,
                        fReturnConnected = 1,
                        fIssueInquiry = 0, // Instant cached check (< 1ms), no slow air inquiry!
                        cTimeoutMultiplier = 0,
                        hRadio = IntPtr.Zero
                    };
                    NativeMethods.BLUETOOTH_DEVICE_INFO di = new NativeMethods.BLUETOOTH_DEVICE_INFO
                    {
                        dwSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BLUETOOTH_DEVICE_INFO))
                    };

                    IntPtr hDevFind = NativeMethods.BluetoothFindFirstDevice(ref sp, ref di);
                    if (hDevFind != IntPtr.Zero)
                    {
                        try
                        {
                            do
                            {
                                if (di.fConnected != 0)
                                {
                                    string key = "BTH_" + di.Address.ToString("X12", CultureInfo.InvariantCulture);
                                    string name = string.IsNullOrEmpty(di.szName) ? "Bluetooth Device" : di.szName.Trim();
                                    connected[key] = name;
                                }
                            }
                            while (NativeMethods.BluetoothFindNextDevice(hDevFind, ref di));
                        }
                        finally
                        {
                            NativeMethods.BluetoothFindDeviceClose(hDevFind);
                        }
                    }
                }
            }
            catch
            {
            }

            // 2. Check Connected Bluetooth LE (BLE) peripherals (BLE Mice, Keyboards, Earbuds) via SetupAPI GUID_BLUETOOTHLE_DEVICE_INTERFACE
            try
            {
                Guid bleGuid = new Guid("781aee18-7733-4ce4-add0-91f41c67b592");
                IntPtr hDevInfo = NativeMethods.SetupDiGetClassDevsW(
                    ref bleGuid, null, IntPtr.Zero,
                    NativeMethods.DIGCF_PRESENT | NativeMethods.DIGCF_DEVICEINTERFACE);
                if (hDevInfo != IntPtr.Zero && hDevInfo.ToInt64() != -1)
                {
                    try
                    {
                        StringBuilder nameBuf = new StringBuilder(256);
                        for (uint idx = 0; idx < 32; idx++)
                        {
                            NativeMethods.SP_DEVINFO_DATA devData = new NativeMethods.SP_DEVINFO_DATA
                            {
                                cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVINFO_DATA))
                            };
                            if (!NativeMethods.SetupDiEnumDeviceInfo(hDevInfo, idx, ref devData))
                                break;

                            nameBuf.Length = 0;
                            uint regType;
                            uint reqSize;
                            if (NativeMethods.SetupDiGetDeviceRegistryPropertyW(
                                hDevInfo, ref devData, NativeMethods.SPDRP_FRIENDLYNAME,
                                out regType, nameBuf, (uint)nameBuf.Capacity * 2, out reqSize))
                            {
                                string bleName = nameBuf.ToString().Trim();
                                if (!string.IsNullOrEmpty(bleName))
                                {
                                    string key = "BLE_" + bleName;
                                    if (!connected.ContainsKey(key))
                                        connected[key] = bleName;
                                }
                            }
                        }
                    }
                    finally
                    {
                        NativeMethods.SetupDiDestroyDeviceInfoList(hDevInfo);
                    }
                }
            }
            catch
            {
            }

            return connected;
        }

        // =========================================================================
        // Live Weather Engine (v1.12.12): IP-based location + Open-Meteo (no API key),
        // refreshed every 30 minutes. Alerts (rain soon / overcast) fire once per day per kind.
        // =========================================================================

        private void StartWeatherBackgroundThread()
        {
            weatherThread = new Thread(WeatherLoop);
            weatherThread.IsBackground = true;
            weatherThread.Start();
        }

        private void WeatherLoop()
        {
            for (int i = 0; i < 20 && !scannerStopping; i++)
                Thread.Sleep(250); // first fetch ~5s after launch so startup stays snappy
            while (!scannerStopping)
            {
                FetchWeatherOnce();
                for (int s = 0; s < 1800 && !scannerStopping; s++)
                    Thread.Sleep(1000); // refresh every 30 minutes in 1s slices (instant shutdown)
            }
        }

        private void TriggerWeatherRefresh()
        {
            if (weatherIsFetching) return;
            Thread t = new Thread(() => FetchWeatherOnce());
            t.IsBackground = true;
            t.Start();
        }

        private static string HttpGetStringWx(string url)
        {
            try
            {
                EnableTls12();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "MochiNotch-Weather/" + AppVersionString;
                req.Accept = "application/json";
                req.Timeout = 12000;
                req.ReadWriteTimeout = 12000;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch
            {
                return null;
            }
        }

        private static string WxJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static bool WxJsonDouble(string json, string key, out double value)
        {
            value = 0.0;
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?)");
            if (!m.Success) return false;
            return double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        // Extracts one top-level JSON object (e.g. "current":{...}) by brace matching, so scalar
        // weather fields are read from the current-conditions block instead of the first textual
        // match anywhere in the document (which could be a *_units label or an hourly value).
        private static string WxExtractObjectBlock(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
            string needle = "\"" + key + "\":{";
            int start = json.IndexOf(needle, StringComparison.Ordinal);
            if (start < 0) return "";
            int objStart = start + needle.Length - 1;
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = objStart; i < json.Length; i++)
            {
                char ch = json[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (ch == '\\') escaped = true;
                    else if (ch == '"') inString = false;
                    continue;
                }
                if (ch == '"') inString = true;
                else if (ch == '{') depth++;
                else if (ch == '}')
                {
                    depth--;
                    if (depth == 0) return json.Substring(objStart, i - objStart + 1);
                }
            }
            return "";
        }

        private static int InferCloudCoverFromCode(int code)
        {
            if (code == 0) return 5;
            if (code == 1) return 20;
            if (code == 2) return 50;
            if (code == 3 || code == 45 || code == 48) return 100;
            if (code == 95 || code == 96 || code == 99) return 90;
            if (IsRainWeatherCode(code)) return 85;
            if (code == 71 || code == 73 || code == 75 || code == 77 || code == 85 || code == 86) return 80;
            return 50;
        }

        private static List<double?> WxJsonNumberArray(string json, string key)
        {
            List<double?> result = new List<double?>();
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!m.Success) return result;
            string[] parts = m.Groups[1].Value.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                double v;
                if (tok.Length == 0 || tok == "null") result.Add(null);
                else if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) result.Add(v);
                else result.Add(null);
            }
            return result;
        }

        private static List<int> WxJsonIntArray(string json, string key)
        {
            List<int> result = new List<int>();
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!m.Success) return result;
            string[] parts = m.Groups[1].Value.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                int v;
                result.Add(int.TryParse(tok, out v) ? v : -1);
            }
            return result;
        }

        private static List<string> WxJsonStringArray(string json, string key)
        {
            List<string> result = new List<string>();
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!m.Success) return result;
            string[] parts = m.Groups[1].Value.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                if (tok.Length >= 2 && tok[0] == '"' && tok[tok.Length - 1] == '"')
                    tok = tok.Substring(1, tok.Length - 2);
                result.Add(tok);
            }
            return result;
        }

        private static bool IsRainWeatherCode(int code)
        {
            return code == 51 || code == 53 || code == 55 || code == 56 || code == 57 ||
                   code == 61 || code == 63 || code == 65 || code == 66 || code == 67 ||
                   code == 80 || code == 81 || code == 82 || code == 95 || code == 96 || code == 99;
        }

        private void TryUpdateWeatherLocation()
        {
            try
            {
                string json = HttpGetStringWx("https://ipwho.is/");
                if (!string.IsNullOrEmpty(json) && Regex.IsMatch(json, "\"success\"\\s*:\\s*true"))
                {
                    double lat, lon;
                    if (WxJsonDouble(json, "latitude", out lat) && WxJsonDouble(json, "longitude", out lon))
                    {
                        weatherLat = lat;
                        weatherLon = lon;
                        weatherHasLocation = true;
                        weatherCity = WxJsonString(json, "city");
                        weatherRegion = WxJsonString(json, "region");
                        weatherCountry = WxJsonString(json, "country");
                        return;
                    }
                }
            }
            catch
            {
            }

            try
            {
                string json2 = HttpGetStringWx("https://get.geojs.io/v1/ip/geo.json");
                if (!string.IsNullOrEmpty(json2))
                {
                    double lat, lon;
                    string latS = WxJsonString(json2, "latitude");
                    string lonS = WxJsonString(json2, "longitude");
                    if (double.TryParse(latS, NumberStyles.Float, CultureInfo.InvariantCulture, out lat) &&
                        double.TryParse(lonS, NumberStyles.Float, CultureInfo.InvariantCulture, out lon))
                    {
                        weatherLat = lat;
                        weatherLon = lon;
                        weatherHasLocation = true;
                        weatherCity = WxJsonString(json2, "city");
                        weatherRegion = WxJsonString(json2, "region_name");
                        weatherCountry = WxJsonString(json2, "country_name");
                    }
                }
            }
            catch
            {
            }
        }

        private void FetchWeatherOnce()
        {
            if (weatherIsFetching) return;
            weatherIsFetching = true;
            try
            {
                if (!weatherHasLocation) TryUpdateWeatherLocation();
                if (!weatherHasLocation) return;

                string url = "https://api.open-meteo.com/v1/forecast?latitude=" + weatherLat.ToString("F4", CultureInfo.InvariantCulture)
                    + "&longitude=" + weatherLon.ToString("F4", CultureInfo.InvariantCulture)
                    + "&current=temperature_2m,weather_code,cloud_cover,is_day"
                    + "&hourly=precipitation_probability,weather_code"
                    + "&forecast_days=2&timezone=auto";
                string json = HttpGetStringWx(url);
                if (string.IsNullOrEmpty(json)) return;

                string currentBlock = WxExtractObjectBlock(json, "current");
                string parseScope = !string.IsNullOrEmpty(currentBlock) ? currentBlock : json;

                double temp;
                if (!WxJsonDouble(parseScope, "temperature_2m", out temp)) return;
                double codeD;
                int code = WxJsonDouble(parseScope, "weather_code", out codeD) ? (int)Math.Round(codeD) : -1;
                if (code < 0) return; // never publish an unknown condition as permanent cloudiness

                double cloudD;
                int cloud = WxJsonDouble(parseScope, "cloud_cover", out cloudD) ? (int)Math.Round(cloudD) : InferCloudCoverFromCode(code);
                double isDayD = 1.0;
                WxJsonDouble(parseScope, "is_day", out isDayD);

                weatherTempC = (float)temp;
                weatherCode = code;
                weatherCloudCover = cloud;
                weatherIsDay = isDayD > 0.5;

                int maxProb = -1;
                bool rainSoonCode = false;
                try
                {
                    List<double?> probs = WxJsonNumberArray(json, "precipitation_probability");
                    List<int> codes = WxJsonIntArray(json, "weather_code");
                    List<string> times = WxJsonStringArray(json, "time");
                    string curTime = WxJsonString(parseScope, "time");
                    int idx = 0;
                    if (times.Count > 0 && !string.IsNullOrEmpty(curTime))
                    {
                        // Current timestamps use 15-minute steps (e.g. 07:15) while hourly entries
                        // are on the hour (07:00), so floor to the hour before exact matching.
                        string hourPrefix = curTime.Length >= 13 ? curTime.Substring(0, 13) : curTime;
                        int found = -1;
                        for (int i = 0; i < times.Count; i++)
                        {
                            if (times[i] == curTime) { found = i; break; }
                        }
                        if (found < 0 && hourPrefix != curTime)
                        {
                            // hourPrefix is "yyyy-MM-ddTHH" (13 chars): match the hourly entry in that hour.
                            for (int i = 0; i < times.Count; i++)
                            {
                                if (times[i].Length >= 13 && times[i].Substring(0, 13) == hourPrefix) { found = i; break; }
                            }
                        }
                        if (found >= 0) idx = found;
                        else
                        {
                            int bestDist = int.MaxValue;
                            for (int i = 0; i < times.Count; i++)
                            {
                                int dist = Math.Abs(string.Compare(times[i], curTime, StringComparison.Ordinal));
                                if (dist < bestDist)
                                {
                                    bestDist = dist;
                                    idx = i;
                                }
                            }
                        }
                    }
                    for (int k = idx; k < Math.Min(idx + 3, probs.Count); k++)
                    {
                        if (probs[k].HasValue) maxProb = Math.Max(maxProb, (int)Math.Round(probs[k].Value));
                    }
                    for (int k = idx; k < Math.Min(idx + 3, codes.Count); k++)
                    {
                        if (IsRainWeatherCode(codes[k])) rainSoonCode = true;
                    }
                }
                catch
                {
                }
                weatherRainProbNext3h = maxProb;
                weatherReady = true;
                EvaluateWeatherAlerts(rainSoonCode);
            }
            catch
            {
            }
            finally
            {
                weatherIsFetching = false;
            }
        }

        private void EvaluateWeatherAlerts(bool rainSoonCode)
        {
            if (!weatherReady) return;
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            string citySuffix = !string.IsNullOrEmpty(GetWeatherLocationText()) ? (" • " + GetWeatherLocationText()) : "";

            bool rainingNow = IsRainWeatherCode(weatherCode);
            bool rainComing = rainingNow || rainSoonCode || weatherRainProbNext3h >= 60;
            if (rainComing && lastWeatherRainAlertDay != today)
            {
                lastWeatherRainAlertDay = today;
                if (rainingNow)
                {
                    pendingWeatherAlertDetail = L("Sedang hujan sekarang — hati-hati jalan licin~ ☂", "It's raining now — slippery roads, careful~ ☂", "現在雨が降っています — 足元に注意してね~ ☂", "현재 비가 내리고 있어요 — 미끄러운 길 조심하세요~ ☂") + citySuffix;
                }
                else
                {
                    int p = Math.Max(0, weatherRainProbNext3h);
                    pendingWeatherAlertDetail = L(
                        "Hujan diperkirakan dalam 1-3 jam (probabilitas " + p + "%) — bawa payung yaa~ ☂",
                        "Rain expected within 1-3 hours (" + p + "%) — bring an umbrella~ ☂",
                        "1〜3時間以内に雨の予報（確率" + p + "%）— 傘を持ってね~ ☂",
                        "1~3시간 이내 비 예보 (확률 " + p + "%) — 우산을 챙기세요~ ☂") + citySuffix;
                }
                return;
            }

            bool cloudy = (weatherCode == 3) || weatherCloudCover >= 85;
            if (cloudy && lastWeatherCloudAlertDay != today)
            {
                lastWeatherCloudAlertDay = today;
                pendingWeatherAlertDetail = L(
                    "Langit mendung (tutupan awan " + Math.Max(0, weatherCloudCover) + "%) — mungkin hujan, tetap waspada yaa~ ☁",
                    "Overcast skies (cloud cover " + Math.Max(0, weatherCloudCover) + "%) — rain possible, stay alert~ ☁",
                    "曇り空です（雲量" + Math.Max(0, weatherCloudCover) + "%）— 雨の可能性も、注意してね~ ☁",
                    "흐린 하늘입니다 (구름량 " + Math.Max(0, weatherCloudCover) + "%) — 비가 올 수 있으니 조심하세요~ ☁") + citySuffix;
            }
        }

        private string GetWeatherConditionText()
        {
            int c = weatherCode;
            if (c == 0) return weatherIsDay ? L("Cerah", "Clear", "快晴", "맑음") : L("Malam Cerah", "Clear Night", "晴れた夜", "맑은 밤");
            if (c == 1) return L("Cerah Berawan", "Mostly Clear", "ほぼ快晴", "대체로 맑음");
            if (c == 2) return L("Berawan Sebagian", "Partly Cloudy", "ところにより曇り", "부분적 흐림");
            if (c == 3) return L("Mendung", "Overcast", "曇り", "흐림");
            if (c == 45 || c == 48) return L("Kabut", "Foggy", "霧", "안개");
            if (c == 51 || c == 53 || c == 55 || c == 56 || c == 57) return L("Gerimis", "Drizzle", "霧雨", "이슬비");
            if (c == 61 || c == 63 || c == 65 || c == 66 || c == 67) return L("Hujan", "Rain", "雨", "비");
            if (c == 80 || c == 81 || c == 82) return L("Hujan Lokal", "Rain Showers", "にわか雨", "소나기");
            if (c == 71 || c == 73 || c == 75 || c == 77 || c == 85 || c == 86) return L("Salju", "Snow", "雪", "눈");
            if (c == 95 || c == 96 || c == 99) return L("Badai Petir", "Thunderstorm", "雷雨", "천둥번개");
            return L("Berawan", "Cloudy", "曇り", "흐림");
        }

        // Location label (v1.12.13): "Region • City" (e.g. prefecture • city in Japan) when they
        // differ, otherwise just the city (or the region alone). Used by the System tab segment
        // and by weather alert messages.
        private string GetWeatherLocationText()
        {
            string region = weatherRegion ?? "";
            string city = weatherCity ?? "";
            if (string.IsNullOrEmpty(city)) return region;
            if (!string.IsNullOrEmpty(region) && !string.Equals(region, city, StringComparison.OrdinalIgnoreCase))
                return region + " • " + city;
            return city;
        }

        private string GetWeatherSymbolText()
        {
            int c = weatherCode;
            if (c == 0) return weatherIsDay ? "☀" : "☾";
            if (c == 95 || c == 96 || c == 99) return "⚡";
            if (c == 71 || c == 73 || c == 75 || c == 77 || c == 85 || c == 86) return "❄";
            if (IsRainWeatherCode(c)) return "☂";
            return "☁";
        }

        private void StartOtaBackgroundChecker()
        {
            otaCheckerThread = new Thread(() =>
            {
                // Initial quiet check 6 seconds after launch, then every 30 minutes
                for (int i = 0; i < 12 && !scannerStopping; i++)
                    Thread.Sleep(500);

                while (!scannerStopping)
                {
                    CheckGitHubReleaseOnce(false);

                    // Sleep 30 minutes in 1-second slices so shutdown is instant
                    for (int s = 0; s < 1800 && !scannerStopping; s++)
                        Thread.Sleep(1000);
                }
            });
            otaCheckerThread.IsBackground = true;
            otaCheckerThread.Start();
        }

        private void TriggerManualOtaCheck()
        {
            if (otaIsChecking || otaIsDownloading) return;
            SetSpeech(L(
                "Mengecek rilis terbaru di GitHub... ♪",
                "Checking latest release on GitHub... ♪",
                "GitHubで最新リリースを確認中... ♪",
                "GitHub에서 최신 릴리스 확인 중... ♪"));
            Thread t = new Thread(() => CheckGitHubReleaseOnce(true));
            t.IsBackground = true;
            t.Start();
        }

        private void CheckGitHubReleaseOnce(bool manualTrigger)
        {
            if (otaIsChecking || otaIsDownloading) return;
            otaIsChecking = true;
            try
            {
                EnableTls12();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(GitHubLatestApiUrl);
                req.Method = "GET";
                req.UserAgent = "MochiNotch-Windows-OTA/" + AppVersionString;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 12000;
                req.ReadWriteTimeout = 12000;

                string json;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    json = sr.ReadToEnd();
                }

                otaCheckedOnce = true;

                Match tagMatch = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                if (!tagMatch.Success)
                {
                    if (manualTrigger)
                        pendingUiSpeechFromBg = L("Belum ada rilis baru di GitHub~ ♥", "No new release found on GitHub~ ♥", "新しいリリースはまだないよ~ ♥", "새 릴리스가 아직 없어요~ ♥");
                    return;
                }

                string rawTag = tagMatch.Groups[1].Value.Trim();
                string cleanRemoteVer = NormalizeVersionString(rawTag);

                string foundExeUrl = "";
                string foundSetupUrl = "";
                MatchCollection urlMatches = Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
                foreach (Match m in urlMatches)
                {
                    string u = m.Groups[1].Value;
                    if (u.EndsWith("/MochiNotch.exe", StringComparison.OrdinalIgnoreCase))
                        foundExeUrl = u;
                    else if (u.EndsWith("/MochiNotchSetup.exe", StringComparison.OrdinalIgnoreCase))
                        foundSetupUrl = u;
                }

                if (IsRemoteVersionNewer(cleanRemoteVer, AppVersionString))
                {
                    bool wasAlreadyNotified = otaUpdateAvailable && (otaLatestVersion == cleanRemoteVer);
                    otaLatestVersion = cleanRemoteVer;
                    otaDownloadExeUrl = !string.IsNullOrEmpty(foundExeUrl) ? foundExeUrl : GitHubFallbackExeUrl;
                    otaDownloadSetupUrl = !string.IsNullOrEmpty(foundSetupUrl) ? foundSetupUrl : GitHubFallbackSetupUrl;
                    otaUpdateAvailable = true;
                    pendingRebuildMenuFromBg = true;

                    if (manualTrigger || !wasAlreadyNotified)
                    {
                        pendingUiSpeechFromBg = L(
                            "Rilis baru v" + cleanRemoteVer + " tersedia di GitHub! Klik tombol OTA buat update~ ♥",
                            "New release v" + cleanRemoteVer + " on GitHub! Click OTA button to update~ ♥",
                            "新バージョン v" + cleanRemoteVer + " が公開中！OTAボタンで更新できるよ~ ♥",
                            "새 버전 v" + cleanRemoteVer + " 출시! OTA 버튼으로 자동 업데이트하세요~ ♥");
                    }
                }
                else
                {
                    otaUpdateAvailable = false;
                    if (manualTrigger)
                    {
                        pendingUiSpeechFromBg = L(
                            "MochiNotch v" + AppVersionString + " sudah versi paling baru! (^ω^) ♥",
                            "MochiNotch v" + AppVersionString + " is already the latest version! (^ω^) ♥",
                            "MochiNotch v" + AppVersionString + " は最新バージョンだよ！ (^ω^) ♥",
                            "MochiNotch v" + AppVersionString + " 이미 최신 버전이에요! (^ω^) ♥");
                    }
                }
            }
            catch
            {
                if (manualTrigger)
                {
                    pendingUiSpeechFromBg = L(
                        "Gagal cek GitHub (periksa koneksi internet yaa)~",
                        "Could not reach GitHub (check your internet connection)~",
                        "GitHubに接続できなかったよ (通信を確認してね)~",
                        "GitHub에 연결할 수 없어요 (인터넷 연결을 확인하세요)~");
                }
            }
            finally
            {
                otaIsChecking = false;
            }
        }

        private static string NormalizeVersionString(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "0.0.0";
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            return s.Trim();
        }

        private static bool IsRemoteVersionNewer(string remoteVer, string localVer)
        {
            try
            {
                Version rv = new Version(NormalizeVersionString(remoteVer));
                Version lv = new Version(NormalizeVersionString(localVer));
                return rv.CompareTo(lv) > 0;
            }
            catch
            {
                return false;
            }
        }

        private void StartOtaDownloadAndApply()
        {
            if (otaIsDownloading) return;
            otaIsDownloading = true;
            otaDownloadPercent = 0;

            string targetVer = string.IsNullOrEmpty(otaLatestVersion) ? "latest" : otaLatestVersion;
            SetSpeech(L(
                "Mengunduh update OTA v" + targetVer + " dari GitHub... ♥",
                "Downloading OTA update v" + targetVer + " from GitHub... ♥",
                "GitHubから v" + targetVer + " をダウンロード中... ♥",
                "GitHub에서 v" + targetVer + " OTA 다운로드 중... ♥"));

            Thread dlThread = new Thread(() =>
            {
                string tempExe = Path.Combine(Path.GetTempPath(), "MochiNotch_ota_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                try
                {
                    EnableTls12();
                    string url = !string.IsNullOrEmpty(otaDownloadExeUrl) ? otaDownloadExeUrl : GitHubFallbackExeUrl;
                    DownloadFileWithProgress(url, tempExe);

                    // Validate PE header ("MZ") and minimum size
                    FileInfo fi = new FileInfo(tempExe);
                    if (!fi.Exists || fi.Length < 32768)
                        throw new InvalidDataException("Downloaded binary too small.");

                    byte[] hdr = new byte[2];
                    using (FileStream checkFs = new FileStream(tempExe, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (checkFs.Read(hdr, 0, 2) != 2 || hdr[0] != 0x4D || hdr[1] != 0x5A)
                            throw new InvalidDataException("Invalid Windows executable header.");
                    }

                    // Update Programs and Features DisplayVersion if installed
                    const string uninstKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MochiNotch";
                    string curExe = Path.GetFullPath(Application.ExecutablePath);
                    string curDir = Path.GetDirectoryName(curExe) ?? "";
                    try
                    {
                        using (RegistryKey uk = Registry.CurrentUser.OpenSubKey(uninstKeyPath, true))
                        {
                            if (uk != null && !string.IsNullOrEmpty(otaLatestVersion))
                            {
                                uk.SetValue("DisplayVersion", otaLatestVersion, RegistryValueKind.String);
                            }
                        }
                    }
                    catch
                    {
                    }

                    // Best-effort update Uninstall.exe in install folder if present
                    string localUninstaller = Path.Combine(curDir, "Uninstall.exe");
                    if (File.Exists(localUninstaller) && !string.IsNullOrEmpty(otaDownloadSetupUrl))
                    {
                        try
                        {
                            string tmpSetup = tempExe + ".setup.exe";
                            DownloadFileSimple(otaDownloadSetupUrl, tmpSetup);
                            if (File.Exists(tmpSetup) && new FileInfo(tmpSetup).Length > 40000)
                            {
                                File.Copy(tmpSetup, localUninstaller, true);
                            }
                            try { File.Delete(tmpSetup); } catch { }
                        }
                        catch
                        {
                        }
                    }

                    SaveUserSettings();

                    // Seamless NTFS live self-swap & relaunch!
                    bool swappedInPlace = false;
                    string oldBackup = curExe + ".old";
                    try
                    {
                        if (File.Exists(oldBackup)) File.Delete(oldBackup);
                        File.Move(curExe, oldBackup);
                        File.Copy(tempExe, curExe, true);
                        try { File.Delete(tempExe); } catch { }
                        swappedInPlace = true;
                    }
                    catch
                    {
                        swappedInPlace = false;
                    }

                    if (swappedInPlace)
                    {
                        Process.Start(new ProcessStartInfo(curExe, "--ota-relaunch")
                        {
                            WorkingDirectory = curDir,
                            UseShellExecute = true
                        });
                    }
                    else
                    {
                        // Fallback delayed copy helper via hidden cmd.exe
                        string cmdArgs = "/c ping 127.0.0.1 -n 3 > nul & copy /y \"" + tempExe + "\" \"" + curExe + "\" > nul & del /f /q \"" + tempExe + "\" > nul & start \"\" \"" + curExe + "\" --ota-relaunch";
                        Process.Start(new ProcessStartInfo("cmd.exe", cmdArgs)
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden
                        });
                    }

                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (trayIcon != null) trayIcon.Visible = false;
                            allowFormClose = true; // intentional exit for OTA relaunch: permitted to close
                            Application.Exit();
                        }));
                    }
                    catch
                    {
                        Environment.Exit(0);
                    }
                }
                catch
                {
                    try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
                    otaIsDownloading = false;
                    pendingUiSpeechFromBg = L(
                        "Gagal mengunduh update OTA, coba lagi sebentar yaa~",
                        "OTA download failed, please try again in a moment~",
                        "OTAダウンロードに失敗したよ、もう一度試してね~",
                        "OTA 다운로드에 실패했어요. 잠시 후 다시 시도해 주세요~");
                }
            });
            dlThread.IsBackground = true;
            dlThread.Start();
        }

        private void DownloadFileWithProgress(string url, string destPath)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "MochiNotch-Windows-OTA/" + AppVersionString;
            req.AllowAutoRedirect = true;
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream netStream = resp.GetResponseStream())
            using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long total = resp.ContentLength;
                byte[] buf = new byte[8192];
                long readSoFar = 0;
                int n;
                while ((n = netStream.Read(buf, 0, buf.Length)) > 0)
                {
                    fs.Write(buf, 0, n);
                    readSoFar += n;
                    if (total > 0)
                    {
                        otaDownloadPercent = Math.Max(1, Math.Min(99, (int)((readSoFar * 100L) / total)));
                    }
                }
                otaDownloadPercent = 100;
            }
        }

        private static void DownloadFileSimple(string url, string destPath)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "MochiNotch-Windows-OTA/" + AppVersionString;
            req.AllowAutoRedirect = true;
            req.Timeout = 20000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream netStream = resp.GetResponseStream())
            using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                netStream.CopyTo(fs);
            }
        }

        protected override void Dispose(bool disposing)
        {
            scannerStopping = true;
            if (disposing)
            {
                SaveUserSettings();
                if (frameTimer != null) frameTimer.Dispose();
                if (trayIcon != null)
                {
                    trayIcon.Visible = false;
                    trayIcon.Dispose();
                }
                if (contextMenu != null) contextMenu.Dispose();
                if (fontPetName != null) fontPetName.Dispose();
                if (fontPetLevel != null) fontPetLevel.Dispose();
                if (fontSpeech != null) fontSpeech.Dispose();
                if (fontTabBar != null) fontTabBar.Dispose();
                ClearFontCache(); // v1.12.14: frees shared cached Fonts (the 4 fields above are in the cache too)
                ReleaseLayeredCache(); // v1.12.14: frees cached memDC + DIBSection
                if (surfaceBmp != null) surfaceBmp.Dispose();
                for (int i = 0; i < droppedFiles.Count; i++)
                    droppedFiles[i].Dispose();
                droppedFiles.Clear();
                ClearIncomingDropPreview();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool isOtaRelaunch = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--ota-relaunch", StringComparison.OrdinalIgnoreCase))
                        isOtaRelaunch = true;
                }
            }

            // Clean up any leftover .old backup binary from a previous in-place OTA update
            try
            {
                string oldFile = Application.ExecutablePath + ".old";
                if (File.Exists(oldFile))
                    File.Delete(oldFile);
            }
            catch
            {
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\MochiNotchCuteWindowsWidget", out createdNew))
            {
                bool acquired = createdNew;
                if (!acquired && isOtaRelaunch)
                {
                    try
                    {
                        acquired = mutex.WaitOne(5000);
                    }
                    catch (AbandonedMutexException)
                    {
                        acquired = true;
                    }
                }

                if (!acquired)
                {
                    return;
                }

                NativeMethods.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MochiNotchForm(isOtaRelaunch));
            }
        }
    }
}
