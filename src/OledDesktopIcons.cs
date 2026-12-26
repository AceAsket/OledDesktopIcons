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
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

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
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWA_BORDER_COLOR = 34;
        const int DWMWCP_ROUND = 2;
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ExplorerAdvPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string PersonalizePath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        const string AppName = "OledDesktopIcons";
        const string AppVer = "1.3.0";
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

        static bool ApplyWin11Surface(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return false;
            int useDark = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
            int corner = DWMWCP_ROUND;
            int hrCorner = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
            // COLORREF is 0x00BBGGRR
            int borderColor = dark ? 0x004A3830 : 0x00E4D8D0;
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
            return hrCorner == 0;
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
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            var path = new GraphicsPath();
            if (d <= 0.5f) { path.AddRectangle(r); return path; }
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

        class FluentMenuRenderer : ToolStripProfessionalRenderer
        {
            readonly bool dark;
            public bool NativeRoundedBorder;

            readonly Color bgColor;
            readonly Color hoverBg;
            readonly Color hoverStroke;
            readonly Color exitHoverBg;
            readonly Color exitHoverStroke;
            readonly Color borderCol;
            readonly Color sepCol;
            readonly Color textCol;
            readonly Color textHoverCol;
            readonly Color headerCol;
            readonly Color exitTextCol;
            readonly Color exitHoverTextCol;
            readonly Color arrowCol;
            readonly Color checkFill;
            readonly Color checkStroke;
            readonly Color checkGlyph;
            readonly Color accentBar;

            public FluentMenuRenderer(bool isDark)
            {
                dark = isDark;
                RoundedEdges = false;
                if (dark)
                {
                    bgColor = Color.FromArgb(21, 23, 31);
                    hoverBg = Color.FromArgb(37, 43, 60);
                    hoverStroke = Color.FromArgb(62, 74, 104);
                    exitHoverBg = Color.FromArgb(62, 28, 36);
                    exitHoverStroke = Color.FromArgb(128, 52, 68);
                    borderCol = Color.FromArgb(48, 56, 74);
                    sepCol = Color.FromArgb(42, 48, 66);
                    textCol = Color.FromArgb(232, 237, 248);
                    textHoverCol = Color.White;
                    headerCol = Color.FromArgb(128, 142, 174);
                    exitTextCol = Color.FromArgb(235, 168, 178);
                    exitHoverTextCol = Color.FromArgb(255, 198, 206);
                    arrowCol = Color.FromArgb(156, 172, 204);
                    checkFill = Color.FromArgb(18, 66, 88);
                    checkStroke = Color.FromArgb(0, 212, 255);
                    checkGlyph = Color.FromArgb(150, 244, 255);
                    accentBar = Color.FromArgb(0, 214, 255);
                }
                else
                {
                    bgColor = Color.FromArgb(248, 250, 253);
                    hoverBg = Color.FromArgb(230, 238, 250);
                    hoverStroke = Color.FromArgb(196, 212, 236);
                    exitHoverBg = Color.FromArgb(252, 232, 236);
                    exitHoverStroke = Color.FromArgb(235, 186, 196);
                    borderCol = Color.FromArgb(208, 216, 230);
                    sepCol = Color.FromArgb(222, 228, 238);
                    textCol = Color.FromArgb(26, 30, 42);
                    textHoverCol = Color.FromArgb(12, 16, 28);
                    headerCol = Color.FromArgb(110, 122, 148);
                    exitTextCol = Color.FromArgb(172, 46, 62);
                    exitHoverTextCol = Color.FromArgb(148, 28, 44);
                    arrowCol = Color.FromArgb(100, 114, 140);
                    checkFill = Color.FromArgb(216, 240, 252);
                    checkStroke = Color.FromArgb(0, 138, 204);
                    checkGlyph = Color.FromArgb(0, 112, 176);
                    accentBar = Color.FromArgb(0, 142, 214);
                }
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var br = new SolidBrush(bgColor))
                    e.Graphics.FillRectangle(br, e.AffectedBounds);
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
            {
                using (var br = new SolidBrush(bgColor))
                    e.Graphics.FillRectangle(br, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                // On Win11 DWM already renders the crisp rounded 1px border matching DWMWA_BORDER_COLOR
                if (NativeRoundedBorder) return;
                var r = e.AffectedBounds;
                using (var pen = new Pen(borderCol, 1f))
                    e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                float s = e.Graphics.DpiX / 96f;
                int inset = (int)Math.Round(12f * s);
                int y = e.Item.Height / 2;
                using (var pen = new Pen(sepCol, 1f))
                    e.Graphics.DrawLine(pen, inset, y, e.Item.Width - inset, y);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Enabled) return;
                if (!e.Item.Selected && !e.Item.Pressed) return;

                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float s = g.DpiX / 96f;

                bool isExit = (e.Item.Tag as string) == "exit";
                var pill = new RectangleF(5f * s, 2f * s, e.Item.Width - 10f * s, e.Item.Height - 4f * s);

                using (var path = RoundedRect(pill, 6f * s))
                using (var br = new SolidBrush(isExit ? exitHoverBg : hoverBg))
                using (var pen = new Pen(isExit ? exitHoverStroke : hoverStroke, 1f))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pen, path);
                }

                // Subtle glowing left indicator pill on hover (Win11 Fluent style)
                if (!isExit)
                {
                    float barH = pill.Height * 0.46f;
                    float barY = pill.Y + (pill.Height - barH) * 0.5f;
                    var barRect = new RectangleF(pill.X + 2.2f * s, barY, 2.6f * s, barH);
                    using (var bpath = RoundedRect(barRect, 1.3f * s))
                    using (var bbr = new SolidBrush(accentBar))
                        g.FillPath(bbr, bpath);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                string tag = e.Item.Tag as string;
                if (tag == "header")
                    e.TextColor = headerCol;
                else if (tag == "exit")
                    e.TextColor = e.Item.Selected ? exitHoverTextCol : exitTextCol;
                else
                    e.TextColor = e.Item.Selected ? textHoverCol : textCol;

                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float s = g.DpiX / 96f;
                var r = e.ArrowRectangle;
                float cx = r.X + r.Width * 0.52f;
                float cy = r.Y + r.Height * 0.5f;
                float sz = 3.2f * s;

                using (var pen = new Pen(e.Item.Selected ? textHoverCol : arrowCol, 1.6f * s))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[]
                    {
                        new PointF(cx - sz * 0.45f, cy - sz),
                        new PointF(cx + sz * 0.55f, cy),
                        new PointF(cx - sz * 0.45f, cy + sz)
                    });
                }
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float s = g.DpiX / 96f;
                var r = e.ImageRectangle;
                float boxSz = Math.Min(r.Width, r.Height) - 2f * s;
                float bx = r.X + (r.Width - boxSz) * 0.5f + 2f * s;
                float by = r.Y + (r.Height - boxSz) * 0.5f;
                var box = new RectangleF(bx, by, boxSz, boxSz);

                using (var path = RoundedRect(box, 4.5f * s))
                using (var br = new SolidBrush(checkFill))
                using (var pen = new Pen(checkStroke, 1.25f * s))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pen, path);
                }

                float cx = box.X + box.Width * 0.5f;
                float cy = box.Y + box.Height * 0.5f;
                using (var cpen = new Pen(checkGlyph, 1.85f * s))
                {
                    cpen.StartCap = LineCap.Round;
                    cpen.EndCap = LineCap.Round;
                    cpen.LineJoin = LineJoin.Round;
                    g.DrawLines(cpen, new[]
                    {
                        new PointF(cx - 3.6f * s, cy + 0.2f * s),
                        new PointF(cx - 1.0f * s, cy + 2.8f * s),
                        new PointF(cx + 3.8f * s, cy - 2.6f * s)
                    });
                }
            }

            protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
            {
                // Draw subtle vector glyph for header / toggle / delay / exit items
                string tag = e.Item.Tag as string;
                if (tag == null) { base.OnRenderItemImage(e); return; }

                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float s = g.DpiX / 96f;
                var r = e.ImageRectangle;
                float cx = r.X + r.Width * 0.5f + 2f * s;
                float cy = r.Y + r.Height * 0.5f;

                if (tag == "toggle")
                {
                    float u = 4.6f * s;
                    Color c = e.Item.Selected ? accentBar : arrowCol;
                    using (var pen = new Pen(c, 1.5f * s))
                    {
                        g.DrawRectangle(pen, cx - u, cy - u, u * 0.8f, u * 0.8f);
                        g.DrawRectangle(pen, cx + u * 0.2f, cy - u, u * 0.8f, u * 0.8f);
                        g.DrawRectangle(pen, cx - u, cy + u * 0.2f, u * 0.8f, u * 0.8f);
                        g.DrawRectangle(pen, cx + u * 0.2f, cy + u * 0.2f, u * 0.8f, u * 0.8f);
                    }
                }
                else if (tag == "delay")
                {
                    float rad = 5.6f * s;
                    Color c = e.Item.Selected ? accentBar : arrowCol;
                    using (var pen = new Pen(c, 1.5f * s))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2f, rad * 2f);
                        g.DrawLine(pen, cx, cy, cx, cy - rad * 0.55f);
                        g.DrawLine(pen, cx, cy, cx + rad * 0.45f, cy + rad * 0.15f);
                    }
                }
                else if (tag == "exit")
                {
                    float u = 4.2f * s;
                    Color c = e.Item.Selected ? exitHoverTextCol : exitTextCol;
                    using (var pen = new Pen(c, 1.6f * s))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, cx - u, cy - u, cx + u, cy + u);
                        g.DrawLine(pen, cx + u, cy - u, cx - u, cy + u);
                    }
                }
                else if (tag == "header")
                {
                    float rad = 4.0f * s;
                    using (var br = new LinearGradientBrush(
                        new PointF(cx - rad, cy - rad), new PointF(cx + rad, cy + rad),
                        Color.FromArgb(0, 230, 255), Color.FromArgb(148, 92, 255)))
                    {
                        g.FillEllipse(br, cx - rad, cy - rad, rad * 2f, rad * 2f);
                    }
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
                dlg.Text = ru ? "Интервал автоскрытия" : "Custom auto-hide delay";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterScreen;
                dlg.TopMost = true;
                dlg.AutoScaleMode = AutoScaleMode.Dpi;
                dlg.ClientSize = new Size(340, 178);
                dlg.Font = new Font("Segoe UI", 9.5f);
                if (appIcon != null) dlg.Icon = appIcon;

                Color bg = dark ? Color.FromArgb(20, 22, 30) : Color.FromArgb(248, 250, 253);
                Color fg = dark ? Color.FromArgb(238, 242, 252) : Color.FromArgb(24, 28, 40);
                Color subFg = dark ? Color.FromArgb(142, 158, 190) : Color.FromArgb(100, 112, 138);
                Color ctrlBg = dark ? Color.FromArgb(32, 36, 50) : Color.White;
                Color ctrlBorder = dark ? Color.FromArgb(60, 70, 96) : Color.FromArgb(200, 210, 226);
                Color accentBg = dark ? Color.FromArgb(0, 152, 218) : Color.FromArgb(0, 128, 204);

                dlg.BackColor = bg;
                dlg.ForeColor = fg;
                dlg.HandleCreated += (s, e) => ApplyWin11Surface(dlg.Handle, dark);

                var lbl = new Label
                {
                    Text = ru ? "Скрывать значки через (1–3600 сек):" : "Hide icons after (1–3600 seconds):",
                    Left = 20,
                    Top = 18,
                    AutoSize = true,
                    ForeColor = fg
                };

                var num = new NumericUpDown
                {
                    Left = 20,
                    Top = 46,
                    Width = 112,
                    Minimum = 1,
                    Maximum = 3600,
                    Value = Math.Max(1, Math.Min(3600, currentSeconds)),
                    BackColor = ctrlBg,
                    ForeColor = fg
                };

                var preview = new Label
                {
                    Left = 142,
                    Top = 50,
                    AutoSize = true,
                    ForeColor = subFg,
                    Text = "= " + FormatDuration((int)num.Value, ru)
                };
                num.ValueChanged += (s, e) => preview.Text = "= " + FormatDuration((int)num.Value, ru);

                // Quick-pick pills
                int[] quick = new[] { 3, 5, 15, 60, 300 };
                int qx = 20;
                for (int i = 0; i < quick.Length; i++)
                {
                    int qv = quick[i];
                    var qb = new Button
                    {
                        Text = FormatDuration(qv, ru),
                        Left = qx,
                        Top = 84,
                        Width = 56,
                        Height = 26,
                        FlatStyle = FlatStyle.Flat,
                        Font = new Font("Segoe UI", 8.5f),
                        BackColor = ctrlBg,
                        ForeColor = subFg,
                        Cursor = Cursors.Hand
                    };
                    qb.FlatAppearance.BorderColor = ctrlBorder;
                    qb.FlatAppearance.BorderSize = 1;
                    qb.Click += (s, e) => num.Value = qv;
                    dlg.Controls.Add(qb);
                    qx += 61;
                }

                var okBtn = new Button
                {
                    Text = ru ? "Сохранить" : "Save",
                    DialogResult = DialogResult.OK,
                    Left = 136,
                    Top = 128,
                    Width = 94,
                    Height = 32,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = accentBg,
                    ForeColor = Color.White,
                    Cursor = Cursors.Hand
                };
                okBtn.FlatAppearance.BorderSize = 0;

                var cancelBtn = new Button
                {
                    Text = ru ? "Отмена" : "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Left = 236,
                    Top = 128,
                    Width = 84,
                    Height = 32,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = ctrlBg,
                    ForeColor = fg,
                    Cursor = Cursors.Hand
                };
                cancelBtn.FlatAppearance.BorderColor = ctrlBorder;
                cancelBtn.FlatAppearance.BorderSize = 1;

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
            readonly Bitmap dummyGlyph;
            readonly UserSettings settings;
            readonly bool ru;
            readonly bool dark;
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

            static void StyleDropDown(ToolStripDropDown dd, FluentMenuRenderer renderer, bool isDark)
            {
                dd.Renderer = renderer;
                dd.Padding = new Padding(4, 6, 4, 6);
                dd.DropShadowEnabled = true;
                dd.Font = new Font("Segoe UI", 9.5f);
                dd.HandleCreated += (s, e) =>
                {
                    if (ApplyWin11Surface(dd.Handle, isDark))
                        renderer.NativeRoundedBorder = true;
                };
            }

            static void StyleItem(ToolStripMenuItem item)
            {
                item.Padding = new Padding(4, 5, 14, 5);
                item.Margin = new Padding(0, 1, 0, 1);
            }

            public TrayApp()
            {
                ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase);
                dark = IsDarkTheme();
                settings = UserSettings.Load();
                ReconcileAutostartPath();

                iconShown = BuildTrayIcon(true, out hIconShown);
                iconHidden = BuildTrayIcon(false, out hIconHidden);
                dummyGlyph = new Bitmap(16, 16);

                var renderer = new FluentMenuRenderer(dark);
                var menu = new ContextMenuStrip();
                StyleDropDown(menu, renderer, dark);

                var headerItem = new ToolStripMenuItem(AppName + "  v" + AppVer)
                {
                    Enabled = false,
                    Tag = "header",
                    Image = dummyGlyph,
                    Font = new Font("Segoe UI Semibold", 8.75f),
                    Padding = new Padding(4, 4, 14, 4)
                };

                var toggleItem = new ToolStripMenuItem(ru ? "Показать / скрыть значки" : "Show / hide icons")
                {
                    Tag = "toggle",
                    Image = dummyGlyph
                };
                StyleItem(toggleItem);
                toggleItem.Click += (s, e) => ToggleNow();

                delayMenu = new ToolStripMenuItem { Tag = "delay", Image = dummyGlyph };
                StyleItem(delayMenu);
                StyleDropDown(delayMenu.DropDown, renderer, dark);

                presetItems = new ToolStripMenuItem[PresetSeconds.Length];
                for (int i = 0; i < PresetSeconds.Length; i++)
                {
                    int sVal = PresetSeconds[i];
                    var it = new ToolStripMenuItem(FormatDuration(sVal, ru)) { Tag = sVal };
                    StyleItem(it);
                    it.Click += (s, e) => ApplyHideSeconds(sVal);
                    presetItems[i] = it;
                    delayMenu.DropDownItems.Add(it);
                }

                delayMenu.DropDownItems.Add(new ToolStripSeparator());
                customDelayItem = new ToolStripMenuItem();
                StyleItem(customDelayItem);
                customDelayItem.Click += (s, e) => OpenCustomInterval();
                delayMenu.DropDownItems.Add(customDelayItem);
                RefreshDelayMenu();

                var hideOnAppItem = new ToolStripMenuItem(ru ? "Скрывать при клике в окно" : "Hide when clicking another app")
                {
                    CheckOnClick = true,
                    Checked = settings.HideOnAppClick
                };
                StyleItem(hideOnAppItem);
                hideOnAppItem.CheckedChanged += (s, e) =>
                {
                    settings.HideOnAppClick = hideOnAppItem.Checked;
                    settings.Save();
                };

                var winDItem = new ToolStripMenuItem(ru ? "Показывать по Win + D" : "Show on Win + D")
                {
                    CheckOnClick = true,
                    Checked = settings.ShowOnWinD
                };
                StyleItem(winDItem);
                winDItem.CheckedChanged += (s, e) =>
                {
                    settings.ShowOnWinD = winDItem.Checked;
                    settings.Save();
                };

                var pauseItem = new ToolStripMenuItem(ru ? "Пауза (всегда показывать)" : "Pause (keep visible)")
                {
                    CheckOnClick = true
                };
                StyleItem(pauseItem);
                pauseItem.CheckedChanged += (s, e) =>
                {
                    paused = pauseItem.Checked;
                    if (paused) SetIcons(true);
                    else lastDesktopActivity = DateTime.UtcNow;
                };

                var autostartItem = new ToolStripMenuItem(ru ? "Автозапуск с Windows" : "Start with Windows")
                {
                    CheckOnClick = true,
                    Checked = IsAutostartEnabled()
                };
                StyleItem(autostartItem);
                autostartItem.CheckedChanged += (s, e) => SetAutostartEnabled(autostartItem.Checked);

                var exitItem = new ToolStripMenuItem(ru ? "Выход (вернуть значки)" : "Exit (restore icons)")
                {
                    Tag = "exit",
                    Image = dummyGlyph
                };
                StyleItem(exitItem);
                exitItem.Click += (s, e) => ExitClean();

                menu.Items.Add(headerItem);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(toggleItem);
                menu.Items.Add(delayMenu);
                menu.Items.Add(new ToolStripSeparator());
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
                dummyGlyph.Dispose();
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
