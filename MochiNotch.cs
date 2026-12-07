using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

[assembly: AssemblyTitle("MochiNotch - Cute Windows Notch")]
[assembly: AssemblyDescription("Cute Dynamic Island, Kawaii Pet & File Shelf Widget for Windows")]
[assembly: AssemblyProduct("MochiNotch")]
[assembly: AssemblyVersion("1.3.1.0")]

namespace MochiNotch
{
    internal static class NativeMethods
    {
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int GWL_EXSTYLE = -20;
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
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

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

    public sealed class MochiNotchForm : Form
    {
        // UI Scale
        private readonly float S;
        private readonly int canvasW;
        private readonly int canvasH;
        private Bitmap surfaceBmp;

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
        private float curW, curH;
        private float velW, velH;
        private float expandBlend = 0f;
        private bool isSurfaceCleared = false;

        // Browser Tab Auto-Hide state
        // Modes: 0 = Auto (Touch or >=5 tabs), 1 = >=3 tabs, 2 = >=5 tabs, 3 = >=8 tabs, 4 = Touch Notch Only, -1 = Off
        private volatile int browserHideMode = 0;
        private volatile bool detectedBrowserAutoHide = false;
        private volatile int detectedBrowserTabCount = 0;
        private volatile int monTopScreen = 0;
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
            "chrome", "msedge", "brave", "firefox", "opera", "vivaldi", "arc", "zen",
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

        // Tabs: 0 = Musik & Mood, 1 = Drop File Sementara, 2 = Fokus Timer, 3 = Sistem PC
        private int activeTab = 0;

        // Temporary File Drop Shelf ("Kantong File Sementara")
        private readonly List<DroppedFileItem> droppedFiles = new List<DroppedFileItem>();
        private int shelfScrollRow = 0;
        private bool isDragOverShelf = false;
        private bool isPerformingFileDragOut = false;
        private bool isShowingFileDialog = false;
        private string pendingDragZoneId = null;
        private Point pendingDragStartPt = Point.Empty;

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

        // Music Visualizer toggle
        private bool musicDancing = true;
        private float vinylAngle = 0f;

        // Pomodoro Timer
        private bool pomoRunning = false;
        private int pomoTotalSec = 25 * 60;
        private int pomoRemainSec = 25 * 60;
        private string pomoLabel = "Fokus";
        private DateTime lastPomoTick = DateTime.UtcNow;

        // System Stats
        private float cpuPercent = 12f;
        private float ramPercent = 45f;
        private float ramUsedGb = 7.2f;
        private float ramTotalGb = 16.0f;
        private int batteryPercent = 100;
        private bool batteryCharging = true;
        private bool hasBattery = false;
        private ulong prevIdle = 0, prevKernel = 0, prevUser = 0;
        private DateTime lastStatsSample = DateTime.MinValue;

        // Hit testing inside expanded/compact UI
        private readonly List<HitZone> hitZones = new List<HitZone>();
        private string hoveredZoneId = null;
        private PointF localMouse = PointF.Empty;

        // Timers & Tray
        private readonly System.Windows.Forms.Timer frameTimer;
        private readonly NotifyIcon trayIcon;
        private readonly ContextMenuStrip contextMenu;
        private Icon appIcon;

        private readonly string[] cuteQuotes = new string[]
        {
            "Semangat kerjanya hari ini yaa! (^ω^) ♥",
            "Jangan lupa minum air putih dulu~ ♪",
            "Istirahatin mata sebentar yuk! (^o^)",
            "Kamu hebat banget hari ini! ♥",
            "Elus kepala aku kalau lagi pusing~ (>ω<)",
            "Tarik napas pelan... hembuskan~ ♪",
            "Mau cemilan stroberi atau mochi? ♥",
            "Pelan-pelan aja, pasti beres kok! ♫"
        };

        public MochiNotchForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                S = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            canvasW = PxI(508);
            canvasH = PxI(264);
            surfaceBmp = new Bitmap(canvasW, canvasH, PixelFormat.Format32bppArgb);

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
            curH = Px(38);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            AllowDrop = true;
            StartPosition = FormStartPosition.Manual;
            Text = "MochiNotch";

            LoadCustomIcon();
            PositionOnScreen();

            contextMenu = BuildContextMenu();

            trayIcon = new NotifyIcon();
            trayIcon.Icon = appIcon ?? SystemIcons.Application;
            trayIcon.Text = "MochiNotch - Notch Lucu Windows";
            trayIcon.Visible = true;
            trayIcon.ContextMenuStrip = contextMenu;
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
            UpdateTimeGreeting();
            StartBrowserTabScanner();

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
            monTopScreen = bounds.Top;
            notchScreenCenterX = targetLeft + canvasW / 2;
            notchCompactLeft = notchScreenCenterX - PxI(124);
            notchCompactRight = notchScreenCenterX + PxI(124);
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem itemToggle = new ToolStripMenuItem("♥ Buka / Kecilkan Notch");
            itemToggle.Click += (s, e) =>
            {
                isHiddenToTray = false;
                Show();
                isExpanded = !isExpanded;
                TriggerPetBounce(0.28f);
            };
            menu.Items.Add(itemToggle);

            ToolStripMenuItem itemPin = new ToolStripMenuItem("• Selalu Buka (Pin)");
            itemPin.Click += (s, e) =>
            {
                isPinned = !isPinned;
                itemPin.Checked = isPinned;
                if (isPinned) isExpanded = true;
            };
            menu.Items.Add(itemPin);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem petMenu = new ToolStripMenuItem("♥ Ganti Karakter Lucu");
            string[] petLabels = { "Kucing Mochi (^ω^)", "Kelinci Sakura (•ω•)", "Beruang Boba (ᵔᴥᵔ)", "Kodok Matcha (^o^)" };
            for (int i = 0; i < petLabels.Length; i++)
            {
                int idx = i;
                ToolStripMenuItem sub = new ToolStripMenuItem(petLabels[i]);
                sub.Click += (s, e) => SwitchMascot(idx);
                petMenu.DropDownItems.Add(sub);
            }
            menu.Items.Add(petMenu);

            ToolStripMenuItem themeMenu = new ToolStripMenuItem("♪ Ganti Tema Warna");
            for (int i = 0; i < themes.Length; i++)
            {
                int idx = i;
                ToolStripMenuItem sub = new ToolStripMenuItem(themes[i].Name);
                sub.Click += (s, e) => { themeIndex = idx; SpawnSparkles(6); };
                themeMenu.DropDownItems.Add(sub);
            }
            menu.Items.Add(themeMenu);

            ToolStripMenuItem browserMenu = new ToolStripMenuItem("• Auto-Hide Saat Banyak Tab (Semua Aplikasi)");
            string[] modeNames =
            {
                "Otomatis (Tab Menyentuh Notch / >= 5 Tab)",
                "Sensitif (Mulai >= 3 Tab)",
                "Sedang (Mulai >= 5 Tab)",
                "Banyak (Mulai >= 8 Tab)",
                "Hanya Saat Tab Menyentuh Area Notch",
                "Matikan Auto-Hide Tab"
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
                    foreach (ToolStripMenuItem it in modeItems) it.Checked = false;
                    mItem.Checked = true;
                };
                modeItems.Add(mItem);
                browserMenu.DropDownItems.Add(mItem);
            }
            menu.Items.Add(browserMenu);

            ToolStripMenuItem posMenu = new ToolStripMenuItem("• Posisi & Layar");
            ToolStripMenuItem resetPos = new ToolStripMenuItem("Reset ke Tengah Atas");
            resetPos.Click += (s, e) => { horizontalOffset = 0; PositionOnScreen(); };
            posMenu.DropDownItems.Add(resetPos);

            ToolStripMenuItem nextMon = new ToolStripMenuItem("Pindah ke Monitor Berikutnya");
            nextMon.Click += (s, e) =>
            {
                screenIndex = (screenIndex + 1) % Screen.AllScreens.Length;
                PositionOnScreen();
            };
            posMenu.DropDownItems.Add(nextMon);
            menu.Items.Add(posMenu);

            ToolStripMenuItem hideItem = new ToolStripMenuItem("• Sembunyikan ke Tray (Klik Icon Tray utk Muncul)");
            hideItem.Click += (s, e) =>
            {
                isHiddenToTray = !isHiddenToTray;
                if (isHiddenToTray) Hide(); else Show();
            };
            menu.Items.Add(hideItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("× Keluar (Exit)");
            exitItem.Click += (s, e) =>
            {
                trayIcon.Visible = false;
                Application.Exit();
            };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void UpdateTimeGreeting()
        {
            int hr = DateTime.Now.Hour;
            if (hr >= 23 || hr < 4)
                speechText = "Udah larut malam nih, jangan begadang terus yaa~ ♪";
            else if (hr < 11)
                speechText = "Selamat pagi! Semangat mulai harinya yaa~ (^ω^) ♥";
            else if (hr < 15)
                speechText = "Selamat siang! Jangan lupa makan siang & minum~ ♥";
            else if (hr < 19)
                speechText = "Sore yang manis! Tetap semangat yaa~ (^o^) ♪";
            else
                speechText = "Selamat malam! Santai sejenak sambil denger musik yuk~ ♫";
        }

        private void SwitchMascot(int newIndex)
        {
            mascotIndex = ((newIndex % 4) + 4) % 4;
            TriggerPetBounce(0.38f);
            happyTimer = 1.4f;
            SpawnHearts(6);
            string[] hellos =
            {
                "Meow~ Aku Mochi siap nemenin kamu! (^ω^) ♥",
                "Pyon~ Kelinci Sakura hadir membawa hoki! ♥",
                "Rawr lembut~ Boba Bear siap jagain layar! (^o^)",
                "Kero kero~ Matcha Frog bikin adem hatimu! ♪"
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
                SetSpeech("Yeay!! Level sayang naik jadi Lv." + affectionLevel + "! Sayang kamu! ♥♥");
                SpawnHearts(12);
            }
            else
            {
                string[] purrs =
                {
                    "Hehe geli tau dielus-elus~ (>ω<) ♥",
                    "Nyaa~ tangan kamu hangat banget! ♥",
                    "Senangnya diperhatiin~ semangat terus ya! (^ω^)",
                    "Elus lagi dong hehe~ (^o^) ♥"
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
            SetSpeech(foodType == 0
                ? "Nyam nyam! Stroberinya manis segar banget~ ♥"
                : "Mochi dango kenyal kesukaanku! Makasih yaa~ (>ω<) ♥");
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
            if (isExpanded && !isPinned && !isPerformingFileDragOut && !isShowingFileDialog)
            {
                isExpanded = false;
            }
        }

        protected override void OnDragEnter(DragEventArgs drgevent)
        {
            base.OnDragEnter(drgevent);
            if (drgevent.Data != null && drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                drgevent.Effect = DragDropEffects.Copy;
                if (!isPerformingFileDragOut)
                {
                    isDragOverShelf = true;
                    isBrowserPeekAwake = true;
                    isExpanded = true;
                    activeTab = 1;
                    TriggerPetBounce(0.28f);
                    SetSpeech("Sini lepas filenya, aku simpenin sementara~ (^ω^) ♥");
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
            if (drgevent.Data != null && drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                drgevent.Effect = DragDropEffects.Copy;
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
        }

        protected override void OnDragDrop(DragEventArgs drgevent)
        {
            base.OnDragDrop(drgevent);
            isDragOverShelf = false;
            if (isPerformingFileDragOut) return;

            if (drgevent.Data != null && drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] paths = drgevent.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length > 0)
                {
                    int added = AddDroppedFiles(paths);
                    isExpanded = true;
                    activeTab = 1;
                    happyTimer = 1.6f;
                    TriggerPetBounce(0.38f);
                    SpawnHearts(7);
                    SetSpeech(added > 0
                        ? "Asyik! " + droppedFiles.Count + " file tersimpan di kantong sementara~ ♥"
                        : "File ini sudah ada di kantong sementara yaa~ ♪");
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (isExpanded && activeTab == 1 && droppedFiles.Count > 4)
            {
                int totalRows = (droppedFiles.Count + 1) / 2;
                int maxRow = Math.Max(0, totalRows - 2);
                shelfScrollRow += (e.Delta > 0) ? -1 : 1;
                if (shelfScrollRow < 0) shelfScrollRow = 0;
                if (shelfScrollRow > maxRow) shelfScrollRow = maxRow;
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

            // Handle expanded hit zones
            if (hoveredZoneId != null)
            {
                if (hoveredZoneId == "shelf_drag_all" || hoveredZoneId.StartsWith("shelf_item_"))
                {
                    pendingDragZoneId = hoveredZoneId;
                    pendingDragStartPt = e.Location;
                    return;
                }
                HandleZoneClick(hoveredZoneId);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            isDraggingNotch = false;

            if (pendingDragZoneId != null && e.Button == MouseButtons.Left)
            {
                string clickId = pendingDragZoneId;
                pendingDragZoneId = null;
                if (clickId == "shelf_drag_all")
                {
                    SetSpeech("Tahan & tarik tombol 'Tarik Semua' ke aplikasi tujuan yaa~ ♥");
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
                    SetSpeech(cuteQuotes[rng.Next(cuteQuotes.Length)]);
                    TriggerPetBounce(0.20f);
                    break;
                case "btn_pet_switch":
                    SwitchMascot(mascotIndex + 1);
                    break;
                case "btn_theme":
                    themeIndex = (themeIndex + 1) % themes.Length;
                    SetSpeech("Ganti baju tema " + themes[themeIndex].Name + "~ ♥");
                    SpawnSparkles(7);
                    break;
                case "btn_pin":
                    isPinned = !isPinned;
                    SetSpeech(isPinned ? "Notch dikunci tetap terbuka yaa~ ♥" : "Pin dilepas, klik luar buat nutup~ ♪");
                    break;
                case "btn_close":
                    isPinned = false;
                    isExpanded = false;
                    break;
                case "tab_0":
                    activeTab = 0;
                    break;
                case "tab_1":
                    activeTab = 1;
                    break;
                case "tab_2":
                    activeTab = 2;
                    break;
                case "tab_3":
                    activeTab = 3;
                    SampleSystemStats();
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
                    NativeMethods.TapKey(NativeMethods.VK_MEDIA_PREV_TRACK, Handle);
                    SetSpeech("Putar lagu sebelumnya~ ♪");
                    break;
                case "media_play":
                    NativeMethods.TapKey(NativeMethods.VK_MEDIA_PLAY_PAUSE, Handle);
                    musicDancing = true;
                    TriggerPetBounce(0.25f);
                    SetSpeech("Asyik! Musik jalan terus~ ♫");
                    break;
                case "media_next":
                    NativeMethods.TapKey(NativeMethods.VK_MEDIA_NEXT_TRACK, Handle);
                    SetSpeech("Lanjut lagu berikutnya~ ♪");
                    break;
                case "vol_down":
                    NativeMethods.TapKey(NativeMethods.VK_VOLUME_DOWN, Handle);
                    TriggerPetBounce(0.14f);
                    SetSpeech("Volume dikecilkan~ ♪ (-)");
                    break;
                case "vol_up":
                    NativeMethods.TapKey(NativeMethods.VK_VOLUME_UP, Handle);
                    TriggerPetBounce(0.14f);
                    SetSpeech("Volume dibesarkan~ ♫ (+)");
                    break;
                case "vinyl":
                    musicDancing = !musicDancing;
                    SetSpeech(musicDancing ? "Equalizer ikut joget lagi~ ♫" : "Mode tenang diaktifkan~ ♪");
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
                        ? "Ayo fokus bareng! Aku temenin sampai selesai~ ♥"
                        : "Timer dijeda dulu yaa~ ♪");
                    break;
                case "pomo_reset":
                    pomoRunning = false;
                    pomoRemainSec = pomoTotalSec;
                    SetSpeech("Timer di-reset! Siap mulai kapan aja~ ♥");
                    break;
                case "pomo_25":
                    pomoRunning = false;
                    pomoTotalSec = 25 * 60;
                    pomoRemainSec = pomoTotalSec;
                    pomoLabel = "Fokus";
                    break;
                case "pomo_5":
                    pomoRunning = false;
                    pomoTotalSec = 5 * 60;
                    pomoRemainSec = pomoTotalSec;
                    pomoLabel = "Rehat";
                    break;
                case "pomo_15":
                    pomoRunning = false;
                    pomoTotalSec = 15 * 60;
                    pomoRemainSec = pomoTotalSec;
                    pomoLabel = "Santai";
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

                string sizeText = "Folder";
                Bitmap iconBmp = null;

                if (isFile)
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
                ? "Sisa " + droppedFiles.Count + " file di kantong sementara~ ♪"
                : "Kantong file sementara sudah bersih~ ♥");
        }

        private void ClearShelfFiles()
        {
            for (int i = 0; i < droppedFiles.Count; i++)
                droppedFiles[i].Dispose();
            droppedFiles.Clear();
            shelfScrollRow = 0;
            TriggerPetBounce(0.20f);
            SetSpeech("Kantong file sementara sudah dikosongkan~ ♪");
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
                    dlg.Title = "Pilih File untuk Disimpan Sementara di MochiNotch";
                    dlg.Multiselect = true;
                    if (dlg.ShowDialog(this) == DialogResult.OK && dlg.FileNames != null && dlg.FileNames.Length > 0)
                    {
                        AddDroppedFiles(dlg.FileNames);
                        happyTimer = 1.4f;
                        TriggerPetBounce(0.32f);
                        SpawnHearts(6);
                        SetSpeech("Asyik! " + droppedFiles.Count + " file siap ditarik kapan aja~ ♥");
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
                    SetSpeech(col.Count + " file disalin! Tinggal Ctrl+V di folder/chat~ ♥");
                }
                catch
                {
                    SetSpeech("Gagal menyalin ke clipboard, coba tarik langsung yaa~");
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
                SetSpeech("File aslinya sudah dipindah atau tidak ditemukan~");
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
                    SetSpeech("Membuka lokasi file di Explorer~ ♪");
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

            // Check cursor proximity & Mini-Peek Strip wake when browser has many tabs
            Point screenMouse = Cursor.Position;
            Point clientMouse = PointToClient(screenMouse);
            bool insideBounds = IsPointInsideNotch(clientMouse.X, clientMouse.Y);

            bool browserWantsMiniPeek = (browserHideMode >= 0) && detectedBrowserAutoHide && !isExpanded && !isPinned;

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
                    SetSpeech("Cilukba! Area tab sudah lega, aku muncul lagi~ (^ω^) ♥");
                }
                else if (isBrowserPeekAwake && browserWantsMiniPeek)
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
            else if (isHovering)
            {
                targetW = Px(316);
                targetH = Px(48);
            }
            else
            {
                targetW = (pomoRunning || droppedFiles.Count > 0) ? Px(264) : Px(236);
                targetH = Px(38);
            }

            // Smooth critically-damped bouncy spring physics
            float stiffness = isExpanded ? 0.20f : 0.22f;
            float damping = isExpanded ? 0.72f : 0.74f;
            velW = (velW + (targetW - curW) * stiffness) * damping;
            velH = (velH + (targetH - curH) * stiffness) * damping;
            curW += velW;
            curH += velH;

            expandBlend = Math.Max(0f, Math.Min(1f, (curH - Px(56)) / Px(155)));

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

            if (musicDancing)
                vinylAngle = (vinylAngle + dt * 95f) % 360f;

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
                        activeTab = 2;
                        happyTimer = 3.0f;
                        TriggerPetBounce(0.5f);
                        SpawnHearts(14);
                        SetSpeech("Yeay!! Waktu " + pomoLabel + " selesai! Istirahat dulu yaa~ (^ω^) ♥♥");
                        System.Media.SystemSounds.Asterisk.Play();
                    }
                }
            }

            // Sample CPU/RAM/Battery every 2s
            if ((DateTime.UtcNow - lastStatsSample).TotalSeconds >= 2.0)
            {
                SampleSystemStats();
            }

            RenderLayeredNotch(clientMouse, effectiveBrowserHide);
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
            }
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

                    // Cute pastel inner/rim glow border along curved sides & bottom
                    using (Pen rimPen = new Pen(th.BorderGlow, Px(1.4f)))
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

        private void DrawCompactOrHoverContent(Graphics g, NotchTheme th, float cx, float w, float h, Point clientMouse)
        {
            float alphaFactor = Math.Max(0f, Math.Min(1f, 1f - expandBlend * 2.8f));
            if (alphaFactor <= 0.02f) return;

            float left = cx - w * 0.5f;
            float right = cx + w * 0.5f;
            float midY = h * 0.52f;

            // Left: Cute peeking mascot face!
            float petX = left + Px(28);
            float petY = midY + Px(2);
            DrawKawaiiMascot(g, petX, petY, Px(13.5f), clientMouse, alphaFactor);

            // Center-Left: Live Clock
            string timeStr = DateTime.Now.ToString("HH:mm");
            using (Font timeFont = new Font("Segoe UI", 10.2f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alphaFactor)))
            {
                SizeF ts = g.MeasureString(timeStr, timeFont);
                float tx = left + Px(52);
                g.DrawString(timeStr, timeFont, tb, tx, midY - ts.Height * 0.5f);

                if (isHovering && !isExpanded && w > Px(275))
                {
                    // Hover Peek extra cute badge: "Klik aku ♥"
                    string hint = "Klik aku ♥";
                    using (Font hf = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
                    {
                        SizeF hs = g.MeasureString(hint, hf);
                        RectangleF pill = new RectangleF(right - hs.Width - Px(24), midY - Px(11), hs.Width + Px(12), Px(22));
                        using (GraphicsPath pp = BuildRoundRect(pill, Px(11)))
                        using (SolidBrush pb = new SolidBrush(WithAlpha(th.AccentSoft, alphaFactor)))
                        using (SolidBrush hb = new SolidBrush(WithAlpha(th.Accent, alphaFactor)))
                        {
                            g.FillPath(pb, pp);
                            g.DrawString(hint, hf, hb, pill.X + Px(6), pill.Y + (pill.Height - hs.Height) * 0.5f);
                        }
                    }
                }
                else if (pomoRunning)
                {
                    // Pomodoro mini pill on compact notch with cute vector tomato!
                    string pStr = string.Format("{0:00}:{1:00}", pomoRemainSec / 60, pomoRemainSec % 60);
                    using (Font pf = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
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
                    }
                }
                else if (droppedFiles.Count > 0)
                {
                    // Temporary dropped files badge on compact notch!
                    string fStr = droppedFiles.Count + " File";
                    using (Font ff = new Font("Segoe UI", 8.3f, FontStyle.Bold, GraphicsUnit.Point))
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
                    }
                }
                else
                {
                    // Cute animated mini equalizer bars + pastel heart on right
                    float eqRight = right - Px(18);
                    DrawMiniEqualizer(g, eqRight - Px(30), midY, Px(24), Px(14), th.Accent, alphaFactor);

                    float heartPulse = 1f + 0.14f * (float)Math.Sin(animTime * 4.2f);
                    using (Font heartF = new Font("Segoe UI Symbol", 8.5f * heartPulse, FontStyle.Regular, GraphicsUnit.Point))
                    using (SolidBrush hb = new SolidBrush(WithAlpha(th.Accent, alphaFactor)))
                    {
                        g.DrawString("♥", heartF, hb, eqRight - Px(4), midY - Px(8));
                    }
                }
            }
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

            // Top-right mini round action buttons: Pet Switch, Theme, Pin, Close (crisp vector icons!)
            float btnSize = Px(24);
            float btnGap = Px(5);
            string[] topIds = { "btn_close", "btn_pin", "btn_theme", "btn_pet_switch" };
            float curBtnRight = right;
            for (int i = 0; i < topIds.Length; i++)
            {
                RectangleF br = new RectangleF(curBtnRight - btnSize, Px(12), btnSize, btnSize);
                hitZones.Add(new HitZone(topIds[i], br));
                bool activePin = (topIds[i] == "btn_pin" && isPinned);
                DrawTopVectorPill(g, th, br, topIds[i], hoveredZoneId == topIds[i] || activePin, alpha);
                curBtnRight -= (btnSize + btnGap);
            }

            // Pet Title + Affection Level Hearts
            float infoLeft = petBox.Right + Px(10);
            using (Font nameF = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point))
            using (Font lvlF = new Font("Segoe UI", 8.0f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush nb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            using (SolidBrush ab = new SolidBrush(WithAlpha(th.Accent, alpha)))
            {
                g.DrawString(mascotNames[mascotIndex], nameF, nb, infoLeft, Px(12));
                SizeF ns = g.MeasureString(mascotNames[mascotIndex], nameF);
                string lvlStr = "♥ Lv." + affectionLevel;
                g.DrawString(lvlStr, lvlF, ab, infoLeft + ns.Width + Px(4), Px(14));
            }

            // Cute Speech Bubble (clickable for random cute quotes!)
            float bubbleW = Math.Max(Px(100), right - infoLeft);
            RectangleF bubbleRect = new RectangleF(infoLeft, Px(39), bubbleW, Px(37));
            hitZones.Add(new HitZone("speech", bubbleRect));
            using (GraphicsPath bp = BuildRoundRect(bubbleRect, Px(11)))
            using (SolidBrush bb = new SolidBrush(WithAlpha(hoveredZoneId == "speech" ? th.CardHover : th.CardBg, alpha)))
            using (Pen bpen = new Pen(WithAlpha(th.Accent, alpha * 0.30f), Px(1f)))
            using (Font sf = new Font("Segoe UI", 8.3f, FontStyle.Regular, GraphicsUnit.Point))
            using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            {
                g.FillPath(bb, bp);
                g.DrawPath(bpen, bp);
                StringFormat fmt = new StringFormat
                {
                    Alignment = StringAlignment.Near,
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter
                };
                RectangleF textPad = new RectangleF(bubbleRect.X + Px(9), bubbleRect.Y + Px(2), bubbleRect.Width - Px(16), bubbleRect.Height - Px(4));
                g.DrawString(speechText, sf, sb, textPad, fmt);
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

            // --- TAB BAR (4 Cute Tabs: Musik, Drop File, Fokus, Sistem) ---
            float tabY = Px(84);
            float tabH = Px(26);
            string fileTabTitle = droppedFiles.Count > 0 ? ("• File (" + droppedFiles.Count + ")") : "• Drop File";
            string[] tabTitles = { "♪ Musik", fileTabTitle, "♥ Fokus", "• Sistem" };
            float tabGap = Px(5);
            float tabW = (innerW - tabGap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                RectangleF tr = new RectangleF(left + i * (tabW + tabGap), tabY, tabW, tabH);
                string tid = "tab_" + i;
                hitZones.Add(new HitZone(tid, tr));
                bool isSel = (activeTab == i);
                bool isHov = (hoveredZoneId == tid);

                using (GraphicsPath tp = BuildRoundRect(tr, Px(12)))
                using (SolidBrush tb = new SolidBrush(WithAlpha(
                    isSel ? th.Accent : (isHov ? th.CardHover : th.CardBg),
                    isSel ? alpha * 0.92f : alpha)))
                using (Font tf = new Font("Segoe UI", 8.0f, FontStyle.Bold, GraphicsUnit.Point))
                using (SolidBrush txtB = new SolidBrush(WithAlpha(
                    isSel ? Color.FromArgb(24, 16, 28) : th.TextPrimary, alpha)))
                {
                    g.FillPath(tb, tp);
                    StringFormat cfmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(tabTitles[i], tf, txtB, tr, cfmt);
                }
            }

            // --- ACTIVE TAB CONTENT AREA ---
            RectangleF contentRect = new RectangleF(left, Px(117), innerW, Px(99));
            if (activeTab == 0)
                DrawMusicAndSnacksTab(g, th, contentRect, alpha);
            else if (activeTab == 1)
                DrawFileShelfTab(g, th, contentRect, alpha);
            else if (activeTab == 2)
                DrawPomodoroTab(g, th, contentRect, alpha);
            else
                DrawSystemStatsTab(g, th, contentRect, alpha);
        }

        private void DrawFileShelfTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            if (droppedFiles.Count == 0)
            {
                // Cute Dashed Drop Zone Card
                using (GraphicsPath bg = BuildRoundRect(area, Px(14)))
                using (SolidBrush bb = new SolidBrush(WithAlpha(isDragOverShelf ? th.CardHover : th.CardBg, alpha)))
                using (Pen dashPen = new Pen(WithAlpha(th.Accent, alpha * (isDragOverShelf ? 0.95f : 0.45f)), Px(isDragOverShelf ? 1.8f : 1.3f)))
                {
                    dashPen.DashStyle = DashStyle.Dash;
                    g.FillPath(bb, bg);
                    g.DrawPath(dashPen, bg);
                }

                float iconCX = area.X + Px(36);
                float iconCY = area.Y + area.Height * 0.5f;
                DrawFolderVector(g, iconCX, iconCY, Px(15f), th.Accent, alpha);

                using (Font titleF = new Font("Segoe UI", 9.0f, FontStyle.Bold, GraphicsUnit.Point))
                using (Font subF = new Font("Segoe UI", 7.6f, FontStyle.Regular, GraphicsUnit.Point))
                using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    string title = isDragOverShelf
                        ? "Lepaskan File di Sini! (^ω^) ♥"
                        : "Tarik & Lepas File Sementara ke Sini ♥";
                    string sub = "Titip file dari Explorer, lalu tarik keluar ke Browser / Chat";
                    g.DrawString(title, titleF, tb, area.X + Px(64), area.Y + Px(25));
                    g.DrawString(sub, subF, sb, area.X + Px(64), area.Y + Px(49));
                }

                RectangleF addBtn = new RectangleF(area.Right - Px(86), area.Y + (area.Height - Px(28)) * 0.5f, Px(74), Px(28));
                hitZones.Add(new HitZone("shelf_add", addBtn));
                DrawActionButton(g, th, addBtn, "+ Pilih File", hoveredZoneId == "shelf_add", false, alpha, 7.8f);
                return;
            }

            // Populated Shelf Header Toolbar
            float barH = Px(22);
            DrawFolderVector(g, area.X + Px(9), area.Y + barH * 0.5f, Px(5.5f), th.Accent, alpha);
            int totalPages = Math.Max(1, (droppedFiles.Count + 3) / 4);
            int curPage = Math.Min(totalPages, (shelfScrollRow / 2) + 1);
            string countInfo = droppedFiles.Count + " File Tersimpan";
            if (droppedFiles.Count > 4)
                countInfo += string.Format(" (Baris {0}/{1})", shelfScrollRow + 1, Math.Max(1, (droppedFiles.Count + 1) / 2 - 1));

            using (Font cf = new Font("Segoe UI", 8.0f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush cb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            {
                g.DrawString(countInfo, cf, cb, area.X + Px(19), area.Y + Px(3));
            }

            // Toolbar action buttons on top-right: [Tarik Semua] [Salin] [+] [Hapus] (plus scroll arrows if >4 files)
            float curRight = area.Right;
            float bGap = Px(4);

            RectangleF clearR = new RectangleF(curRight - Px(46), area.Y, Px(46), barH);
            hitZones.Add(new HitZone("shelf_clear", clearR));
            DrawActionButton(g, th, clearR, "Hapus", hoveredZoneId == "shelf_clear", false, alpha, 7.4f);
            curRight = clearR.X - bGap;

            RectangleF addR = new RectangleF(curRight - Px(24), area.Y, Px(24), barH);
            hitZones.Add(new HitZone("shelf_add", addR));
            DrawActionButton(g, th, addR, "+", hoveredZoneId == "shelf_add", false, alpha, 8.5f);
            curRight = addR.X - bGap;

            RectangleF copyR = new RectangleF(curRight - Px(44), area.Y, Px(44), barH);
            hitZones.Add(new HitZone("shelf_copy", copyR));
            DrawActionButton(g, th, copyR, "Salin", hoveredZoneId == "shelf_copy", false, alpha, 7.4f);
            curRight = copyR.X - bGap;

            RectangleF dragAllR = new RectangleF(curRight - Px(78), area.Y, Px(78), barH);
            hitZones.Add(new HitZone("shelf_drag_all", dragAllR));
            DrawActionButton(g, th, dragAllR, "Tarik Semua", hoveredZoneId == "shelf_drag_all", true, alpha, 7.5f);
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
                using (Font nf = new Font("Segoe UI", 7.6f, FontStyle.Bold, GraphicsUnit.Point))
                using (Font sf = new Font("Segoe UI", 6.7f, FontStyle.Regular, GraphicsUnit.Point))
                using (SolidBrush nb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
                using (SolidBrush sb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
                {
                    StringFormat elFmt = new StringFormat
                    {
                        Alignment = StringAlignment.Near,
                        LineAlignment = StringAlignment.Near,
                        Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap
                    };
                    g.DrawString(item.DisplayName, nf, nb, new RectangleF(txtX, cardR.Y + Px(3.5f), txtW, Px(15)), elFmt);
                    g.DrawString(item.SizeText + " • Tarik keluar", sf, sb, new RectangleF(txtX, cardR.Y + Px(17.5f), txtW, Px(13)), elFmt);
                }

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

            // Date/Clock + Equalizer inside music card top-right
            string dayDate = DateTime.Now.ToString("HH:mm • dd MMM");
            using (Font df = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            {
                g.DrawString(dayDate, df, tb, musicCard.X + Px(54), musicCard.Y + Px(10));
            }
            DrawMiniEqualizer(g, musicCard.X + Px(56), musicCard.Y + Px(37), musicCard.Width - Px(70), Px(15), th.Accent, alpha);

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
            using (Font cf = new Font("Segoe UI", 8.0f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextSecondary, alpha)))
            {
                g.DrawString("Kasih Sayang ♥ " + affectionPoints + "%", cf, tb, careCard.X + Px(10), careCard.Y + Px(8));
            }
            RectangleF barBg = new RectangleF(careCard.X + Px(10), careCard.Y + Px(26), careCard.Width - Px(20), Px(7));
            DrawCuteProgressBar(g, th, barBg, affectionPoints / 100f, alpha);

            // Two cute snack buttons with colorful vector Strawberry & Dango Mochi icons!
            float sBtnY = careCard.Y + Px(40);
            float sBtnH = Px(21);
            RectangleF berryBtn = new RectangleF(careCard.X + Px(9), sBtnY, careCard.Width - Px(18), sBtnH);
            RectangleF mochiBtn = new RectangleF(careCard.X + Px(9), sBtnY + sBtnH + Px(5), careCard.Width - Px(18), sBtnH);
            hitZones.Add(new HitZone("snack_berry", berryBtn));
            hitZones.Add(new HitZone("snack_mochi", mochiBtn));
            DrawSnackButton(g, th, berryBtn, "Kasih Stroberi", 0, hoveredZoneId == "snack_berry", alpha);
            DrawSnackButton(g, th, mochiBtn, "Kasih Mochi", 1, hoveredZoneId == "snack_mochi", alpha);
        }

        private void DrawPomodoroTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            using (GraphicsPath bg = BuildRoundRect(area, Px(14)))
            using (SolidBrush bb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(bb, bg);
            }

            string clock = string.Format("{0:00}:{1:00}", pomoRemainSec / 60, pomoRemainSec % 60);
            using (Font bigF = new Font("Segoe UI", 20f, FontStyle.Bold, GraphicsUnit.Point))
            using (Font subF = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush tb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            using (SolidBrush ab = new SolidBrush(WithAlpha(th.Accent, alpha)))
            {
                g.DrawString(clock, bigF, tb, area.X + Px(14), area.Y + Px(10));
                DrawTomatoVector(g, area.X + Px(22), area.Y + Px(55), Px(4.8f), alpha);
                string status = (pomoRunning ? "Sedang " : "Siap ") + pomoLabel + " ♥";
                g.DrawString(status, subF, ab, area.X + Px(30), area.Y + Px(48));
            }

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

            DrawActionButton(g, th, startRect, pomoRunning ? "||  Jeda" : "►  Mulai Fokus", true, true, alpha, 8.5f);
            DrawActionButton(g, th, resetRect, "Reset", hoveredZoneId == "pomo_reset", false, alpha, 8.2f);

            string[] pIds = { "pomo_25", "pomo_5", "pomo_15" };
            string[] pTxt = { "25m Fokus", "5m Rehat", "15m Santai" };
            float thirdW = (ctrlW - Px(12)) / 3f;
            for (int i = 0; i < 3; i++)
            {
                RectangleF pr = new RectangleF(ctrlLeft + i * (thirdW + Px(6)), area.Y + Px(52), thirdW, Px(26));
                hitZones.Add(new HitZone(pIds[i], pr));
                DrawActionButton(g, th, pr, pTxt[i], hoveredZoneId == pIds[i], false, alpha, 7.8f);
            }
        }

        private void DrawSystemStatsTab(Graphics g, NotchTheme th, RectangleF area, float alpha)
        {
            using (GraphicsPath bg = BuildRoundRect(area, Px(14)))
            using (SolidBrush bb = new SolidBrush(WithAlpha(th.CardBg, alpha)))
            {
                g.FillPath(bb, bg);
            }

            float rowX = area.X + Px(14);
            float rowW = area.Width - Px(28);

            // Row 1: CPU
            DrawStatRow(g, th, rowX, area.Y + Px(11), rowW,
                "• Prosesor (CPU)", string.Format("{0:0}%", cpuPercent), cpuPercent / 100f, alpha);

            // Row 2: RAM
            DrawStatRow(g, th, rowX, area.Y + Px(39), rowW,
                "• Memori (RAM)", string.Format("{0:0.0}/{1:0} GB ({2:0}%)", ramUsedGb, ramTotalGb, ramPercent), ramPercent / 100f, alpha);

            // Row 3: Battery / Power
            string batLabel = hasBattery
                ? (batteryCharging ? "• Baterai (Mengisi Daya)" : "• Baterai Laptop")
                : "• Daya Listrik PC";
            string batVal = hasBattery ? (batteryPercent + "%") : "AC Aktif ♥";
            DrawStatRow(g, th, rowX, area.Y + Px(67), rowW,
                batLabel, batVal, batteryPercent / 100f, alpha);
        }

        private void DrawStatRow(Graphics g, NotchTheme th, float x, float y, float w, string label, string val, float ratio, float alpha)
        {
            using (Font lf = new Font("Segoe UI", 8.0f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush lb = new SolidBrush(WithAlpha(th.TextPrimary, alpha)))
            using (SolidBrush vb = new SolidBrush(WithAlpha(th.Accent, alpha)))
            {
                g.DrawString(label, lf, lb, x, y);
                SizeF vs = g.MeasureString(val, lf);
                g.DrawString(val, lf, vb, x + w - vs.Width, y);
            }
            DrawCuteProgressBar(g, th, new RectangleF(x, y + Px(16), w, Px(6.5f)), ratio, alpha);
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

            if (id == "btn_close")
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
                    PointF[] tri =
                    {
                        new PointF(cx - Px(3.4f), cy - Px(5.0f)),
                        new PointF(cx - Px(3.4f), cy + Px(5.0f)),
                        new PointF(cx + Px(5.2f), cy)
                    };
                    g.FillPolygon(fb, tri);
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
            using (Font f = new Font("Segoe UI", 8.0f, FontStyle.Bold, GraphicsUnit.Point))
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
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
                g.DrawString(text, f, tb, textR, sf);
            }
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
            using (Font f = new Font("Segoe UI", ptSize, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush tb = new SolidBrush(WithAlpha(fg, alpha)))
            {
                g.FillPath(b, p);
                if (!primaryAccent) g.DrawPath(border, p);
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(text, f, tb, r, sf);
            }
        }

        private void DrawMiniEqualizer(Graphics g, float x, float midY, float w, float maxH, Color color, float alpha)
        {
            int bars = 5;
            float barW = Px(3.2f);
            float gap = (w - bars * barW) / Math.Max(1, bars - 1);
            using (SolidBrush b = new SolidBrush(WithAlpha(color, alpha)))
            {
                for (int i = 0; i < bars; i++)
                {
                    float wave = musicDancing
                        ? 0.30f + 0.70f * Math.Abs((float)Math.Sin(animTime * (4.2f + i * 0.85f) + i * 1.1f))
                        : 0.22f;
                    float bh = Math.Max(Px(3), maxH * wave);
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
                    using (Font pf = new Font("Segoe UI", p.Size, FontStyle.Bold, GraphicsUnit.Point))
                    using (SolidBrush pb = new SolidBrush(WithAlpha(p.Color, a)))
                    {
                        g.DrawString(p.Symbol, pf, pb, p.X, p.Y);
                    }
                }
            }
        }

        private static Color WithAlpha(Color c, float factor)
        {
            int a = (int)Math.Round(c.A * Math.Max(0f, Math.Min(1f, factor)));
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        private void PushBitmapToLayeredWindow(Bitmap bmp)
        {
            if (!IsHandleCreated || IsDisposed) return;

            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr memDc = NativeMethods.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;

            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);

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
                    if (mode < 0 || isHiddenToTray)
                    {
                        detectedBrowserAutoHide = false;
                        detectedBrowserTabCount = 0;
                        Thread.Sleep(550);
                        continue;
                    }

                    IntPtr selfHwnd = cachedSelfHwnd;
                    int centerX = notchScreenCenterX;
                    int topY = monTopScreen;
                    int leftEdge = notchCompactLeft - PxI(38);  // +38px left buffer for '+' New Tab button!
                    int rightEdge = notchCompactRight + PxI(24);

                    NativeMethods.RECT topWinRect;
                    IntPtr topAppHwnd = FindFrontmostTopWindow(selfHwnd, centerX, topY, out topWinRect);
                    bool shouldHideNow = false;
                    int tabCount = 0;

                    if (topAppHwnd != IntPtr.Zero)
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
                    else
                    {
                        detectedBrowserTabCount = 0;
                    }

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

                Thread.Sleep(420);
            }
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

            // Pass 3: Two-Zone Visual Titlebar Tab-Strip Fallback (for custom Direct2D/OpenGL/non-UIA tabbed apps)
            if (tabCount == 0 && !isExpanded && (winRect.Right - winRect.Left) > PxI(560))
            {
                if (DetectVisualTopTabsUniversal(winRect, monTop))
                {
                    overlapsNotch = true;
                    anyTabBounds = true;
                    tabCount = 6;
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
                                if (!hasRect || (r.Top <= maxTabTop && r.Height <= maxTabHeight))
                                {
                                    tabCount++;
                                    if (hasRect)
                                    {
                                        anyTabBounds = true;
                                        if (r.Right >= overlapLeft && r.Left <= overlapRight)
                                            overlapsNotch = true;
                                    }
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
                            if (!hasRect || (r.Top <= maxTabTop && r.Height <= maxTabHeight))
                            {
                                tabCount++;
                                if (hasRect)
                                {
                                    anyTabBounds = true;
                                    if (r.Right >= overlapLeft && r.Left <= overlapRight)
                                        overlapsNotch = true;
                                }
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

        private bool DetectVisualTopTabsUniversal(NativeMethods.RECT winRect, int monTop)
        {
            try
            {
                int sampleW = PxI(68);
                int sampleH = Math.Max(6, PxI(8));
                int sampleY = Math.Max(monTop + PxI(13), winRect.Top + PxI(13));

                // Zone 1: Left-middle tab strip (ensures continuous tab strip from left, ignoring centered single window titles!)
                int zone1X = winRect.Left + PxI(240);
                // Zone 2: Just to the left of the compact notch (detects when tabs actually reach near the notch!)
                int zone2X = notchCompactLeft - PxI(92);

                if (zone2X <= zone1X + sampleW + PxI(10) || zone2X + sampleW > notchCompactLeft - PxI(16))
                    return false;

                int edges1 = CountHorizontalSharpEdges(zone1X, sampleY, sampleW, sampleH);
                if (edges1 < 10) return false;

                int edges2 = CountHorizontalSharpEdges(zone2X, sampleY, sampleW, sampleH);
                return edges2 >= 10;
            }
            catch
            {
                return false;
            }
        }

        private static int CountHorizontalSharpEdges(int x, int y, int w, int h)
        {
            using (Bitmap snap = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (Graphics sg = Graphics.FromImage(snap))
                {
                    sg.CopyFromScreen(x, y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                }

                int sharpEdges = 0;
                int[] rows = { 1, h / 2, h - 2 };
                for (int rIdx = 0; rIdx < rows.Length; rIdx++)
                {
                    int ry = Math.Max(0, Math.Min(h - 1, rows[rIdx]));
                    Color prev = snap.GetPixel(0, ry);
                    for (int rx = 2; rx < w; rx += 2)
                    {
                        Color cur = snap.GetPixel(rx, ry);
                        int diff = Math.Abs(cur.R - prev.R) + Math.Abs(cur.G - prev.G) + Math.Abs(cur.B - prev.B);
                        if (diff > 48)
                            sharpEdges++;
                        prev = cur;
                    }
                }
                return sharpEdges;
            }
        }

        protected override void Dispose(bool disposing)
        {
            scannerStopping = true;
            if (disposing)
            {
                if (frameTimer != null) frameTimer.Dispose();
                if (trayIcon != null)
                {
                    trayIcon.Visible = false;
                    trayIcon.Dispose();
                }
                if (contextMenu != null) contextMenu.Dispose();
                if (surfaceBmp != null) surfaceBmp.Dispose();
                for (int i = 0; i < droppedFiles.Count; i++)
                    droppedFiles[i].Dispose();
                droppedFiles.Clear();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\MochiNotchCuteWindowsWidget", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                NativeMethods.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MochiNotchForm());
            }
        }
    }
}
