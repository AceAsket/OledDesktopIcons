using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("OledDesktopIcons")]
[assembly: AssemblyDescription("OLED-friendly auto-hiding desktop icons for Windows 10/11 (Per-Monitor-V2 DPI & 24H2/26H2/frame-rust ready)")]
[assembly: AssemblyProduct("OledDesktopIcons")]
[assembly: AssemblyCopyright("Copyright (c) 2026 AceAsket")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace OledDesktopIcons
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT pt);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X; public int Y; }

        const int SW_HIDE = 0;
        const int SW_SHOW = 5;
        const int VK_LBUTTON = 0x01;
        const int VK_RBUTTON = 0x02;
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string AppName = "OledDesktopIcons";

        static IntPtr FindIconListView()
        {
            IntPtr prog = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null);
            if (prog != IntPtr.Zero)
            {
                IntPtr dv = FindWindowEx(prog, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (dv != IntPtr.Zero)
                {
                    IntPtr lv = FindWindowEx(dv, IntPtr.Zero, "SysListView32", null);
                    if (lv != IntPtr.Zero) return lv;
                }
            }
            IntPtr ww = IntPtr.Zero;
            while ((ww = FindWindowEx(IntPtr.Zero, ww, "WorkerW", null)) != IntPtr.Zero)
            {
                IntPtr dv = FindWindowEx(ww, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (dv != IntPtr.Zero)
                {
                    IntPtr lv = FindWindowEx(dv, IntPtr.Zero, "SysListView32", null);
                    if (lv != IntPtr.Zero) return lv;
                }
            }
            return IntPtr.Zero;
        }

        static string GetCls(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            var sb = new StringBuilder(128);
            GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        static bool IsDesktopWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            IntPtr cur = hwnd;
            for (int depth = 0; depth < 6 && cur != IntPtr.Zero; depth++)
            {
                string cls = GetCls(cur);
                if (cls == "SHELLDLL_DefView" || cls == "Progman" || cls == "FrameRustWallpaperWindow_1")
                    return true;
                if (cls == "SysListView32" && GetCls(GetParent(cur)) == "SHELLDLL_DefView")
                    return true;
                if (cls == "WorkerW")
                {
                    if (FindWindowEx(cur, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                        return true;
                    if (GetCls(GetParent(cur)) == "Progman")
                        return true;
                }
                cur = GetParent(cur);
            }
            return false;
        }

        static bool IsContextMenuOpen()
        {
            IntPtr menu = FindWindow("#32768", null);
            return menu != IntPtr.Zero && IsWindowVisible(menu);
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        static Icon BuildTrayIcon(bool iconsVisible, out IntPtr rawHandle)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var bgPath = RoundedRect(new RectangleF(1.5f, 1.5f, 29f, 29f), 7f))
                using (var bgBrush = new SolidBrush(Color.FromArgb(255, 8, 10, 16)))
                using (var borderBrush = new LinearGradientBrush(
                    new Point(0, 0), new Point(32, 32),
                    Color.FromArgb(255, 0, 230, 255),
                    Color.FromArgb(255, 148, 92, 255)))
                using (var pen = new Pen(borderBrush, 2.2f))
                {
                    g.FillPath(bgBrush, bgPath);
                    g.DrawPath(pen, bgPath);
                }

                if (iconsVisible)
                {
                    using (var b1 = new SolidBrush(Color.FromArgb(255, 0, 232, 255)))
                    using (var b2 = new SolidBrush(Color.FromArgb(255, 72, 160, 255)))
                    using (var b3 = new SolidBrush(Color.FromArgb(255, 134, 98, 255)))
                    using (var b4 = new SolidBrush(Color.FromArgb(255, 180, 132, 255)))
                    using (var p1 = RoundedRect(new RectangleF(6.5f, 6.5f, 8f, 8f), 2.2f))
                    using (var p2 = RoundedRect(new RectangleF(17.5f, 6.5f, 8f, 8f), 2.2f))
                    using (var p3 = RoundedRect(new RectangleF(6.5f, 17.5f, 8f, 8f), 2.2f))
                    using (var p4 = RoundedRect(new RectangleF(17.5f, 17.5f, 8f, 8f), 2.2f))
                    {
                        g.FillPath(b1, p1);
                        g.FillPath(b2, p2);
                        g.FillPath(b3, p3);
                        g.FillPath(b4, p4);
                    }
                }
                else
                {
                    // Dimmed outline + crisp white dot/cursor cue when icons are hidden (OLED protected)
                    using (var dimPen = new Pen(Color.FromArgb(165, 110, 160, 255), 1.6f))
                    using (var p1 = RoundedRect(new RectangleF(6.5f, 6.5f, 8f, 8f), 2f))
                    using (var p2 = RoundedRect(new RectangleF(17.5f, 6.5f, 8f, 8f), 2f))
                    using (var p3 = RoundedRect(new RectangleF(6.5f, 17.5f, 8f, 8f), 2f))
                    using (var dotBrush = new SolidBrush(Color.FromArgb(255, 0, 232, 255)))
                    {
                        g.DrawPath(dimPen, p1);
                        g.DrawPath(dimPen, p2);
                        g.DrawPath(dimPen, p3);
                        g.FillEllipse(dotBrush, 18.5f, 18.5f, 6f, 6f);
                    }
                }

                rawHandle = bmp.GetHicon();
                return Icon.FromHandle(rawHandle);
            }
        }

        static string SettingsPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
            return Path.Combine(dir, "settings.ini");
        }

        static int LoadHideSeconds()
        {
            try
            {
                string path = SettingsPath();
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path))
                    {
                        if (line.StartsWith("hide_seconds=", StringComparison.OrdinalIgnoreCase))
                        {
                            int val;
                            if (int.TryParse(line.Substring("hide_seconds=".Length).Trim(), out val) && val >= 2 && val <= 300)
                                return val;
                        }
                    }
                }
            }
            catch { }
            return 5;
        }

        static void SaveHideSeconds(int sec)
        {
            try
            {
                string path = SettingsPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "hide_seconds=" + sec + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        static bool IsAutostartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch { return false; }
        }

        static void SetAutostartEnabled(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(AppName, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                    else
                        key.DeleteValue(AppName, false);
                }
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            SetProcessDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\OledDesktopIcons_SingleInstance", out createdNew))
            {
                if (!createdNew) return;

                if (args.Length > 0 && args[0] == "--self-test")
                {
                    IntPtr lv = FindIconListView();
                    POINT pt; GetCursorPos(out pt);
                    IntPtr hit = WindowFromPoint(pt);
                    Console.WriteLine("SELF-TEST OK: lv=0x" + lv.ToString("X") + " vis=" + IsWindowVisible(lv) + " cursor=(" + pt.X + "," + pt.Y + ") hit=" + GetCls(hit) + " isDesktop=" + IsDesktopWindow(hit));
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }

        class TrayApp : ApplicationContext
        {
            readonly NotifyIcon tray;
            readonly System.Windows.Forms.Timer pollTimer;
            readonly Icon iconShown;
            readonly Icon iconHidden;
            readonly IntPtr hIconShown;
            readonly IntPtr hIconHidden;
            int hideSeconds;
            bool paused = false;
            bool iconsShown = false;
            bool prevDown = false;
            DateTime lastDesktopActivity = DateTime.MinValue;
            POINT lastPt;

            public TrayApp()
            {
                bool ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase);
                hideSeconds = LoadHideSeconds();
                iconShown = BuildTrayIcon(true, out hIconShown);
                iconHidden = BuildTrayIcon(false, out hIconHidden);

                var menu = new ContextMenuStrip();
                var toggleItem = new ToolStripMenuItem(ru ? "Показать / скрыть значки" : "Show / hide icons");
                toggleItem.Click += (s, e) => ToggleNow();

                var delayMenu = new ToolStripMenuItem(ru ? "Скрывать через" : "Auto-hide delay");
                foreach (int sec in new[] { 3, 5, 10, 20, 30 })
                {
                    int sVal = sec;
                    var it = new ToolStripMenuItem(ru ? (sec + " сек") : (sec + " sec"));
                    it.Checked = (sec == hideSeconds);
                    it.Click += (s, e) =>
                    {
                        hideSeconds = sVal;
                        SaveHideSeconds(sVal);
                        foreach (ToolStripMenuItem sub in delayMenu.DropDownItems)
                            sub.Checked = (sub == it);
                    };
                    delayMenu.DropDownItems.Add(it);
                }

                var pauseItem = new ToolStripMenuItem(ru ? "Пауза (всегда показывать)" : "Pause (keep visible)");
                pauseItem.CheckOnClick = true;
                pauseItem.CheckedChanged += (s, e) =>
                {
                    paused = pauseItem.Checked;
                    if (paused) SetIcons(true);
                    else lastDesktopActivity = DateTime.UtcNow;
                };

                var autostartItem = new ToolStripMenuItem(ru ? "Автозапуск с Windows" : "Start with Windows");
                autostartItem.CheckOnClick = true;
                autostartItem.Checked = IsAutostartEnabled();
                autostartItem.CheckedChanged += (s, e) => SetAutostartEnabled(autostartItem.Checked);

                var exitItem = new ToolStripMenuItem(ru ? "Выход (вернуть значки)" : "Exit (restore icons)");
                exitItem.Click += (s, e) => ExitClean();

                menu.Items.Add(toggleItem);
                menu.Items.Add(delayMenu);
                menu.Items.Add(pauseItem);
                menu.Items.Add(autostartItem);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(exitItem);

                tray = new NotifyIcon
                {
                    Icon = iconHidden,
                    Text = ru ? "OledDesktopIcons — клик по столу показывает значки" : "OledDesktopIcons — click desktop to reveal icons",
                    ContextMenuStrip = menu,
                    Visible = true
                };
                tray.MouseClick += (s, e) =>
                {
                    if (e.Button == MouseButtons.Left) ToggleNow();
                };

                SystemEvents.SessionEnding += OnSessionEnding;

                // Hide by default on startup
                SetIcons(false);

                pollTimer = new System.Windows.Forms.Timer { Interval = 35 };
                pollTimer.Tick += OnPoll;
                pollTimer.Start();
            }

            void OnSessionEnding(object sender, SessionEndingEventArgs e)
            {
                SetIcons(true);
            }

            void SetIcons(bool visible)
            {
                IntPtr lv = FindIconListView();
                if (lv != IntPtr.Zero)
                {
                    bool cur = IsWindowVisible(lv);
                    if (cur != visible) ShowWindow(lv, visible ? SW_SHOW : SW_HIDE);
                }
                if (iconsShown != visible)
                {
                    iconsShown = visible;
                    tray.Icon = visible ? iconShown : iconHidden;
                }
            }

            void ToggleNow()
            {
                if (iconsShown) SetIcons(false);
                else
                {
                    SetIcons(true);
                    lastDesktopActivity = DateTime.UtcNow;
                }
            }

            void OnPoll(object sender, EventArgs e)
            {
                if (paused) return;

                bool down = ((GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0) ||
                            ((GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0);
                POINT pt;
                GetCursorPos(out pt);

                if (down && !prevDown)
                {
                    IntPtr hit = WindowFromPoint(pt);
                    if (IsDesktopWindow(hit))
                    {
                        SetIcons(true);
                        lastDesktopActivity = DateTime.UtcNow;
                    }
                }
                prevDown = down;

                if (iconsShown)
                {
                    if (IsContextMenuOpen())
                    {
                        lastDesktopActivity = DateTime.UtcNow;
                    }
                    else if (pt.X != lastPt.X || pt.Y != lastPt.Y)
                    {
                        IntPtr hit = WindowFromPoint(pt);
                        if (IsDesktopWindow(hit))
                            lastDesktopActivity = DateTime.UtcNow;
                    }

                    if ((DateTime.UtcNow - lastDesktopActivity).TotalSeconds >= hideSeconds)
                        SetIcons(false);
                }
                else
                {
                    IntPtr lv = FindIconListView();
                    if (lv != IntPtr.Zero && IsWindowVisible(lv))
                        ShowWindow(lv, SW_HIDE);
                }
                lastPt = pt;
            }

            void Cleanup()
            {
                SystemEvents.SessionEnding -= OnSessionEnding;
                pollTimer.Stop();
                SetIcons(true);
                tray.Visible = false;
                tray.Dispose();
                iconShown.Dispose();
                iconHidden.Dispose();
                if (hIconShown != IntPtr.Zero) DestroyIcon(hIconShown);
                if (hIconHidden != IntPtr.Zero) DestroyIcon(hIconHidden);
            }

            void ExitClean()
            {
                Cleanup();
                ExitThread();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Cleanup();
                base.Dispose(disposing);
            }
        }
    }
}
