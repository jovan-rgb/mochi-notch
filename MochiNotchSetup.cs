using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MochiNotch Setup Installer")]
[assembly: AssemblyDescription("Installer & Uninstaller for MochiNotch Cute Windows Notch")]
[assembly: AssemblyProduct("MochiNotch")]
[assembly: AssemblyVersion("1.12.17.0")]

namespace MochiNotchSetup
{
    internal static class SetupEngine
    {
        public const string AppId = "MochiNotch";
        public const string AppDisplayName = "MochiNotch - Cute Windows Notch";
        public const string AppVersion = "1.12.17";
        public const string AppPublisher = "MochiNotch";
        public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MochiNotch";
        public const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string SettingsRegKey = @"Software\MochiNotch";

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        public static bool IsCurrentProcessElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id == null) return false;
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static string GetDefaultInstallDir()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(localAppData, "Programs"), "MochiNotch");
        }

        public static string GetInstalledDir()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallRegKey, false))
                {
                    if (key != null)
                    {
                        string loc = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(loc)) return loc;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        public static bool IsInstalled()
        {
            string dir = GetInstalledDir();
            return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "MochiNotch.exe"));
        }

        public static void StopRunningMochiNotch()
        {
            try
            {
                int selfId = Process.GetCurrentProcess().Id;
                // Also stop a lingering "Uninstall" process: a running Uninstall.exe locks its own
                // image file, which made File.Copy(overwrite) fail with "Access is denied" on reinstall.
                string[] names = new string[] { "MochiNotch", "Uninstall" };
                foreach (string name in names)
                {
                    Process[] procs = Process.GetProcessesByName(name);
                    foreach (Process p in procs)
                    {
                        try
                        {
                            if (p.Id == selfId) continue; // never kill ourselves (e.g. setup launched as Uninstall.exe)
                            if (!p.HasExited)
                            {
                                p.Kill();
                                p.WaitForExit(3000);
                            }
                        }
                        catch
                        {
                        }
                        finally
                        {
                            p.Dispose();
                        }
                    }
                }
            }
            catch
            {
            }
            Thread.Sleep(400);
        }

        public static void PerformInstall(
            string installDir,
            bool createStartMenuShortcut,
            bool createDesktopShortcut,
            bool runAtStartup,
            bool launchNow)
        {
            StopRunningMochiNotch();

            if (!Directory.Exists(installDir))
                Directory.CreateDirectory(installDir);

            string targetExe = Path.Combine(installDir, "MochiNotch.exe");
            string targetIco = Path.Combine(installDir, "mochi.ico");
            string uninstallerExe = Path.Combine(installDir, "Uninstall.exe");

            ExtractResourceToFile("MochiNotch.exe", targetExe);
            ExtractResourceToFile("mochi.ico", targetIco);

            string currentExe = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(uninstallerExe), StringComparison.OrdinalIgnoreCase))
            {
                CopyFileWithRetry(currentExe, uninstallerExe);
            }

            // Compute installed size in KB for Programs and Features
            int totalKb = 180;
            try
            {
                long bytes = new FileInfo(targetExe).Length +
                             new FileInfo(targetIco).Length +
                             new FileInfo(uninstallerExe).Length;
                totalKb = Math.Max(64, (int)(bytes / 1024L));
            }
            catch
            {
            }

            // Register in Windows Programs and Features (appwiz.cpl & Settings -> Installed Apps)
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
            {
                if (key != null)
                {
                    key.SetValue("DisplayName", AppDisplayName, RegistryValueKind.String);
                    key.SetValue("DisplayIcon", targetExe + ",0", RegistryValueKind.String);
                    key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
                    key.SetValue("Publisher", AppPublisher, RegistryValueKind.String);
                    key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                    key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                    key.SetValue("UninstallString", "\"" + uninstallerExe + "\" --uninstall", RegistryValueKind.String);
                    key.SetValue("QuietUninstallString", "\"" + uninstallerExe + "\" --uninstall --quiet", RegistryValueKind.String);
                    key.SetValue("URLInfoAbout", "https://github.com/jovan-rgb/mochi-notch", RegistryValueKind.String);
                    key.SetValue("EstimatedSize", totalKb, RegistryValueKind.DWord);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }

            // Start Menu Shortcut
            string startMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string startMenuLnk = Path.Combine(startMenuDir, "MochiNotch.lnk");
            if (createStartMenuShortcut)
                CreateShortcut(startMenuLnk, targetExe, installDir, targetExe, "MochiNotch - Cute Windows Notch");
            else if (File.Exists(startMenuLnk))
                SafeDeleteFile(startMenuLnk);

            // Desktop Shortcut
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string desktopLnk = Path.Combine(desktopDir, "MochiNotch.lnk");
            if (createDesktopShortcut)
                CreateShortcut(desktopLnk, targetExe, installDir, targetExe, "MochiNotch - Cute Windows Notch");
            else if (File.Exists(desktopLnk))
                SafeDeleteFile(desktopLnk);

            // Windows Startup Registry
            using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunRegKey))
            {
                if (runKey != null)
                {
                    if (runAtStartup)
                        runKey.SetValue(AppId, "\"" + targetExe + "\"", RegistryValueKind.String);
                    else
                        runKey.DeleteValue(AppId, false);
                }
            }

            if (launchNow && File.Exists(targetExe))
            {
                if (IsCurrentProcessElevated())
                {
                    // Launch via explorer.exe so MochiNotch runs at normal Medium Integrity,
                    // ensuring Windows UIPI never blocks Explorer file/folder Drag & Drop!
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + targetExe + "\"")
                    {
                        WorkingDirectory = installDir,
                        UseShellExecute = true
                    });
                }
                else
                {
                    Process.Start(new ProcessStartInfo(targetExe)
                    {
                        WorkingDirectory = installDir,
                        UseShellExecute = true
                    });
                }
            }
        }

        public static void PerformUninstall(bool quiet)
        {
            if (!quiet)
            {
                DialogResult res = MessageBox.Show(
                    "Apakah kamu yakin ingin meng-uninstall MochiNotch dari Windows?",
                    "Uninstall MochiNotch",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res != DialogResult.Yes)
                    return;
            }

            string installDir = GetInstalledDir() ?? GetDefaultInstallDir();
            StopRunningMochiNotch();

            // Remove Shortcuts
            string startMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "MochiNotch.lnk");
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "MochiNotch.lnk");
            SafeDeleteFile(startMenuLnk);
            SafeDeleteFile(desktopLnk);

            // Remove Startup Entry
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (runKey != null)
                        runKey.DeleteValue(AppId, false);
                }
            }
            catch
            {
            }

            // Remove Programs and Features Entry
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false);
            }
            catch
            {
            }

            // Delete installed files
            if (Directory.Exists(installDir))
            {
                SafeDeleteFile(Path.Combine(installDir, "MochiNotch.exe"));
                SafeDeleteFile(Path.Combine(installDir, "MochiNotch.exe.old"));
                SafeDeleteFile(Path.Combine(installDir, "MochiNotch.exe.ota.tmp"));
                SafeDeleteFile(Path.Combine(installDir, "mochi.ico"));

                string currentExe = Path.GetFullPath(Application.ExecutablePath);
                string uninstPath = Path.GetFullPath(Path.Combine(installDir, "Uninstall.exe"));

                if (string.Equals(currentExe, uninstPath, StringComparison.OrdinalIgnoreCase))
                {
                    // Self-delete Uninstall.exe & directory after process exits
                    try
                    {
                        string cmdArgs = "/c ping 127.0.0.1 -n 2 > nul & del /f /q \"" + uninstPath + "\" & rmdir /s /q \"" + installDir + "\"";
                        Process.Start(new ProcessStartInfo("cmd.exe", cmdArgs)
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden
                        });
                    }
                    catch
                    {
                    }
                }
                else
                {
                    SafeDeleteFile(uninstPath);
                    try { Directory.Delete(installDir, true); } catch { }
                }
            }

            if (!quiet)
            {
                MessageBox.Show(
                    "MochiNotch sudah berhasil dihapus dari Windows & Programs and Features.\nSampai jumpa lagi yaa~ (^ω^) ♥",
                    "Uninstall Selesai",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private static void ClearReadOnly(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.SetAttributes(path, FileAttributes.Normal);
            }
            catch
            {
            }
        }

        private static void CopyFileWithRetry(string source, string dest)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                try
                {
                    ClearReadOnly(dest);
                    File.Copy(source, dest, true);
                    return;
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException) && !(ex is UnauthorizedAccessException))
                        throw;
                    last = ex;
                    Thread.Sleep(250);
                }
            }
            if (last != null) throw last;
            throw new IOException("Gagal menyalin file: " + dest);
        }

        private static void ExtractResourceToFile(string resourceName, string targetPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            Exception last = null;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                try
                {
                    ClearReadOnly(targetPath);
                    using (Stream s = asm.GetManifestResourceStream(resourceName))
                    {
                        if (s == null)
                            throw new InvalidOperationException("Resource tidak ditemukan: " + resourceName);
                        using (FileStream fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            s.CopyTo(fs);
                        }
                    }
                    return;
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException) && !(ex is UnauthorizedAccessException))
                        throw;
                    last = ex;
                    Thread.Sleep(250);
                }
            }
            if (last != null) throw last;
            throw new IOException("Gagal menulis file: " + targetPath);
        }

        private static void SafeDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    ClearReadOnly(path);
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static void CreateShortcut(string lnkPath, string targetExe, string workingDir, string iconPath, string description)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                    if (shortcut == null) return;
                    Type scType = shortcut.GetType();
                    scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe });
                    scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                    scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconPath + ",0" });
                    scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                    scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                    Marshal.FinalReleaseComObject(shortcut);
                }
                finally
                {
                    Marshal.FinalReleaseComObject(shell);
                }
            }
            catch
            {
            }
        }
    }

    public sealed class MochiSetupForm : Form
    {
        private readonly float S;
        private readonly Panel header;
        private readonly Label lblDir;
        private readonly TextBox txtPath;
        private readonly CheckBox chkStartMenu;
        private readonly CheckBox chkDesktop;
        private readonly CheckBox chkStartup;
        private readonly CheckBox chkLaunch;
        private readonly Button btnInstall;
        private readonly Button btnUninstall;
        private readonly Label lblStatus;
        private readonly ComboBox cmbLang;
        private int langIndex = 0;

        private string L(string id, string en, string ja, string ko)
        {
            switch (langIndex)
            {
                case 1: return en;
                case 2: return ja;
                case 3: return ko;
                default: return id;
            }
        }

        // Japanese UI font (v1.12.9): "Segoe UI" has no kanji glyphs, so in Japanese mode use
        // Meiryo (falling back to Yu Gothic UI / MS PGothic / Segoe UI) for consistent rendering.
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
            return new Font(family, size, style, GraphicsUnit.Point);
        }

        public MochiSetupForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                S = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            try
            {
                using (RegistryKey sk = Registry.CurrentUser.OpenSubKey(SetupEngine.SettingsRegKey, false))
                {
                    if (sk != null && sk.GetValue("Language") != null)
                        langIndex = Math.Max(0, Math.Min(3, Convert.ToInt32(sk.GetValue("Language"))));
                }
            }
            catch
            {
            }

            Text = "MochiNotch Setup v" + SetupEngine.AppVersion;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(PxI(460), PxI(382));
            BackColor = Color.FromArgb(24, 19, 34);
            ForeColor = Color.FromArgb(255, 245, 250);
            DoubleBuffered = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            // Cute Header Panel painted with Mochi Cat & Top Notch Banner
            header = new Panel
            {
                Bounds = new Rectangle(0, 0, PxI(460), PxI(106)),
                BackColor = Color.FromArgb(17, 13, 25)
            };
            header.Paint += OnPaintHeader;

            cmbLang = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = UiFont(8.2f, FontStyle.Bold),
                BackColor = Color.FromArgb(36, 29, 50),
                ForeColor = Color.FromArgb(255, 210, 228),
                FlatStyle = FlatStyle.Flat,
                Bounds = new Rectangle(PxI(352), PxI(12), PxI(94), PxI(24))
            };
            cmbLang.Items.AddRange(new object[] { "ID - Indo", "EN - English", "JA - 日本語", "KO - 한국어" });
            cmbLang.SelectedIndex = langIndex;
            cmbLang.SelectedIndexChanged += (s, e) =>
            {
                langIndex = cmbLang.SelectedIndex;
                ApplySetupLocalization();
            };
            header.Controls.Add(cmbLang);
            Controls.Add(header);

            lblDir = new Label
            {
                Font = UiFont(9.0f, FontStyle.Bold),
                ForeColor = Color.FromArgb(255, 160, 198),
                Bounds = new Rectangle(PxI(24), PxI(118), PxI(412), PxI(20))
            };
            Controls.Add(lblDir);

            txtPath = new TextBox
            {
                Text = SetupEngine.GetInstalledDir() ?? SetupEngine.GetDefaultInstallDir(),
                Font = UiFont(9.0f),
                BackColor = Color.FromArgb(36, 29, 50),
                ForeColor = Color.FromArgb(255, 245, 250),
                BorderStyle = BorderStyle.FixedSingle,
                Bounds = new Rectangle(PxI(24), PxI(141), PxI(412), PxI(26))
            };
            Controls.Add(txtPath);

            chkStartMenu = MakeCheckBox("", PxI(178), true);
            chkDesktop = MakeCheckBox("", PxI(205), true);
            chkStartup = MakeCheckBox("", PxI(232), true);
            chkLaunch = MakeCheckBox("", PxI(259), true);

            Controls.Add(chkStartMenu);
            Controls.Add(chkDesktop);
            Controls.Add(chkStartup);
            Controls.Add(chkLaunch);

            bool alreadyInstalled = SetupEngine.IsInstalled();

            lblStatus = new Label
            {
                Font = UiFont(8.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(195, 175, 195),
                Bounds = new Rectangle(PxI(24), PxI(293), PxI(412), PxI(20))
            };
            Controls.Add(lblStatus);

            btnInstall = new Button
            {
                Font = UiFont(10.0f, FontStyle.Bold),
                BackColor = Color.FromArgb(255, 132, 182),
                ForeColor = Color.FromArgb(24, 16, 28),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Bounds = new Rectangle(PxI(24), PxI(322), alreadyInstalled ? PxI(272) : PxI(412), PxI(42))
            };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.Click += OnInstallClick;
            Controls.Add(btnInstall);

            btnUninstall = new Button
            {
                Font = UiFont(9.5f, FontStyle.Bold),
                BackColor = Color.FromArgb(46, 36, 62),
                ForeColor = Color.FromArgb(255, 190, 212),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Visible = alreadyInstalled,
                Bounds = new Rectangle(PxI(306), PxI(322), PxI(130), PxI(42))
            };
            btnUninstall.FlatAppearance.BorderColor = Color.FromArgb(255, 132, 182);
            btnUninstall.FlatAppearance.BorderSize = 1;
            btnUninstall.Click += OnUninstallClick;
            Controls.Add(btnUninstall);

            ApplySetupLocalization();
        }

        private void ApplySetupLocalization()
        {
            bool alreadyInstalled = SetupEngine.IsInstalled();
            lblDir.Text = L("Lokasi Instalasi:", "Install Location:", "インストール先:", "설치 위치:");
            chkStartMenu.Text = L("Buat Shortcut di Start Menu Windows", "Create Start Menu Shortcut", "スタートメニューにショートカットを作成", "시작 메뉴 바로가기 만들기");
            chkDesktop.Text = L("Buat Shortcut di Desktop", "Create Desktop Shortcut", "デスクトップにショートカットを作成", "바탕화면 바로가기 만들기");
            chkStartup.Text = L("Jalankan Otomatis Saat Windows Menyala (Startup)", "Run Automatically at Windows Startup", "Windows起動時に自動実行する", "Windows 시작 시 자동 실행");
            chkLaunch.Text = L("Langsung Buka MochiNotch Setelah Install", "Launch MochiNotch After Install", "インストール後にMochiNotchを起動", "설치 후 바로 MochiNotch 실행");
            lblStatus.Text = alreadyInstalled
                ? L("Status: Sudah terpasang & terdaftar di Programs and Features ♥",
                    "Status: Already installed & registered in Programs and Features ♥",
                    "状態: インストール済み (プログラムと機能に登録済み) ♥",
                    "상태: 이미 설치됨 (프로그램 및 기능에 등록됨) ♥")
                : L("Status: Siap dipasang & didaftarkan ke Programs and Features ♥",
                    "Status: Ready to install & register in Programs and Features ♥",
                    "状態: インストール準備完了 ♥",
                    "상태: 설치 준비 완료 ♥");
            btnInstall.Text = alreadyInstalled
                ? L("Update / Install Ulang ♥", "Update / Reinstall ♥", "アップデート / 再インストール ♥", "업데이트 / 재설치 ♥")
                : L("Install Sekarang ♥", "Install Now ♥", "今すぐインストール ♥", "지금 설치 ♥");
            btnUninstall.Text = L("Uninstall", "Uninstall", "削除", "제거");
            header.Invalidate();
        }

        private int PxI(float v) { return (int)Math.Round(v * S); }
        private float Px(float v) { return v * S; }

        private CheckBox MakeCheckBox(string text, int y, bool isChecked)
        {
            return new CheckBox
            {
                Text = text,
                Checked = isChecked,
                Font = UiFont(9.0f),
                ForeColor = Color.FromArgb(248, 238, 245),
                Bounds = new Rectangle(PxI(26), y, PxI(410), PxI(24))
            };
        }

        private void OnPaintHeader(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Subtle top notch decoration
            using (SolidBrush nb = new SolidBrush(Color.FromArgb(10, 8, 16)))
            using (Pen rim = new Pen(Color.FromArgb(140, 255, 135, 183), Px(1.4f)))
            {
                RectangleF nr = new RectangleF(Px(165), -Px(10), Px(130), Px(22));
                g.FillRectangle(nb, nr);
                g.DrawLine(rim, nr.Left, nr.Bottom, nr.Right, nr.Bottom);
            }

            // Cute Mochi Cat Face on left
            float cx = Px(56);
            float cy = Px(58);
            float r = Px(25);
            using (SolidBrush whiteB = new SolidBrush(Color.FromArgb(255, 250, 252)))
            using (SolidBrush pinkB = new SolidBrush(Color.FromArgb(255, 152, 190)))
            using (SolidBrush eyeB = new SolidBrush(Color.FromArgb(38, 24, 38)))
            using (Pen mouthP = new Pen(Color.FromArgb(85, 45, 62), Px(1.8f)))
            {
                PointF[] earL = { new PointF(cx - r * 0.85f, cy - r * 0.15f), new PointF(cx - r * 0.72f, cy - r * 1.12f), new PointF(cx - r * 0.18f, cy - r * 0.68f) };
                PointF[] earR = { new PointF(cx + r * 0.85f, cy - r * 0.15f), new PointF(cx + r * 0.72f, cy - r * 1.12f), new PointF(cx + r * 0.18f, cy - r * 0.68f) };
                g.FillPolygon(whiteB, earL);
                g.FillPolygon(whiteB, earR);

                PointF[] inL = { new PointF(cx - r * 0.72f, cy - r * 0.26f), new PointF(cx - r * 0.65f, cy - r * 0.90f), new PointF(cx - r * 0.30f, cy - r * 0.62f) };
                PointF[] inR = { new PointF(cx + r * 0.72f, cy - r * 0.26f), new PointF(cx + r * 0.65f, cy - r * 0.90f), new PointF(cx + r * 0.30f, cy - r * 0.62f) };
                g.FillPolygon(pinkB, inL);
                g.FillPolygon(pinkB, inR);

                g.FillEllipse(whiteB, cx - r * 1.02f, cy - r * 0.76f, r * 2.04f, r * 1.62f);

                // Blushes
                using (SolidBrush blush = new SolidBrush(Color.FromArgb(180, 255, 132, 174)))
                {
                    g.FillEllipse(blush, cx - r * 0.82f, cy + r * 0.04f, r * 0.40f, r * 0.25f);
                    g.FillEllipse(blush, cx + r * 0.42f, cy + r * 0.04f, r * 0.40f, r * 0.25f);
                }

                // Eyes + sparkles
                float er = r * 0.18f;
                g.FillEllipse(eyeB, cx - r * 0.42f - er, cy - r * 0.14f - er, er * 2f, er * 2.1f);
                g.FillEllipse(eyeB, cx + r * 0.42f - er, cy - r * 0.14f - er, er * 2f, er * 2.1f);
                g.FillEllipse(Brushes.White, cx - r * 0.42f - er * 0.5f, cy - r * 0.14f - er * 0.6f, er * 0.85f, er * 0.85f);
                g.FillEllipse(Brushes.White, cx + r * 0.42f - er * 0.5f, cy - r * 0.14f - er * 0.6f, er * 0.85f, er * 0.85f);

                // 'w' mouth
                mouthP.StartCap = LineCap.Round;
                mouthP.EndCap = LineCap.Round;
                g.DrawArc(mouthP, cx - r * 0.20f, cy + r * 0.05f, r * 0.20f, r * 0.18f, 10, 165);
                g.DrawArc(mouthP, cx, cy + r * 0.05f, r * 0.20f, r * 0.18f, 5, 165);
            }

            using (Font tf = UiFont(13.0f, FontStyle.Bold))
            using (Font sf = UiFont(8.2f, FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 246, 250)))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 152, 192)))
            {
                g.DrawString("MochiNotch v" + SetupEngine.AppVersion + " ♥", tf, tb, Px(98), Px(26));
                g.DrawString(L(
                    "Notch Lucu, Lirik Lagu Sinkron, Drop File & OTA Update",
                    "Cute Notch, Live Synced Lyrics, File Drop & OTA Update",
                    "かわいいノッチ・リアルタイム同期歌詞・ファイル・OTA更新",
                    "귀여운 노치 • 실시간 싱크 가사 • 파일 드롭 • OTA"), sf, sb, Px(100), Px(58));
            }

            using (Pen bottomLine = new Pen(Color.FromArgb(80, 255, 135, 183), 1f))
            {
                g.DrawLine(bottomLine, 0, PxI(105), Width, PxI(105));
            }
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            string targetDir = txtPath.Text.Trim();
            if (string.IsNullOrEmpty(targetDir))
            {
                MessageBox.Show("Lokasi instalasi tidak boleh kosong.", "MochiNotch Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                btnInstall.Enabled = false;
                lblStatus.Text = L("Sedang memasang MochiNotch...", "Installing MochiNotch...", "MochiNotchをインストール中...", "MochiNotch 설치 중...");
                Application.DoEvents();

                // Save chosen language & startup preference before launching MochiNotch!
                try
                {
                    using (RegistryKey sk = Registry.CurrentUser.CreateSubKey(SetupEngine.SettingsRegKey))
                    {
                        if (sk != null)
                        {
                            sk.SetValue("Language", langIndex, RegistryValueKind.DWord);
                            sk.SetValue("AutoStartEnabled", chkStartup.Checked ? 1 : 0, RegistryValueKind.DWord);
                        }
                    }
                }
                catch
                {
                }

                SetupEngine.PerformInstall(
                    targetDir,
                    chkStartMenu.Checked,
                    chkDesktop.Checked,
                    chkStartup.Checked,
                    chkLaunch.Checked);

                lblStatus.Text = L(
                    "Instalasi selesai! Terdaftar di Programs and Features ♥",
                    "Installation complete! Registered in Programs and Features ♥",
                    "インストール完了！プログラムと機能に登録されました ♥",
                    "설치 완료! 프로그램 및 기능에 등록되었습니다 ♥");
                MessageBox.Show(
                    L("MochiNotch berhasil dipasang!\n\n• Terdaftar resmi di Control Panel -> Programs and Features\n• Siap digunakan di bagian atas layar Windows kamu (^ω^) ♥",
                      "MochiNotch installed successfully!\n\n• Registered in Control Panel -> Programs and Features\n• Ready at the top of your Windows screen (^ω^) ♥",
                      "MochiNotchのインストールが完了しました！\n\n• 「プログラムと機能」に登録済み\n• 画面上部ですぐに使えます (^ω^) ♥",
                      "MochiNotch 설치가 완료되었습니다!\n\n• 제어판 -> 프로그램 및 기능에 등록됨\n• 화면 상단에서 바로 사용할 수 있어요 (^ω^) ♥"),
                    "MochiNotch Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                btnInstall.Enabled = true;
                lblStatus.Text = "Gagal memasang: " + ex.Message;
                string hint = "";
                if (ex is UnauthorizedAccessException || ex is IOException)
                {
                    hint = "\n\n" + L(
                        "File sedang dikunci (MochiNotch masih berjalan, antivirus sedang memindai, atau file bersifat read-only). Tutup MochiNotch dulu, tunggu sebentar, lalu coba lagi — atau jalankan Setup sebagai Administrator.",
                        "A file is locked (MochiNotch is still running, your antivirus is scanning it, or the file is read-only). Close MochiNotch first, wait a moment, then try again — or run Setup as Administrator.",
                        "ファイルがロックされています（MochiNotch実行中、アンチウイルススキャン中、読み取り専用の可能性があります）。MochiNotchを閉じて少し待ってから、もう一度お試しください。または管理者として実行してください。",
                        "파일이 잠겨 있습니다 (MochiNotch 실행 중, 백신 검사 중, 읽기 전용일 수 있음). MochiNotch를 닫고 잠시 기다린 후 다시 시도하세요. 또는 관리자로 실행하세요.");
                }
                MessageBox.Show("Terjadi kesalahan saat instalasi:\n" + ex.Message + hint, "Error Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnUninstallClick(object sender, EventArgs e)
        {
            SetupEngine.PerformUninstall(false);
            if (!SetupEngine.IsInstalled())
            {
                Close();
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            SetupEngine.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool isUninstall = false;
            bool isQuiet = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "-u", StringComparison.OrdinalIgnoreCase))
                    {
                        isUninstall = true;
                    }
                    else if (string.Equals(a, "--quiet", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/quiet", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase))
                    {
                        isQuiet = true;
                    }
                }
            }

            if (isUninstall)
            {
                SetupEngine.PerformUninstall(isQuiet);
                return;
            }

            Application.Run(new MochiSetupForm());
        }
    }
}
