using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MochiNotch Setup Installer")]
[assembly: AssemblyDescription("Installer & Uninstaller for MochiNotch Cute Windows Notch")]
[assembly: AssemblyProduct("MochiNotch")]
[assembly: AssemblyVersion("1.2.0.0")]

namespace MochiNotchSetup
{
    internal static class SetupEngine
    {
        public const string AppId = "MochiNotch";
        public const string AppDisplayName = "MochiNotch - Cute Windows Notch";
        public const string AppVersion = "1.2.0";
        public const string AppPublisher = "MochiNotch";
        public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MochiNotch";
        public const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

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
                Process[] procs = Process.GetProcessesByName("MochiNotch");
                foreach (Process p in procs)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.Kill();
                            p.WaitForExit(2000);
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
            catch
            {
            }
            Thread.Sleep(250);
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
                File.Copy(currentExe, uninstallerExe, true);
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
                Process.Start(new ProcessStartInfo(targetExe)
                {
                    WorkingDirectory = installDir,
                    UseShellExecute = true
                });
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

        private static void ExtractResourceToFile(string resourceName, string targetPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                    throw new InvalidOperationException("Resource tidak ditemukan: " + resourceName);
                using (FileStream fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    s.CopyTo(fs);
                }
            }
        }

        private static void SafeDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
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
        private readonly TextBox txtPath;
        private readonly CheckBox chkStartMenu;
        private readonly CheckBox chkDesktop;
        private readonly CheckBox chkStartup;
        private readonly CheckBox chkLaunch;
        private readonly Button btnInstall;
        private readonly Button btnUninstall;
        private readonly Label lblStatus;

        public MochiSetupForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                S = Math.Max(1.0f, g.DpiX / 96.0f);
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
            Panel header = new Panel
            {
                Bounds = new Rectangle(0, 0, PxI(460), PxI(106)),
                BackColor = Color.FromArgb(17, 13, 25)
            };
            header.Paint += OnPaintHeader;
            Controls.Add(header);

            Label lblDir = new Label
            {
                Text = "Lokasi Instalasi:",
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                ForeColor = Color.FromArgb(255, 160, 198),
                Bounds = new Rectangle(PxI(24), PxI(118), PxI(412), PxI(20))
            };
            Controls.Add(lblDir);

            txtPath = new TextBox
            {
                Text = SetupEngine.GetInstalledDir() ?? SetupEngine.GetDefaultInstallDir(),
                Font = new Font("Segoe UI", 9.0f),
                BackColor = Color.FromArgb(36, 29, 50),
                ForeColor = Color.FromArgb(255, 245, 250),
                BorderStyle = BorderStyle.FixedSingle,
                Bounds = new Rectangle(PxI(24), PxI(141), PxI(412), PxI(26))
            };
            Controls.Add(txtPath);

            chkStartMenu = MakeCheckBox("Buat Shortcut di Start Menu Windows", PxI(178), true);
            chkDesktop = MakeCheckBox("Buat Shortcut di Desktop", PxI(205), true);
            chkStartup = MakeCheckBox("Jalankan Otomatis Saat Windows Menyala (Startup)", PxI(232), true);
            chkLaunch = MakeCheckBox("Langsung Buka MochiNotch Setelah Install", PxI(259), true);

            Controls.Add(chkStartMenu);
            Controls.Add(chkDesktop);
            Controls.Add(chkStartup);
            Controls.Add(chkLaunch);

            bool alreadyInstalled = SetupEngine.IsInstalled();

            lblStatus = new Label
            {
                Text = alreadyInstalled
                    ? "Status: Sudah terpasang & terdaftar di Programs and Features ♥"
                    : "Status: Siap dipasang & didaftarkan ke Programs and Features ♥",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(195, 175, 195),
                Bounds = new Rectangle(PxI(24), PxI(293), PxI(412), PxI(20))
            };
            Controls.Add(lblStatus);

            btnInstall = new Button
            {
                Text = alreadyInstalled ? "Update / Install Ulang ♥" : "Install Sekarang ♥",
                Font = new Font("Segoe UI", 10.0f, FontStyle.Bold),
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
                Text = "Uninstall",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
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
        }

        private int PxI(float v) { return (int)Math.Round(v * S); }
        private float Px(float v) { return v * S; }

        private CheckBox MakeCheckBox(string text, int y, bool isChecked)
        {
            return new CheckBox
            {
                Text = text,
                Checked = isChecked,
                Font = new Font("Segoe UI", 9.0f),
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

            using (Font tf = new Font("Segoe UI", 14.0f, FontStyle.Bold))
            using (Font sf = new Font("Segoe UI", 8.8f, FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 246, 250)))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 152, 192)))
            {
                g.DrawString("MochiNotch Installer ♥", tf, tb, Px(100), Px(26));
                g.DrawString("Notch Lucu, Auto-Hide Browser & Kantong File Sementara", sf, sb, Px(102), Px(58));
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
                lblStatus.Text = "Sedang memasang MochiNotch ke Windows...";
                Application.DoEvents();

                SetupEngine.PerformInstall(
                    targetDir,
                    chkStartMenu.Checked,
                    chkDesktop.Checked,
                    chkStartup.Checked,
                    chkLaunch.Checked);

                lblStatus.Text = "Instalasi selesai! Terdaftar di Programs and Features ♥";
                MessageBox.Show(
                    "MochiNotch berhasil dipasang!\n\n" +
                    "• Terdaftar resmi di Control Panel -> Programs and Features\n" +
                    "• Siap digunakan di bagian atas layar Windows kamu (^ω^) ♥",
                    "Instalasi Berhasil",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                btnInstall.Enabled = true;
                lblStatus.Text = "Gagal memasang: " + ex.Message;
                MessageBox.Show("Terjadi kesalahan saat instalasi:\n" + ex.Message, "Error Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
