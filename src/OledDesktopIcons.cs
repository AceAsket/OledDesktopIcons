using System;
using System.Diagnostics;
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
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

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
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        const int SW_HIDE = 0;
        const int SW_SHOW = 5;
        const int VK_LBUTTON = 0x01;
        const int VK_RBUTTON = 0x02;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ExplorerAdvPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string PersonalizePath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        const string AppName = "OledDesktopIcons";
        static readonly int[] PresetSeconds = new[] { 3, 5, 10, 20, 30 };

        static readonly uint SelfPid = (uint)Process.GetCurrentProcess().Id;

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

        static bool IsOwnProcessWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            return pid == SelfPid;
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

        static bool IsRenamingDesktopIcon(IntPtr lv)
        {
            if (lv == IntPtr.Zero) return false;
            IntPtr edit = FindWindowEx(lv, IntPtr.Zero, "Edit", null);
            return edit != IntPtr.Zero && IsWindowVisible(edit);
        }

        static uint GetLastInputTick()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            return GetLastInputInfo(ref info) ? info.dwTime : 0;
        }

        static bool AreIconsDisabledByWindows()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(ExplorerAdvPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue("HideIcons");
                    return val is int && (int)val != 0;
                }
            }
            catch { return false; }
        }

        static bool IsDarkTheme()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(PersonalizePath, false))
                {
                    if (key == null) return true;
                    object val = key.GetValue("AppsUseLightTheme");
                    return val is int && (int)val == 0;
                }
            }
            catch { return true; }
        }

        static string FormatDuration(int sec, bool ru)
        {
            if (sec < 60) return ru ? (sec + " сек") : (sec + " sec");
            int m = sec / 60;
            int s = sec % 60;
            if (s == 0) return ru ? (m + " мин") : (m + " min");
            return ru ? (m + " мин " + s + " сек") : (m + "m " + s + "s");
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

        class DarkColorTable : ProfessionalColorTable
        {
            static readonly Color Bg = Color.FromArgb(24, 26, 34);
            static readonly Color Hover = Color.FromArgb(44, 50, 68);
            static readonly Color Border = Color.FromArgb(54, 60, 82);
            static readonly Color Accent = Color.FromArgb(0, 200, 240);

            public override Color ToolStripDropDownBackground { get { return Bg; } }
            public override Color ImageMarginGradientBegin { get { return Bg; } }
            public override Color ImageMarginGradientMiddle { get { return Bg; } }
            public override Color ImageMarginGradientEnd { get { return Bg; } }
            public override Color MenuBorder { get { return Border; } }
            public override Color MenuItemBorder { get { return Hover; } }
            public override Color MenuItemSelected { get { return Hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
            public override Color MenuItemPressedGradientBegin { get { return Hover; } }
            public override Color MenuItemPressedGradientEnd { get { return Hover; } }
            public override Color SeparatorDark { get { return Border; } }
            public override Color SeparatorLight { get { return Bg; } }
            public override Color CheckBackground { get { return Color.FromArgb(30, 58, 74); } }
            public override Color CheckSelectedBackground { get { return Color.FromArgb(38, 72, 92); } }
            public override Color CheckPressedBackground { get { return Accent; } }
        }

        class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkColorTable()) { RoundedEdges = false; }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = Color.FromArgb(240, 244, 252);
                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = Color.FromArgb(180, 192, 218);
                base.OnRenderArrow(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = e.ImageRectangle;
                using (var bg = new SolidBrush(Color.FromArgb(24, 68, 92)))
                using (var penBg = new Pen(Color.FromArgb(0, 210, 255), 1.2f))
                using (var path = RoundedRect(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 4f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(penBg, path);
                }
                using (var checkPen = new Pen(Color.FromArgb(120, 240, 255), 2f))
                {
                    checkPen.StartCap = LineCap.Round;
                    checkPen.EndCap = LineCap.Round;
                    float cx = r.X + r.Width * 0.5f;
                    float cy = r.Y + r.Height * 0.5f;
                    g.DrawLines(checkPen, new[]
                    {
                        new PointF(cx - 4.2f, cy + 0.2f),
                        new PointF(cx - 1.2f, cy + 3.2f),
                        new PointF(cx + 4.4f, cy - 3.0f)
                    });
                }
            }
        }

        class UserSettings
        {
            public int HideSeconds = 5;
            public bool HideOnAppClick = true;
            public bool ShowOnWinD = false;

            static string SettingsPath()
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
                return Path.Combine(dir, "settings.ini");
            }

            public static UserSettings Load()
            {
                var s = new UserSettings();
                try
                {
                    string path = SettingsPath();
                    if (!File.Exists(path)) return s;
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        string line = raw.Trim();
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                        string v = line.Substring(eq + 1).Trim();
                        int iv;
                        if (k == "hide_seconds" && int.TryParse(v, out iv) && iv >= 1 && iv <= 3600)
                            s.HideSeconds = iv;
                        else if (k == "hide_on_app_click")
                            s.HideOnAppClick = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                        else if (k == "show_on_win_d")
                            s.ShowOnWinD = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                }
                catch { }
                return s;
            }

            public void Save()
            {
                try
                {
                    string path = SettingsPath();
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var sb = new StringBuilder();
                    sb.AppendLine("hide_seconds=" + HideSeconds);
                    sb.AppendLine("hide_on_app_click=" + (HideOnAppClick ? "1" : "0"));
                    sb.AppendLine("show_on_win_d=" + (ShowOnWinD ? "1" : "0"));
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                }
                catch { }
            }
        }

        static int? ShowCustomIntervalDialog(int currentSeconds, bool ru, Icon appIcon)
        {
            bool dark = IsDarkTheme();
            using (var dlg = new Form())
            {
                dlg.Text = ru ? "Свой интервал скрытия" : "Custom auto-hide delay";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterScreen;
                dlg.TopMost = true;
                dlg.AutoScaleMode = AutoScaleMode.Dpi;
                dlg.ClientSize = new Size(310, 140);
                dlg.Font = new Font("Segoe UI", 9.5f);
                if (appIcon != null) dlg.Icon = appIcon;

                Color bg = dark ? Color.FromArgb(20, 22, 30) : SystemColors.Control;
                Color fg = dark ? Color.FromArgb(240, 244, 252) : SystemColors.ControlText;
                Color subFg = dark ? Color.FromArgb(148, 162, 190) : SystemColors.GrayText;
                Color ctrlBg = dark ? Color.FromArgb(32, 36, 48) : SystemColors.Window;
                Color accentBg = dark ? Color.FromArgb(0, 148, 214) : SystemColors.Highlight;

                dlg.BackColor = bg;
                dlg.ForeColor = fg;

                if (dark)
                {
                    dlg.HandleCreated += (s, e) =>
                    {
                        int useDark = 1;
                        DwmSetWindowAttribute(dlg.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
                    };
                }

                var lbl = new Label
                {
                    Text = ru ? "Скрывать значки через (1–3600 сек):" : "Hide icons after (1–3600 seconds):",
                    Left = 18,
                    Top = 16,
                    AutoSize = true,
                    ForeColor = fg
                };

                var num = new NumericUpDown
                {
                    Left = 18,
                    Top = 44,
                    Width = 110,
                    Minimum = 1,
                    Maximum = 3600,
                    Value = Math.Max(1, Math.Min(3600, currentSeconds)),
                    BackColor = ctrlBg,
                    ForeColor = fg
                };

                var preview = new Label
                {
                    Left = 138,
                    Top = 48,
                    AutoSize = true,
                    ForeColor = subFg,
                    Text = "= " + FormatDuration((int)num.Value, ru)
                };
                num.ValueChanged += (s, e) => preview.Text = "= " + FormatDuration((int)num.Value, ru);

                var okBtn = new Button
                {
                    Text = "OK",
                    DialogResult = DialogResult.OK,
                    Left = 118,
                    Top = 92,
                    Width = 84,
                    Height = 32,
                    FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard,
                    BackColor = dark ? accentBg : SystemColors.Control,
                    ForeColor = dark ? Color.White : SystemColors.ControlText
                };
                if (dark) okBtn.FlatAppearance.BorderSize = 0;

                var cancelBtn = new Button
                {
                    Text = ru ? "Отмена" : "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Left = 208,
                    Top = 92,
                    Width = 84,
                    Height = 32,
                    FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard,
                    BackColor = dark ? ctrlBg : SystemColors.Control,
                    ForeColor = fg
                };
                if (dark)
                {
                    cancelBtn.FlatAppearance.BorderColor = Color.FromArgb(64, 72, 96);
                    cancelBtn.FlatAppearance.BorderSize = 1;
                }

                dlg.Controls.AddRange(new Control[] { lbl, num, preview, okBtn, cancelBtn });
                dlg.AcceptButton = okBtn;
                dlg.CancelButton = cancelBtn;
                dlg.Shown += (s, e) => { num.Focus(); num.Select(0, num.Text.Length); };

                return dlg.ShowDialog() == DialogResult.OK ? (int?)((int)num.Value) : null;
            }
        }

        static string ExpectedAutostartCmd()
        {
            return "\"" + Application.ExecutablePath + "\"";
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

        static void ReconcileAutostartPath()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    object val = key.GetValue(AppName);
                    if (val == null) return;
                    string cur = val.ToString();
                    string expected = ExpectedAutostartCmd();
                    if (!string.IsNullOrEmpty(cur) && !cur.Equals(expected, StringComparison.OrdinalIgnoreCase))
                        key.SetValue(AppName, expected, RegistryValueKind.String);
                }
            }
            catch { }
        }

        static void SetAutostartEnabled(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(AppName, ExpectedAutostartCmd(), RegistryValueKind.String);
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
            readonly UserSettings settings;
            readonly bool ru;
            readonly ToolStripMenuItem delayMenu;
            readonly ToolStripMenuItem customDelayItem;
            readonly ToolStripMenuItem[] presetItems;
            bool paused = false;
            bool iconsShown = false;
            bool prevDown = false;
            bool prevDesktopFg = false;
            bool dialogOpen = false;
            uint prevInputTick = 0;
            DateTime lastDesktopActivity = DateTime.MinValue;
            POINT lastPt;

            public TrayApp()
            {
                ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase);
                settings = UserSettings.Load();
                ReconcileAutostartPath();

                iconShown = BuildTrayIcon(true, out hIconShown);
                iconHidden = BuildTrayIcon(false, out hIconHidden);

                var menu = new ContextMenuStrip();
                menu.Font = new Font("Segoe UI", 9.5f);
                if (IsDarkTheme())
                {
                    menu.Renderer = new DarkMenuRenderer();
                    menu.BackColor = Color.FromArgb(24, 26, 34);
                    menu.ForeColor = Color.FromArgb(240, 244, 252);
                }

                var toggleItem = new ToolStripMenuItem(ru ? "Показать / скрыть значки" : "Show / hide icons");
                toggleItem.Click += (s, e) => ToggleNow();

                delayMenu = new ToolStripMenuItem();
                presetItems = new ToolStripMenuItem[PresetSeconds.Length];
                for (int i = 0; i < PresetSeconds.Length; i++)
                {
                    int sVal = PresetSeconds[i];
                    var it = new ToolStripMenuItem(FormatDuration(sVal, ru));
                    it.Tag = sVal;
                    it.Click += (s, e) => ApplyHideSeconds(sVal);
                    presetItems[i] = it;
                    delayMenu.DropDownItems.Add(it);
                }

                delayMenu.DropDownItems.Add(new ToolStripSeparator());
                customDelayItem = new ToolStripMenuItem();
                customDelayItem.Click += (s, e) => OpenCustomInterval();
                delayMenu.DropDownItems.Add(customDelayItem);
                RefreshDelayMenu();

                var hideOnAppItem = new ToolStripMenuItem(ru ? "Скрывать при клике в окно" : "Hide when clicking another app");
                hideOnAppItem.CheckOnClick = true;
                hideOnAppItem.Checked = settings.HideOnAppClick;
                hideOnAppItem.CheckedChanged += (s, e) =>
                {
                    settings.HideOnAppClick = hideOnAppItem.Checked;
                    settings.Save();
                };

                var winDItem = new ToolStripMenuItem(ru ? "Показывать по Win + D" : "Show on Win + D");
                winDItem.CheckOnClick = true;
                winDItem.Checked = settings.ShowOnWinD;
                winDItem.CheckedChanged += (s, e) =>
                {
                    settings.ShowOnWinD = winDItem.Checked;
                    settings.Save();
                };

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
                menu.Items.Add(hideOnAppItem);
                menu.Items.Add(winDItem);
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

                GetAsyncKeyState(VK_LBUTTON);
                GetAsyncKeyState(VK_RBUTTON);
                prevDesktopFg = IsDesktopWindow(GetForegroundWindow());
                prevInputTick = GetLastInputTick();
                GetCursorPos(out lastPt);

                SetIcons(false);

                pollTimer = new System.Windows.Forms.Timer { Interval = 20 };
                pollTimer.Tick += OnPoll;
                pollTimer.Start();
            }

            void RefreshDelayMenu()
            {
                delayMenu.Text = (ru ? "Скрывать через" : "Auto-hide delay") + " (" + FormatDuration(settings.HideSeconds, ru) + ")";
                bool isPreset = false;
                for (int i = 0; i < presetItems.Length; i++)
                {
                    bool match = ((int)presetItems[i].Tag == settings.HideSeconds);
                    presetItems[i].Checked = match;
                    if (match) isPreset = true;
                }
                customDelayItem.Checked = !isPreset;
                customDelayItem.Text = isPreset
                    ? (ru ? "Свой интервал…" : "Custom…")
                    : ((ru ? "Свой интервал (" : "Custom (") + FormatDuration(settings.HideSeconds, ru) + ")…");
            }

            void ApplyHideSeconds(int sec)
            {
                settings.HideSeconds = sec;
                settings.Save();
                RefreshDelayMenu();
            }

            void OpenCustomInterval()
            {
                if (dialogOpen) return;
                dialogOpen = true;
                try
                {
                    Icon appIcon = null;
                    try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
                    using (appIcon)
                    {
                        int? picked = ShowCustomIntervalDialog(settings.HideSeconds, ru, appIcon ?? iconShown);
                        if (picked.HasValue)
                            ApplyHideSeconds(picked.Value);
                    }
                }
                finally
                {
                    dialogOpen = false;
                    // Drain clicks made inside the dialog
                    GetAsyncKeyState(VK_LBUTTON);
                    GetAsyncKeyState(VK_RBUTTON);
                    prevDown = false;
                }
            }

            void OnSessionEnding(object sender, SessionEndingEventArgs e)
            {
                SetIcons(true);
            }

            void SetIcons(bool visible)
            {
                if (visible && AreIconsDisabledByWindows()) return;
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
                if (paused || dialogOpen) return;

                short lState = GetAsyncKeyState(VK_LBUTTON);
                short rState = GetAsyncKeyState(VK_RBUTTON);
                bool down = ((lState & 0x8000) != 0) || ((rState & 0x8000) != 0);
                bool tapped = ((lState & 0x0001) != 0) || ((rState & 0x0001) != 0);
                bool freshClick = (down && !prevDown) || (!prevDown && tapped);

                POINT pt;
                GetCursorPos(out pt);
                IntPtr fg = GetForegroundWindow();
                bool curDesktopFg = IsDesktopWindow(fg);
                uint inputTick = GetLastInputTick();

                if (freshClick)
                {
                    IntPtr hit = WindowFromPoint(pt);
                    if (IsDesktopWindow(hit))
                    {
                        SetIcons(true);
                        lastDesktopActivity = DateTime.UtcNow;
                    }
                    else if (iconsShown && settings.HideOnAppClick && !IsContextMenuOpen() && !IsOwnProcessWindow(hit))
                    {
                        IntPtr lv = FindIconListView();
                        if (!IsRenamingDesktopIcon(lv))
                            SetIcons(false);
                    }
                }
                else if (settings.ShowOnWinD && !prevDesktopFg && curDesktopFg && !iconsShown)
                {
                    SetIcons(true);
                    lastDesktopActivity = DateTime.UtcNow;
                }

                prevDown = down;
                prevDesktopFg = curDesktopFg;

                if (iconsShown)
                {
                    IntPtr lv = FindIconListView();
                    bool keepAlive = false;

                    if (IsContextMenuOpen() || IsRenamingDesktopIcon(lv))
                    {
                        keepAlive = true;
                    }
                    else if (down && IsDesktopWindow(WindowFromPoint(pt)))
                    {
                        keepAlive = true;
                    }
                    else if (curDesktopFg && inputTick != prevInputTick)
                    {
                        keepAlive = true;
                    }
                    else if (pt.X != lastPt.X || pt.Y != lastPt.Y)
                    {
                        if (IsDesktopWindow(WindowFromPoint(pt)))
                            keepAlive = true;
                    }

                    if (keepAlive)
                        lastDesktopActivity = DateTime.UtcNow;
                    else if ((DateTime.UtcNow - lastDesktopActivity).TotalSeconds >= settings.HideSeconds)
                        SetIcons(false);
                }
                else
                {
                    IntPtr lv = FindIconListView();
                    if (lv != IntPtr.Zero && IsWindowVisible(lv))
                        ShowWindow(lv, SW_HIDE);
                }

                prevInputTick = inputTick;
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
