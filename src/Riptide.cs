// Riptide - a dark, no-console launcher and settings editor for LarpCity (Larp).
// Single file, C# 5, builds with the csc.exe that ships with Windows (.NET Framework 4.x): see build.ps1.
//
// It edits two files in the Larp folder, changing only the lines you change:
//   options.ini                 frame-rate cap and stream budget (read by bin\launch.ps1 at each launch)
//   data\7952987A\settings.ini  graphics settings (the same ones as the in-game F10 menu)
// The game is started through Larp's own bin\launch.ps1 with no console window, so its behaviour
// stays exactly the upstream one.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: AssemblyTitle("Riptide")]
[assembly: AssemblyProduct("Riptide")]
[assembly: AssemblyDescription("Launcher and settings editor for LarpCity")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Riptide
{
    // ------------------------------------------------------------------ theme
    static class Theme
    {
        public static readonly Color Side = Hex("#010409");
        public static readonly Color Bg = Hex("#0d1117");
        public static readonly Color Panel = Hex("#161b22");
        public static readonly Color Raised = Hex("#21262d");
        public static readonly Color Hover = Hex("#30363d");
        public static readonly Color Border = Hex("#30363d");
        public static readonly Color Text = Hex("#e6edf3");
        public static readonly Color Muted = Hex("#8b949e");
        public static readonly Color Blue = Hex("#1f6feb");
        public static readonly Color BlueHi = Hex("#388bfd");
        public static readonly Color BlueText = Hex("#58a6ff");
        public static readonly Color BlueDim = Hex("#0c2d6b");
        public static readonly Color Green = Hex("#3fb950");
        public static readonly Color Amber = Hex("#d29922");
        public static readonly Color Red = Hex("#f85149");

        public static readonly Font Body = new Font("Segoe UI", 9.75f);
        public static readonly Font Small = new Font("Segoe UI", 8.75f);
        public static readonly Font Bold = new Font("Segoe UI Semibold", 10f);
        public static readonly Font H2 = new Font("Segoe UI Semibold", 12f);
        public static readonly Font H1 = new Font("Segoe UI Semibold", 20f);
        public static readonly Font Hero = new Font("Segoe UI Semibold", 15f);
        public static readonly Font Mono = new Font("Cascadia Mono", 9f);
        public static readonly Font Icons = MakeIconFont(13f);
        public static readonly Font IconsBig = MakeIconFont(20f);

        static Color Hex(string h) { return ColorTranslator.FromHtml(h); }

        static Font MakeIconFont(float size)
        {
            var f = new Font("Segoe Fluent Icons", size);
            if (f.Name != "Segoe Fluent Icons") f = new Font("Segoe MDL2 Assets", size);
            return f;
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    static class Glyph
    {
        public const string Play = "\uE768", Sliders = "\uE9E9", List = "\uE8FD", Save = "\uE74E",
            Tools = "\uE90F", Log = "\uE9F9", Folder = "\uE8B7", Warning = "\uE7BA", Check = "\uE73E",
            Memory = "\uEEA0", Display = "\uE7F4", Clock = "\uE823", Stop = "\uE71A", Search = "\uE721",
            Star = "\uE734", Undo = "\uE7A7", Refresh = "\uE72C", Info = "\uE946";
    }

    static class Native
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

        public static void DarkTitle(IntPtr h)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
                int caption = 0x00160401;            // #010409 as COLORREF (Windows 11)
                DwmSetWindowAttribute(h, 35, ref caption, 4);
            }
            catch { }
        }

        public static void Dark(Control c, string theme)
        {
            c.HandleCreated += delegate { try { SetWindowTheme(c.Handle, theme, null); } catch { } };
        }

        [StructLayout(LayoutKind.Sequential)]
        public class MemStatus
        {
            public uint dwLength = 64;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx([In, Out] MemStatus m);
    }

    // ------------------------------------------------------------------ data
    class Setting
    {
        public string Key, Value, Section, Name, Desc, Hint;
        public List<string> Options = new List<string>();
        public bool Free;
    }

    static class Ini
    {
        public static List<Setting> ParseSettings(string path)
        {
            var list = new List<Setting>();
            string section = "";
            var comments = new List<string>();
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var t = raw.Trim();
                if (t.Length == 0) { comments.Clear(); continue; }
                var m = Regex.Match(t, @"^\[(.+)\]$");
                if (m.Success) { section = m.Groups[1].Value; comments.Clear(); continue; }
                if (t.StartsWith(";")) { comments.Add(t.TrimStart(';').Trim()); continue; }
                m = Regex.Match(t, @"^([A-Za-z0-9_]+)\s*=\s*(.*)$");
                if (!m.Success) continue;

                var s = new Setting { Key = m.Groups[1].Value, Value = m.Groups[2].Value.Trim(), Section = section };
                string valuesLine = null;
                var desc = new List<string>();
                foreach (var c in comments)
                {
                    if (c.StartsWith("Values:")) { if (valuesLine == null) valuesLine = c; }
                    else desc.Add(c);
                }
                s.Desc = string.Join(" ", desc).Trim();
                var vm = valuesLine == null ? Match.Empty : Regex.Match(valuesLine, @"^Values:\s*(.*?)\.(\s|$)");
                if (vm.Success)
                {
                    foreach (var o0 in Regex.Split(vm.Groups[1].Value, @",\s*"))
                    {
                        var o = Regex.Replace(o0, @"\s*\(.*?\)", "").Trim();
                        if (Regex.IsMatch(o, " to |path|number")) { s.Free = true; continue; }
                        if (o.Length > 0 && !s.Options.Contains(o)) s.Options.Add(o);
                    }
                }
                else s.Free = true;
                if (!s.Options.Contains("default")) s.Options.Insert(0, "default");
                var nm = Regex.Match(s.Desc, @"^(.+?)\.(\s|$)");
                s.Name = nm.Success ? nm.Groups[1].Value : s.Key;
                s.Hint = s.Desc.Length > s.Name.Length ? s.Desc.Substring(s.Name.Length).TrimStart('.', ' ') : "";
                list.Add(s);
                comments.Clear();
            }
            return list;
        }

        public static Dictionary<string, string> ParseOptions(string path)
        {
            var o = new Dictionary<string, string> { { "frame_rate", "60" }, { "stream_budget", "default" } };
            if (!File.Exists(path)) return o;
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var t = Regex.Replace(raw, "[;#].*$", "").Trim();
                var m = Regex.Match(t, @"^(\w+)\s*=\s*(.*)$");
                if (!m.Success) continue;
                var k = m.Groups[1].Value.ToLowerInvariant();
                if (o.ContainsKey(k)) o[k] = m.Groups[2].Value.Trim().ToLowerInvariant();
            }
            return o;
        }

        public static string SetValue(string text, string key, string value)
        {
            var rx = new Regex(@"(?m)^(" + Regex.Escape(key) + @"[ \t]*=[ \t]*)[^\r\n]*(?=\r?$)");
            if (rx.IsMatch(text)) return rx.Replace(text, mm => mm.Groups[1].Value + value, 1);
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            if (text.Length > 0 && !text.EndsWith("\n")) text += nl;
            return text + key + " = " + value + nl;
        }

        public static string ReadKeep(string path, out bool bom)
        {
            var b = File.ReadAllBytes(path);
            bom = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
            int skip = bom ? 3 : 0;
            return Encoding.UTF8.GetString(b, skip, b.Length - skip);
        }

        public static void WriteKeep(string path, string text, bool bom)
        {
            File.WriteAllText(path, text, new UTF8Encoding(bom));
        }
    }

    class AppConfig
    {
        readonly string path;
        readonly Dictionary<string, string> values = new Dictionary<string, string>();
        public AppConfig(string path)
        {
            this.path = path;
            if (File.Exists(path))
                foreach (var line in File.ReadAllLines(path))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) values[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
        }
        public string Get(string k, string def) { string v; return values.TryGetValue(k, out v) ? v : def; }
        public void Set(string k, string v)
        {
            values[k] = v;
            try { File.WriteAllLines(path, values.Select(kv => kv.Key + "=" + kv.Value)); } catch { }
        }
    }

    class Model
    {
        public const string TitleId = "7952987A";
        public string LarpDir, LarpExe, OptionsIni, SettingsIni, SavesDir, LogsDir, GameDirFile, BackupRoot, PlayLog;
        public List<Setting> Settings = new List<Setting>();
        public readonly Dictionary<string, string> Current = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Original = new Dictionary<string, string>();
        bool backedUpThisRun;

        public static bool IsLarpDir(string d)
        {
            return !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, @"bin\larp.exe")) && File.Exists(Path.Combine(d, @"bin\launch.ps1"));
        }

        public Model(string dir)
        {
            LarpDir = dir;
            LarpExe = Path.Combine(dir, @"bin\larp.exe");
            OptionsIni = Path.Combine(dir, "options.ini");
            SettingsIni = Path.Combine(dir, @"data\" + TitleId + @"\settings.ini");
            SavesDir = Path.Combine(dir, @"data\" + TitleId + @"\saves");
            LogsDir = Path.Combine(dir, "logs");
            PlayLog = Path.Combine(LogsDir, "play.log");
            GameDirFile = Path.Combine(dir, "game-dir.txt");
            BackupRoot = Path.Combine(Path.GetDirectoryName(dir.TrimEnd('\\')), "save-backups");
        }

        public void Load()
        {
            Current.Clear(); Original.Clear();
            Settings = File.Exists(SettingsIni) ? Ini.ParseSettings(SettingsIni) : new List<Setting>();
            foreach (var s in Settings) { Current[s.Key] = s.Value; Original[s.Key] = s.Value; }
            foreach (var kv in Ini.ParseOptions(OptionsIni)) { Current["opt:" + kv.Key] = kv.Value; Original["opt:" + kv.Key] = kv.Value; }
        }

        public Setting Find(string key) { return Settings.FirstOrDefault(s => s.Key == key); }

        public string Get(string key) { string v; return Current.TryGetValue(key, out v) ? v : ""; }

        public bool IsDirty(string key)
        {
            string o; Original.TryGetValue(key, out o);
            return (Get(key) ?? "").Trim() != (o ?? "");
        }

        public List<string> DirtyKeys() { return Current.Keys.Where(IsDirty).OrderBy(k => k).ToList(); }

        public string GameDir
        {
            get
            {
                try { return File.Exists(GameDirFile) ? File.ReadAllLines(GameDirFile, Encoding.UTF8).FirstOrDefault(l => l.Trim().Length > 0).Trim() : null; }
                catch { return null; }
            }
        }

        public string BuildName
        {
            get
            {
                var f = Path.Combine(LarpDir, "BUILD.txt");
                try { return File.Exists(f) ? File.ReadAllLines(f).FirstOrDefault() : "LarpCity"; } catch { return "LarpCity"; }
            }
        }

        // Returns an error message, or null when saved.
        public string Save()
        {
            var dirty = DirtyKeys();
            if (dirty.Count == 0) return null;
            foreach (var k in dirty)
            {
                var v = Get(k).Trim();
                if (v.Length == 0 || Regex.IsMatch(v, "[;#\r\n]"))
                    return string.Format("The value for \"{0}\" is empty or has ; or # in it.", k.Replace("opt:", ""));
            }
            if (!new[] { "30", "40", "60" }.Contains(Get("opt:frame_rate").Trim()))
                return "Frame-rate cap must be 30, 40 or 60.";
            if (!Regex.IsMatch(Get("opt:stream_budget").Trim().ToLowerInvariant(), "^(default|[1-9][0-9]{0,6})$"))
                return "Stream budget must be \"default\" or a number of MB, like 2500.";

            if (!backedUpThisRun)
            {
                var dst = Path.Combine(BackupRoot, "settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(dst);
                foreach (var f in new[] { OptionsIni, SettingsIni })
                    if (File.Exists(f)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                backedUpThisRun = true;
            }

            var sKeys = dirty.Where(k => !k.StartsWith("opt:")).ToList();
            var oKeys = dirty.Where(k => k.StartsWith("opt:")).ToList();
            bool bom;
            if (sKeys.Count > 0)
            {
                var t = Ini.ReadKeep(SettingsIni, out bom);
                foreach (var k in sKeys) t = Ini.SetValue(t, k, Get(k).Trim());
                Ini.WriteKeep(SettingsIni, t, bom);
            }
            if (oKeys.Count > 0)
            {
                string t = ""; bom = false;
                if (File.Exists(OptionsIni)) t = Ini.ReadKeep(OptionsIni, out bom);
                foreach (var k in oKeys) t = Ini.SetValue(t, k.Substring(4), Get(k).Trim().ToLowerInvariant());
                Ini.WriteKeep(OptionsIni, t, bom);
            }
            foreach (var k in dirty) { Current[k] = Get(k).Trim(); Original[k] = Current[k]; }
            return null;
        }
    }

    static class Util
    {
        // Control.Visible is false while any parent is hidden; this reads the control's own flag.
        static readonly MethodInfo getState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic);
        public static bool OwnVisible(Control c)
        {
            try { return (bool)getState.Invoke(c, new object[] { 2 }); } catch { return c.Visible; }
        }

        public static bool GameRunning()
        {
            var ps = Process.GetProcessesByName("larp");
            bool r = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            return r;
        }

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { Dialog.Error(ex.Message); }
        }

        public static string[] ReadTail(string path, int lines)
        {
            if (!File.Exists(path)) return new string[0];
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long take = Math.Min(fs.Length, 512 * 1024);
                fs.Seek(-take, SeekOrigin.End);
                var buf = new byte[take];
                int n = fs.Read(buf, 0, (int)take);
                var text = Encoding.UTF8.GetString(buf, 0, n);
                text = Regex.Replace(text, @"\x1b\[[0-9;]*m", "");
                var all = text.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
                return all.Skip(Math.Max(0, all.Length - lines)).ToArray();
            }
        }

        public static long DirSize(string d)
        {
            try { return new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { return 0; }
        }

        public static DateTime? Newest(string d)
        {
            try
            {
                var fs = new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
                return fs.Count == 0 ? (DateTime?)null : fs.Max(f => f.LastWriteTime);
            }
            catch { return null; }
        }

        public static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        public static int FileCount(string d)
        {
            try { return Directory.GetFiles(d, "*", SearchOption.AllDirectories).Length; } catch { return -1; }
        }

        public static string Ago(DateTime t)
        {
            var s = DateTime.Now - t;
            if (s.TotalMinutes < 1) return "just now";
            if (s.TotalHours < 1) return (int)s.TotalMinutes + " min ago";
            if (s.TotalDays < 1) return (int)s.TotalHours + " h ago";
            if (s.TotalDays < 30) return (int)s.TotalDays + " days ago";
            return t.ToString("MMM d, yyyy");
        }
    }

    static class Dialog
    {
        public static void Error(string msg) { MessageBox.Show(msg, "Riptide", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        public static void Info(string msg) { MessageBox.Show(msg, "Riptide", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        public static bool Ask(string msg) { return MessageBox.Show(msg, "Riptide", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; }
    }

    // ------------------------------------------------------------------ controls
    class FlatButton : Control
    {
        public bool Accent;
        public string Icon;
        bool hover, down;

        public FlatButton(string text, bool accent)
        {
            Text = text; Accent = accent;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand; Font = Theme.Body; Size = new Size(150, 34);
            BackColor = Color.Transparent; ForeColor = Theme.Text;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill, border, fg;
            if (!Enabled) { fill = Theme.Panel; border = Theme.Border; fg = Theme.Muted; }
            else if (Accent) { fill = down ? Theme.Blue : hover ? Theme.BlueHi : Theme.Blue; border = Theme.BlueHi; fg = Color.White; }
            else { fill = down ? Theme.Raised : hover ? Theme.Hover : Theme.Raised; border = hover ? Theme.Muted : Theme.Border; fg = ForeColor; }
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var p = Theme.Round(r, 6))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(border)) g.DrawPath(pen, p);
            }
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (string.IsNullOrEmpty(Icon))
            {
                TextRenderer.DrawText(g, Text, Font, r, fg, flags | TextFormatFlags.HorizontalCenter);
            }
            else
            {
                var iconFont = Height >= 48 ? Theme.IconsBig : Theme.Icons;
                var iconSize = TextRenderer.MeasureText(g, Icon, iconFont, Size.Empty, TextFormatFlags.NoPadding);
                var textSize = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding);
                int gap = 10, total = iconSize.Width + gap + textSize.Width;
                int x = Math.Max(8, (Width - total) / 2);
                TextRenderer.DrawText(g, Icon, iconFont, new Rectangle(x, 0, iconSize.Width + 2, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(x + iconSize.Width + gap, 0, Width - x - iconSize.Width - gap, Height), fg, flags | TextFormatFlags.NoPadding);
            }
        }
    }

    // Two-option segmented switch (Series S / Series X).
    class Segmented : Control
    {
        public string[] Items;
        public int Selected;
        public event EventHandler SelectedChanged;
        int hoverIndex = -1;

        public Segmented(params string[] items)
        {
            Items = items;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; Font = Theme.Body; Height = 36;
        }

        int IndexAt(int x) { return Math.Max(0, Math.Min(Items.Length - 1, x * Items.Length / Math.Max(1, Width))); }
        protected override void OnMouseMove(MouseEventArgs e) { var i = IndexAt(e.X); if (i != hoverIndex) { hoverIndex = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            var i = IndexAt(e.X);
            if (i != Selected) { Selected = i; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var p = Theme.Round(r, 7))
            {
                using (var b = new SolidBrush(Theme.Bg)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            int w = Width / Items.Length;
            for (int i = 0; i < Items.Length; i++)
            {
                var cell = new Rectangle(i * w + 3, 3, w - 6, Height - 7);
                if (i == Selected)
                    using (var p = Theme.Round(cell, 5)) using (var b = new SolidBrush(Theme.BlueDim)) using (var pen = new Pen(Theme.Blue)) { g.FillPath(b, p); g.DrawPath(pen, p); }
                else if (i == hoverIndex)
                    using (var p = Theme.Round(cell, 5)) using (var b = new SolidBrush(Theme.Raised)) g.FillPath(b, p);
                TextRenderer.DrawText(g, Items[i], Font, cell, i == Selected ? Theme.Text : Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    class Toggle : Control
    {
        bool on;
        public event EventHandler CheckedChanged;
        public bool Checked { get { return on; } set { if (on != value) { on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } } }
        public Toggle(string text)
        {
            Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; Font = Theme.Body; Size = new Size(170, 28); ForeColor = Theme.Text;
        }
        protected override void OnMouseClick(MouseEventArgs e) { Checked = !Checked; base.OnMouseClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var track = new Rectangle(0, (Height - 20) / 2, 38, 20);
            using (var p = Theme.Round(track, 10))
            {
                using (var b = new SolidBrush(on ? Theme.Blue : Theme.Raised)) g.FillPath(b, p);
                using (var pen = new Pen(on ? Theme.BlueHi : Theme.Border)) g.DrawPath(pen, p);
            }
            int kx = on ? track.Right - 17 : track.X + 3;
            using (var b = new SolidBrush(on ? Color.White : Theme.Muted)) g.FillEllipse(b, kx, track.Y + 3, 14, 14);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(48, 0, Width - 48, Height), ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    class NavItem : Control
    {
        public string Icon, Key;
        public bool Active;
        bool hover;
        public NavItem(string key, string icon, string text)
        {
            Key = key; Icon = icon; Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; Font = Theme.Bold; Height = 42;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Side);
            var r = new Rectangle(10, 3, Width - 20, Height - 6);
            if (Active || hover)
                using (var p = Theme.Round(r, 6)) using (var b = new SolidBrush(Active ? Theme.Raised : Theme.Panel)) g.FillPath(b, p);
            if (Active)
                using (var p = Theme.Round(new Rectangle(10, 12, 4, Height - 24), 2)) using (var b = new SolidBrush(Theme.BlueText)) g.FillPath(b, p);
            var fg = Active ? Theme.Text : hover ? Theme.Text : Theme.Muted;
            TextRenderer.DrawText(g, Icon, Theme.Icons, new Rectangle(26, 0, 26, Height), Active ? Theme.BlueText : fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(58, 0, Width - 62, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // Rounded panel with an optional title; children are stacked vertically.
    class Card : Panel
    {
        public string Title, Subtitle;
        public Color Fill = Theme.Panel;
        public int HeaderHeight { get { return string.IsNullOrEmpty(Title) ? 12 : 52; } }

        public Card(string title, string subtitle)
        {
            Title = title; Subtitle = subtitle;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel; ForeColor = Theme.Text;
            Padding = new Padding(18, 0, 18, 12);
            Margin = new Padding(0, 0, 0, 14);
        }

        // Lays out visible children top to bottom and sizes the card to fit.
        public void Stack()
        {
            int y = HeaderHeight;
            foreach (Control c in Controls)
            {
                if (!Util.OwnVisible(c)) continue;
                c.Left = Padding.Left; c.Top = y;
                c.Width = Width - Padding.Horizontal;
                y += c.Height + c.Margin.Bottom;
            }
            Height = y + Padding.Bottom;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Stack(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var p = Theme.Round(r, 10))
            {
                using (var b = new SolidBrush(Fill)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            if (!string.IsNullOrEmpty(Title))
            {
                TextRenderer.DrawText(g, Title, Theme.H2, new Point(Padding.Left, 16), Theme.Text);
                if (!string.IsNullOrEmpty(Subtitle))
                {
                    var w = TextRenderer.MeasureText(Title, Theme.H2).Width;
                    TextRenderer.DrawText(g, Subtitle, Theme.Small, new Point(Padding.Left + w + 6, 20), Theme.Muted);
                }
            }
        }
    }

    // Vertical scrolling list whose children all get the full width.
    class Stack : FlowLayoutPanel
    {
        public Stack()
        {
            FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoScroll = true;
            BackColor = Theme.Bg; Padding = new Padding(28, 6, 28, 24); Dock = DockStyle.Fill;
            Native.Dark(this, "DarkMode_Explorer");
        }
        public void Fit()
        {
            int w = ClientSize.Width - Padding.Horizontal - (VerticalScroll.Visible ? 0 : 0);
            SuspendLayout();
            foreach (Control c in Controls) c.Width = Math.Max(300, w - c.Margin.Horizontal);
            ResumeLayout();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Fit(); }
    }

    class DarkCombo : ComboBox
    {
        public DarkCombo(bool editable)
        {
            DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat; BackColor = Theme.Raised; ForeColor = Theme.Text;
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 24; MaxDropDownItems = 14; Font = Theme.Body;
            Width = 230;
            Native.Dark(this, "DarkMode_CFD");
        }
        public bool Changed;
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var h = e as HandledMouseEventArgs;
            if (!DroppedDown && h != null) { h.Handled = true; return; }
            base.OnMouseWheel(e);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool edit = (e.State & DrawItemState.ComboBoxEdit) != 0;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel && !edit ? Theme.Blue : Theme.Raised)) e.Graphics.FillRectangle(b, e.Bounds);
            var fg = edit && Changed ? Theme.BlueText : Theme.Text;
            var r = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, Convert.ToString(Items[e.Index]), Font, r, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        public void SetValue(string v)
        {
            v = v ?? "";
            if (DropDownStyle == ComboBoxStyle.DropDownList)
            {
                if (!Items.Contains(v)) Items.Add(v);
                SelectedItem = v;
            }
            else Text = v;
            Invalidate();
        }
    }

    class Label2 : Label
    {
        public Label2(string text, Font font, Color color)
        {
            Text = text; Font = font; ForeColor = color; BackColor = Color.Transparent;
            AutoSize = false; AutoEllipsis = true; UseMnemonic = false; TextAlign = ContentAlignment.MiddleLeft;
        }
    }

    // One setting: name, value picker, short hint. A blue dot marks unsaved changes.
    class SettingRow : Control
    {
        public readonly string Key;
        public readonly DarkCombo Combo;
        public readonly string Name2, Hint, Section;
        readonly Label2 name, hint;
        bool dirty;

        public SettingRow(string key, string label, string hintText, string tip, IEnumerable<string> options, bool editable, string section, ToolTip tt)
        {
            Key = key; Name2 = label; Hint = hintText ?? ""; Section = section;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 44; Margin = new Padding(0, 0, 0, 0); BackColor = Theme.Panel;
            name = new Label2(label, Theme.Body, Theme.Text) { Location = new Point(16, 0), Size = new Size(214, 44) };
            Combo = new DarkCombo(editable) { Location = new Point(236, 9) };
            foreach (var o in options) Combo.Items.Add(o);
            hint = new Label2(Hint, Theme.Small, Theme.Muted) { Location = new Point(484, 0), Height = 44 };
            Controls.AddRange(new Control[] { name, Combo, hint });
            if (!string.IsNullOrEmpty(tip)) { tt.SetToolTip(name, tip); tt.SetToolTip(hint, tip); tt.SetToolTip(Combo, tip); }
        }

        public bool Dirty { get { return dirty; } set { if (dirty != value) { dirty = value; Combo.Changed = value; Combo.Invalidate(); Invalidate(); } } }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (hint != null) hint.Width = Math.Max(10, Width - hint.Left - 12); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255))) g.DrawLine(pen, 0, 0, Width, 0);
            if (dirty) using (var b = new SolidBrush(Theme.BlueText)) g.FillEllipse(b, 3, Height / 2 - 3, 7, 7);
        }
    }

    class SectionHeader : Control
    {
        public string Sub;
        public SectionHeader(string text, string sub)
        {
            Text = text; Sub = sub; Height = 46; Margin = new Padding(0, 4, 0, 0);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Bg);
            var t = Text.ToUpperInvariant();
            TextRenderer.DrawText(e.Graphics, t, Theme.Bold, new Point(2, 18), Theme.BlueText);
            if (!string.IsNullOrEmpty(Sub))
            {
                int w = TextRenderer.MeasureText(t, Theme.Bold).Width;
                TextRenderer.DrawText(e.Graphics, Sub, Theme.Small, new Point(w + 8, 20), Theme.Muted);
            }
        }
    }

    // Small stat tile on the Play page.
    class StatTile : Control
    {
        public string Icon, Title, Value, Detail;
        public Color Accent = Theme.BlueText;
        public StatTile(string icon, string title)
        {
            Icon = icon; Title = title; Value = "-"; Detail = "";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 104;
        }
        public void Set(string value, string detail, Color accent) { Value = value; Detail = detail; Accent = accent; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            using (var p = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 10))
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Icon, Theme.Icons, new Point(16, 16), Accent);
            TextRenderer.DrawText(g, Title.ToUpperInvariant(), Theme.Small, new Point(42, 17), Theme.Muted);
            TextRenderer.DrawText(g, Value, Theme.H2, new Rectangle(16, 40, Width - 28, 26), Theme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Detail, Theme.Small, new Rectangle(16, 70, Width - 28, 22), Theme.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    class DarkToolTip : ToolTip
    {
        static readonly TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix;
        public DarkToolTip()
        {
            OwnerDraw = true; AutoPopDelay = 30000; InitialDelay = 450; ReshowDelay = 100;
            Popup += (s, e) =>
            {
                var txt = GetToolTip(e.AssociatedControl);
                var sz = TextRenderer.MeasureText(txt, Theme.Body, new Size(440, 0), Flags);
                e.ToolTipSize = new Size(sz.Width + 22, sz.Height + 18);
            };
            Draw += (s, e) =>
            {
                using (var b = new SolidBrush(Theme.Raised)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var p = new Pen(Theme.BlueHi)) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, Theme.Body, new Rectangle(11, 9, e.Bounds.Width - 22, e.Bounds.Height - 18), Theme.Text, Flags);
            };
        }
    }

    // ------------------------------------------------------------------ main window
    class MainForm : Form
    {
        readonly Model model;
        readonly AppConfig config;
        readonly DarkToolTip tips = new DarkToolTip();
        readonly Dictionary<string, List<SettingRow>> rows = new Dictionary<string, List<SettingRow>>();
        readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        readonly List<NavItem> navs = new List<NavItem>();
        readonly Panel content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
        readonly Timer timer = new Timer { Interval = 1000 };
        bool syncing;

        // header
        Label2 pageTitle, pageSub;
        // footer
        Label2 status, dirtyLabel;
        FlatButton saveBtn, undoBtn;
        // sidebar
        Label2 sidePill;
        // play page
        Label2 heroTitle, heroSub;
        FlatButton playBtn, stopBtn;
        Segmented mode;
        Toggle intro;
        StatTile tileGfx, tileMem, tileLast;
        Card crashCard;
        Label2 crashText;
        // saves page
        Stack backupList;
        Label2 currentSaveInfo;
        // log page
        TextBox logBox;
        Toggle logWarnOnly;
        Label2 logInfo;
        // tools page
        Label2 gameDirLabel;
        // all-settings page
        TextBox search;
        Stack allStack;

        Process host;
        bool wasRunning, seenGame;
        DateTime? startedAt;
        readonly StringBuilder hostOut = new StringBuilder();

        public MainForm(Model model, AppConfig config)
        {
            this.model = model; this.config = config;
            Text = "Riptide";
            Font = Theme.Body; BackColor = Theme.Bg; ForeColor = Theme.Text;
            Size = new Size(1180, 800); MinimumSize = new Size(980, 640);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            DoubleBuffered = true;

            // Docking runs from the last added control: content first, then header/footer, then the
            // sidebar last so it spans the full height.
            Controls.Add(content);
            BuildHeaderAndFooter();
            BuildSidebar();

            pages["play"] = BuildPlay();
            pages["graphics"] = BuildGraphics();
            pages["all"] = BuildAll();
            pages["saves"] = BuildSaves();
            pages["tools"] = BuildTools();
            pages["log"] = BuildLog();
            foreach (var p in pages.Values) { p.Dock = DockStyle.Fill; p.Visible = false; content.Controls.Add(p); }

            timer.Tick += (s, e) => Tick();
            timer.Start();
            ShowPage("play");
            RefreshAll();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.DarkTitle(Handle); }

        // ---------------- layout chrome
        void BuildSidebar()
        {
            var side = new Panel { Dock = DockStyle.Left, Width = 232, BackColor = Theme.Side };
            side.Paint += (s, e) => { using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, side.Width - 1, 0, side.Width - 1, side.Height); };

            var logo = new PictureBox { Location = new Point(22, 22), Size = new Size(40, 40), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Side };
            try { logo.Image = Icon.ExtractAssociatedIcon(Application.ExecutablePath).ToBitmap(); } catch { }
            try
            {
                var png = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "riptide.png");
                if (File.Exists(png)) logo.Image = Image.FromFile(png);
            }
            catch { }
            var name = new Label2("RIPTIDE", new Font("Segoe UI Semibold", 15f), Theme.Text) { Location = new Point(72, 20), Size = new Size(150, 28) };
            var sub = new Label2("for LarpCity", Theme.Small, Theme.Muted) { Location = new Point(73, 44), Size = new Size(150, 18) };
            side.Controls.AddRange(new Control[] { logo, name, sub });

            int y = 92;
            foreach (var n in new[] {
                new NavItem("play", Glyph.Play, "Play"),
                new NavItem("graphics", Glyph.Sliders, "Graphics"),
                new NavItem("all", Glyph.List, "All settings"),
                new NavItem("saves", Glyph.Save, "Saves"),
                new NavItem("tools", Glyph.Tools, "Tools"),
                new NavItem("log", Glyph.Log, "Game log") })
            {
                n.Location = new Point(0, y); n.Width = side.Width - 1;
                var key = n.Key;
                n.Click += (s, e) => ShowPage(key);
                side.Controls.Add(n); navs.Add(n);
                y += 44;
            }

            sidePill = new Label2("", Theme.Bold, Theme.Muted) { Anchor = AnchorStyles.Left | AnchorStyles.Bottom, Location = new Point(26, 0), Size = new Size(190, 24) };
            var build = new Label2(model.BuildName, Theme.Small, Theme.Muted) { Anchor = AnchorStyles.Left | AnchorStyles.Bottom, Location = new Point(26, 0), Size = new Size(196, 34), TextAlign = ContentAlignment.TopLeft };
            side.Controls.Add(sidePill); side.Controls.Add(build);
            side.Resize += (s, e) => { sidePill.Top = side.Height - 78; build.Top = side.Height - 50; };
            Controls.Add(side);
        }

        void BuildHeaderAndFooter()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Theme.Bg };
            pageTitle = new Label2("", Theme.H1, Theme.Text) { Location = new Point(28, 18), Size = new Size(700, 40) };
            pageSub = new Label2("", Theme.Body, Theme.Muted) { Location = new Point(30, 58), Size = new Size(900, 22), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
            header.Controls.AddRange(new Control[] { pageTitle, pageSub });

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Theme.Panel };
            footer.Paint += (s, e) => { using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, 0, footer.Width, 0); };
            status = new Label2("Ready.", Theme.Body, Theme.Muted) { Location = new Point(28, 0), Size = new Size(520, 60), Anchor = AnchorStyles.Left | AnchorStyles.Top };
            dirtyLabel = new Label2("", Theme.Bold, Theme.BlueText) { Size = new Size(220, 60), Anchor = AnchorStyles.Right | AnchorStyles.Top, TextAlign = ContentAlignment.MiddleRight };
            undoBtn = new FlatButton("Undo", false) { Icon = Glyph.Undo, Size = new Size(110, 36), Anchor = AnchorStyles.Right | AnchorStyles.Top };
            saveBtn = new FlatButton("Save changes", true) { Icon = Glyph.Save, Size = new Size(160, 36), Anchor = AnchorStyles.Right | AnchorStyles.Top };
            footer.Controls.AddRange(new Control[] { status, dirtyLabel, undoBtn, saveBtn });
            footer.Resize += (s, e) =>
            {
                saveBtn.Location = new Point(footer.Width - 28 - saveBtn.Width, 12);
                undoBtn.Location = new Point(saveBtn.Left - 10 - undoBtn.Width, 12);
                dirtyLabel.Location = new Point(undoBtn.Left - 14 - dirtyLabel.Width, 0);
                status.Width = Math.Max(100, dirtyLabel.Left - 40);
            };
            saveBtn.Click += (s, e) => DoSave();
            undoBtn.Click += (s, e) =>
            {
                foreach (var k in model.DirtyKeys()) SetValue(k, model.Original[k]);
                Status("Unsaved changes undone.");
            };
            Controls.Add(footer);
            Controls.Add(header);
        }

        void ShowPage(string key)
        {
            foreach (var kv in pages) kv.Value.Visible = kv.Key == key;
            foreach (var n in navs) { n.Active = n.Key == key; n.Invalidate(); }
            var titles = new Dictionary<string, string[]> {
                { "play", new[] { "Play", "Start the game and see how your PC is doing." } },
                { "graphics", new[] { "Graphics", "The settings most people change. Hover a setting to see what it does. These also work live in game (F10)." } },
                { "all", new[] { "All settings", "Every option Larp reads from settings.ini. Search by name or what it does." } },
                { "saves", new[] { "Saves", "Back up and restore your story save." } },
                { "tools", new[] { "Tools", "Fixes, folders and setup." } },
                { "log", new[] { "Game log", "What Larp printed during the last session (logs\\play.log)." } } };
            pageTitle.Text = titles[key][0]; pageSub.Text = titles[key][1];
            if (key == "saves") RefreshSaves();
            if (key == "log") RefreshLog();
            var stack = pages[key] as Stack;
            if (stack != null) stack.Fit();
        }

        void Status(string msg) { status.Text = msg; status.ForeColor = Theme.Muted; }

        // ---------------- value binding
        DarkCombo Bind(SettingRow row)
        {
            List<SettingRow> list;
            if (!rows.TryGetValue(row.Key, out list)) rows[row.Key] = list = new List<SettingRow>();
            list.Add(row);
            syncing = true; row.Combo.SetValue(model.Get(row.Key)); syncing = false;
            EventHandler changed = (s, e) =>
            {
                if (syncing) return;
                SetValue(row.Key, row.Combo.Text, row);
            };
            row.Combo.SelectedIndexChanged += changed;
            row.Combo.TextChanged += changed;
            return row.Combo;
        }

        void SetValue(string key, string value, SettingRow from = null)
        {
            if (!model.Current.ContainsKey(key)) return;
            model.Current[key] = value;
            List<SettingRow> list;
            if (rows.TryGetValue(key, out list))
            {
                syncing = true;
                foreach (var r in list) if (r != from) r.Combo.SetValue(value);
                syncing = false;
            }
            RefreshDirty();
        }

        void RefreshDirty()
        {
            foreach (var kv in rows) { bool d = model.IsDirty(kv.Key); foreach (var r in kv.Value) r.Dirty = d; }
            int n = model.DirtyKeys().Count;
            saveBtn.Enabled = n > 0; undoBtn.Enabled = n > 0;
            dirtyLabel.Text = n == 0 ? "" : (n == 1 ? "1 unsaved change" : n + " unsaved changes");
            Text = n > 0 ? "Riptide  \u2022  unsaved changes" : "Riptide";
            RefreshPlayTiles();
        }

        bool DoSave()
        {
            if (model.DirtyKeys().Count == 0) return true;
            if (Util.GameRunning() && !Dialog.Ask("The game is running. Its F10 menu may overwrite these changes, and the frame-rate cap, stream budget and resolution only apply at the next start.\n\nSave anyway?"))
                return false;
            try
            {
                int n = model.DirtyKeys().Count;
                var err = model.Save();
                if (err != null) { Dialog.Error(err); return false; }
                RefreshDirty();
                Status(string.Format("Saved {0} change{1}. Settings files were backed up first.", n, n == 1 ? "" : "s"));
                return true;
            }
            catch (Exception ex) { Dialog.Error("Could not save: " + ex.Message); return false; }
        }

        SettingRow RowFor(Setting s, string extraHint)
        {
            var hint = string.IsNullOrEmpty(extraHint) ? s.Hint : extraHint + " " + s.Hint;
            var tip = s.Desc + "\n\nKey: " + s.Key + "\nChoices: " + string.Join(", ", s.Options) + (s.Free ? ", or type a value" : "");
            var r = new SettingRow(s.Key, s.Name, hint, tip, s.Options, s.Free, s.Section, tips);
            Bind(r);
            return r;
        }

        SettingRow OptionRow(string key, string label, string hint, string tip, string[] options, bool editable)
        {
            var r = new SettingRow(key, label, hint, tip, options, editable, "launch", tips);
            Bind(r);
            return r;
        }

        // ---------------- Play
        Control BuildPlay()
        {
            var page = new Stack();

            var hero = new Card(null, null) { Height = 220 };
            hero.Fill = Theme.Panel;
            heroTitle = new Label2("Ready to play", Theme.Hero, Theme.Text) { Height = 34, Margin = new Padding(0, 6, 0, 2) };
            heroSub = new Label2("", Theme.Body, Theme.Muted) { Height = 22, Margin = new Padding(0, 0, 0, 16) };
            var row = new Panel { Height = 56, BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, 14) };
            playBtn = new FlatButton("PLAY", true) { Icon = Glyph.Play, Font = new Font("Segoe UI Semibold", 13f), Size = new Size(240, 56), Location = new Point(0, 0) };
            stopBtn = new FlatButton("Force close game", false) { Icon = Glyph.Stop, Size = new Size(190, 56), Location = new Point(252, 0), Visible = false };
            mode = new Segmented("Series S  (recommended)", "Series X") { Location = new Point(252, 10), Width = 330 };
            mode.Selected = config.Get("mode", "s") == "x" ? 1 : 0;
            intro = new Toggle("Play intro video") { Location = new Point(600, 14) };
            intro.Checked = config.Get("intro", "0") == "1";
            row.Controls.AddRange(new Control[] { playBtn, stopBtn, mode, intro });
            tips.SetToolTip(mode, "Series S suits 8-12 GB graphics cards like the RTX 5070. Series X is meant for 16 GB and up.");
            var hint = new Label2("The game window shows a shader counter on the first start: wait for 100% before pressing Enter.", Theme.Small, Theme.Muted) { Height = 20 };
            hero.Controls.AddRange(new Control[] { heroTitle, heroSub, row, hint });

            playBtn.Click += (s, e) => StartGame();
            stopBtn.Click += (s, e) => StopGame();
            mode.SelectedChanged += (s, e) => config.Set("mode", mode.Selected == 1 ? "x" : "s");
            intro.CheckedChanged += (s, e) => config.Set("intro", intro.Checked ? "1" : "0");

            var tilesRow = new Panel { Height = 104, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, 14) };
            tileGfx = new StatTile(Glyph.Display, "Graphics");
            tileMem = new StatTile(Glyph.Memory, "Memory");
            tileLast = new StatTile(Glyph.Clock, "Last session");
            tilesRow.Controls.AddRange(new Control[] { tileGfx, tileMem, tileLast });
            tilesRow.Resize += (s, e) =>
            {
                int gap = 14, w = (tilesRow.Width - 2 * gap) / 3;
                tileGfx.SetBounds(0, 0, w, 104); tileMem.SetBounds(w + gap, 0, w, 104); tileLast.SetBounds(2 * (w + gap), 0, tilesRow.Width - 2 * (w + gap), 104);
            };
            tileGfx.Cursor = Cursors.Hand; tileGfx.Click += (s, e) => ShowPage("graphics");
            tileLast.Cursor = Cursors.Hand; tileLast.Click += (s, e) => ShowPage("log");

            crashCard = new Card("The last session crashed", null) { Visible = false };
            crashCard.Fill = Color.FromArgb(40, 248, 81, 73);
            crashText = new Label2("", Theme.Body, Theme.Text) { Height = 66, TextAlign = ContentAlignment.TopLeft };
            var crashBtns = new Panel { Height = 36, BackColor = Color.Transparent };
            var viewLog = new FlatButton("Open game log", false) { Icon = Glyph.Log, Size = new Size(170, 34) };
            var zip = new FlatButton("Make logs zip", false) { Size = new Size(150, 34), Location = new Point(180, 0) };
            crashBtns.Controls.AddRange(new Control[] { viewLog, zip });
            viewLog.Click += (s, e) => ShowPage("log");
            zip.Click += (s, e) => ZipLogs();
            crashCard.Controls.AddRange(new Control[] { crashText, crashBtns });

            page.Controls.Add(hero);
            page.Controls.Add(tilesRow);
            page.Controls.Add(crashCard);
            return page;
        }

        void RefreshPlayTiles()
        {
            if (tileGfx == null) return;
            var up = model.Get("upscaler"); var upMode = model.Get("upscaler_mode");
            var fg = model.Get("frame_generation"); var cap = model.Get("opt:frame_rate");
            string upTxt = up == "dlss" ? "DLSS" : up == "fsr" ? "FSR" : up == "dittosr" ? "DittoSR" : up == "off" ? "No upscaler" : "Game's upscaler";
            if ((up == "dlss" || up == "fsr" || up == "dittosr") && upMode != "default") upTxt += " " + Cap(upMode);
            string fgTxt = (fg == "default" || fg == "off" || fg == "") ? "no frame gen" : "frame gen " + fg;
            tileGfx.Set(upTxt + "  \u00b7  " + fgTxt, cap + " FPS cap  \u00b7  " + (model.Get("reflex") == "on" || model.Get("reflex") == "boost" ? "Reflex " + model.Get("reflex") : "Reflex default") + (model.DirtyKeys().Count > 0 ? "  \u00b7  unsaved" : ""), Theme.BlueText);
        }

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }

        void RefreshMemory()
        {
            var m = new Native.MemStatus();
            if (!Native.GlobalMemoryStatusEx(m)) return;
            double freeCommit = m.ullAvailPageFile / 1073741824.0, totalCommit = m.ullTotalPageFile / 1073741824.0;
            double freeRam = m.ullAvailPhys / 1073741824.0, totalRam = m.ullTotalPhys / 1073741824.0;
            bool running = Util.GameRunning();
            Color c = Theme.Green; string note = "plenty of room";
            if (!running && freeCommit < 24) { c = Theme.Amber; note = "close other apps before playing"; }
            if (freeCommit < 8) { c = Theme.Red; note = "very low - the game may crash"; }
            if (running && freeCommit >= 8) note = "while the game runs";
            tileMem.Set(string.Format("{0:0} GB free of {1:0} GB", freeCommit, totalCommit),
                string.Format("RAM {0:0.0}/{1:0} GB free  \u00b7  {2}", freeRam, totalRam, note), c);
        }

        void StartGame()
        {
            if (Util.GameRunning()) { Dialog.Error("The game is already running."); return; }
            if (model.DirtyKeys().Count > 0 && Dialog.Ask("You have unsaved changes. Save them before playing?") && !DoSave()) return;
            var gd = model.GameDir;
            if (gd == null || !File.Exists(Path.Combine(gd, "game_scarlett_master.exe")))
            {
                Dialog.Error("Larp doesn't know where your game folder is. Set it on the Tools page (Game folder).");
                ShowPage("tools");
                return;
            }
            try
            {
                var psi = new ProcessStartInfo("powershell.exe")
                {
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(model.LarpDir, @"bin\launch.ps1") + "\"" +
                                (mode.Selected == 0 ? " -SeriesS" : "") + (intro.Checked ? " -Intro" : ""),
                    WorkingDirectory = model.LarpDir,
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                lock (hostOut) hostOut.Clear();
                seenGame = false;
                host = new Process { StartInfo = psi, EnableRaisingEvents = true };
                host.OutputDataReceived += (s, e) => { if (e.Data != null) lock (hostOut) hostOut.AppendLine(e.Data); };
                host.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (hostOut) hostOut.AppendLine(e.Data); };
                host.Start();
                host.BeginOutputReadLine(); host.BeginErrorReadLine();
                startedAt = DateTime.Now;
                config.Set("last_start", startedAt.Value.ToString("o"));
                Status("Starting the game as a Series " + (mode.Selected == 0 ? "S" : "X") + "...");
                heroTitle.Text = "Starting...";
                playBtn.Enabled = false;
            }
            catch (Exception ex) { Dialog.Error("Could not start the game: " + ex.Message); }
        }

        void StopGame()
        {
            if (!Dialog.Ask("Force close the game? Anything since your last save in the game is lost.")) return;
            foreach (var p in Process.GetProcessesByName("larp")) { try { p.Kill(); } catch { } p.Dispose(); }
            Status("Game closed.");
        }

        void Tick()
        {
            bool running = Util.GameRunning();
            bool hostAlive = host != null && !host.HasExited;
            if (running) { wasRunning = true; }
            playBtn.Enabled = !running && !hostAlive;
            stopBtn.Visible = running; mode.Visible = !running; intro.Visible = !running;
            if (running)
            {
                var up = startedAt.HasValue ? DateTime.Now - startedAt.Value : TimeSpan.Zero;
                heroTitle.Text = "Game running";
                heroSub.Text = startedAt.HasValue ? string.Format("Playing for {0}h {1:00}m  \u00b7  F9 shows FPS and VRAM, F10 opens Larp's menu", (int)up.TotalHours, up.Minutes) : "F9 shows FPS and VRAM, F10 opens Larp's menu";
                sidePill.Text = "\u25cf  Game running"; sidePill.ForeColor = Theme.Green;
            }
            else if (hostAlive)
            {
                heroTitle.Text = "Starting...";
                heroSub.Text = "Loading the game. The first start builds shaders and can take a while.";
                sidePill.Text = "\u25cf  Starting"; sidePill.ForeColor = Theme.Amber;
            }
            else
            {
                if (wasRunning) { wasRunning = false; startedAt = null; OnGameEnded(); }
                heroTitle.Text = "Ready to play";
                var gd = model.GameDir;
                heroSub.Text = gd == null ? "No game folder set yet - see Tools." : "Game folder:  " + gd;
                sidePill.Text = "\u25cb  Game closed"; sidePill.ForeColor = Theme.Muted;
            }
            if (running && host != null) seenGame = true;
            if (host != null && host.HasExited && !running)
            {
                string outText; lock (hostOut) outText = hostOut.ToString();
                int code = host.ExitCode;
                host.Dispose(); host = null;
                if (!seenGame && code != 0)
                {
                    // The game never showed up: launch.ps1 refused (no game folder, bad options.ini, ...).
                    var lines = outText.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                    var tail = string.Join("\n", lines.Skip(Math.Max(0, lines.Count - 8)));
                    Status("The game did not start (exit " + code + ").");
                    Dialog.Error("The game did not start (exit " + code + ").\n\n" + (tail.Length > 0 ? tail : "No output. See the Game log page."));
                }
                RefreshLastSession();
            }
            RefreshMemory();
            if (pages["log"].Visible && running) RefreshLog();
        }

        void OnGameEnded()
        {
            RefreshLastSession();
            if (pages["log"].Visible) RefreshLog();
        }

        void RefreshLastSession()
        {
            if (!File.Exists(model.PlayLog)) { tileLast.Set("No sessions yet", "Press Play to start", Theme.Muted); crashCard.Visible = false; return; }
            var tail = Util.ReadTail(model.PlayLog, 900);
            var when = File.GetLastWriteTime(model.PlayLog);
            bool crashed = tail.Any(l => l.Contains("unhandled exception"));
            var exitLine = tail.LastOrDefault(l => Regex.IsMatch(l, @"^exit -?\d+"));
            bool lowCommit = tail.Any(l => l.Contains("commit headroom fell below"));
            bool deviceLost = tail.Any(l => l.Contains("0x887A0005") || l.Contains("Device Lost") || l.Contains("device removed"));
            bool running = Util.GameRunning();
            if (running) { tileLast.Set("In progress", "Started " + Util.Ago(when), Theme.Green); crashCard.Visible = false; }
            else if (crashed || deviceLost)
            {
                tileLast.Set("Crashed", Util.Ago(when) + "  \u00b7  click to see the log", Theme.Red);
                string why;
                if (lowCommit) why = "Windows ran out of memory for the game (RAM plus page file). Close Chrome, Discord and other apps before playing. A bigger page file (32-64 GB) also helps; it needs a restart after changing.";
                else if (deviceLost) why = "The graphics driver lost the device. Run the NVIDIA shader fix on the Tools page, then try again.";
                else why = "The game hit an error inside its own code. Try again; if it keeps happening at the same spot, make a logs zip and check the Larp issue tracker.";
                crashText.Text = why;
                crashCard.Visible = true;
            }
            else { tileLast.Set("Closed normally", Util.Ago(when) + (exitLine != null ? "  \u00b7  " + exitLine : ""), Theme.Green); crashCard.Visible = false; }
            var st = pages["play"] as Stack; if (st != null) { crashCard.Stack(); st.Fit(); }
        }

        // ---------------- Graphics (curated)
        Control BuildGraphics()
        {
            var page = new Stack();
            var presets = new Panel { Height = 40, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, 14) };
            var rec = new FlatButton("Recommended for RTX 5070", true) { Icon = Glyph.Star, Size = new Size(250, 38) };
            var perf = new FlatButton("More FPS", false) { Size = new Size(130, 38), Location = new Point(262, 0) };
            var reset = new FlatButton("Reset graphics to default", false) { Icon = Glyph.Refresh, Size = new Size(230, 38), Location = new Point(404, 0) };
            presets.Controls.AddRange(new Control[] { rec, perf, reset });
            tips.SetToolTip(rec, "60 FPS cap, DLSS Quality, DLSS frame generation 2x, Reflex on, sync interval 1 (less tearing). Click Save to keep it.");
            tips.SetToolTip(perf, "Like Recommended but DLSS Balanced and frame generation 3x. Smoother, a little softer and more input lag.");
            rec.Click += (s, e) => ApplyPreset(new Dictionary<string, string> { { "opt:frame_rate", "60" }, { "upscaler", "dlss" }, { "upscaler_mode", "quality" }, { "frame_generator", "dlss" }, { "frame_generation", "2x" }, { "reflex", "on" }, { "sync_interval", "1" } }, "Recommended");
            perf.Click += (s, e) => ApplyPreset(new Dictionary<string, string> { { "opt:frame_rate", "60" }, { "upscaler", "dlss" }, { "upscaler_mode", "balanced" }, { "frame_generator", "dlss" }, { "frame_generation", "3x" }, { "reflex", "on" }, { "sync_interval", "1" } }, "More FPS");
            reset.Click += (s, e) =>
            {
                if (!Dialog.Ask("Set every graphics setting in settings.ini back to default? Nothing is saved until you click Save.")) return;
                foreach (var st in model.Settings) SetValue(st.Key, "default");
                Status("All graphics settings set to default. Click Save to keep them.");
            };
            page.Controls.Add(presets);

            page.Controls.Add(CardOf("Performance", "frame rate and smoothness", new[] {
                OptionRow("opt:frame_rate", "Frame-rate cap", "FPS the game aims for. The game's own is 30.", "options.ini frame_rate: 30, 40 or 60. Read at each launch; wins over the cap in the F10 menu.", new[] { "30", "40", "60" }, false),
                Curated("upscaler"), Curated("upscaler_mode"), Curated("frame_generator"), Curated("frame_generation"),
                Curated("reflex"), Curated("sync_interval", "(VSync: 1 = less tearing.)") }));
            page.Controls.Add(CardOf("Picture", "how it looks", new[] {
                Curated("resolution", "(Next start.)"), Curated("upscaler_sharpening"), Curated("texture_detail"),
                OptionRow("opt:stream_budget", "Stream budget (MB)", "Lower only if VRAM fills up (F9). Type any number.",
                    "options.ini stream_budget: 'default' or a number of MB lower than the game's own (6236 as a Series X, 3977 as a Series S). Too low and textures pop in and out.",
                    new[] { "default", "3000", "2500", "2000", "1500" }, true),
                Curated("motion_blur"), Curated("exposure") }));
            page.Controls.Add(CardOf("Extras", null, new[] { Curated("first_person"), Curated("hud_scale"), Curated("hud_placement") }));
            return page;
        }

        SettingRow Curated(string key, string extra = null)
        {
            var s = model.Find(key);
            return s == null ? null : RowFor(s, extra);
        }

        Card CardOf(string title, string sub, SettingRow[] items)
        {
            var card = new Card(title, sub);
            foreach (var r in items) if (r != null) card.Controls.Add(r);
            card.Stack();
            return card;
        }

        void ApplyPreset(Dictionary<string, string> p, string name)
        {
            foreach (var kv in p) SetValue(kv.Key, kv.Value);
            Status(name + " settings filled in. Click Save to keep them.");
        }

        // ---------------- All settings
        Control BuildAll()
        {
            var outer = new Panel { BackColor = Theme.Bg };
            var bar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.Bg };
            var box = new Panel { Location = new Point(28, 4), Size = new Size(420, 38), BackColor = Theme.Raised };
            box.Paint += (s, e) => { using (var p = new Pen(search != null && search.Focused ? Theme.BlueHi : Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, box.Width - 1, box.Height - 1); };
            var icon = new Label2(Glyph.Search, Theme.Icons, Theme.Muted) { Location = new Point(10, 0), Size = new Size(24, 38) };
            search = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Raised, ForeColor = Theme.Text, Font = Theme.Body, Location = new Point(38, 10), Width = 370 };
            box.Controls.AddRange(new Control[] { icon, search });
            search.GotFocus += (s, e) => box.Invalidate(); search.LostFocus += (s, e) => box.Invalidate();
            var count = new Label2("", Theme.Small, Theme.Muted) { Location = new Point(462, 4), Size = new Size(300, 38) };
            var changedOnly = new Toggle("Changed only") { Location = new Point(770, 9), Width = 150 };
            bar.Controls.AddRange(new Control[] { box, count, changedOnly });

            allStack = new Stack();
            var sectionNames = new Dictionary<string, string[]> {
                { "picture", new[] { "Graphics (tested)", "the effect of these is known" } },
                { "untested", new[] { "Extra graphics (untested)", "may do nothing on PC" } },
                { "layer", new[] { "Larp itself", "take effect at the next start - leave alone unless you know why" } } };
            var headers = new List<KeyValuePair<SectionHeader, List<SettingRow>>>();
            string last = null;
            Card current = null;
            List<SettingRow> currentRows = null;
            var cards = new List<Card>();
            foreach (var s in model.Settings)
            {
                if (s.Section != last)
                {
                    string[] nm;
                    if (!sectionNames.TryGetValue(s.Section, out nm)) nm = new[] { s.Section, "" };
                    current = new Card(nm[0], nm[1]);
                    currentRows = new List<SettingRow>();
                    cards.Add(current);
                    allStack.Controls.Add(current);
                    last = s.Section;
                }
                var r = RowFor(s, s.Key == "frame_rate" ? "(The Frame-rate cap on the Graphics page wins over this.)" : null);
                current.Controls.Add(r);
                currentRows.Add(r);
            }
            foreach (var c in cards) c.Stack();

            Action filter = () =>
            {
                var q = search.Text.Trim().ToLowerInvariant();
                int shown = 0, total = 0;
                foreach (var c in cards)
                {
                    int vis = 0;
                    foreach (Control ctl in c.Controls)
                    {
                        var r = ctl as SettingRow; if (r == null) continue;
                        total++;
                        bool ok = (q.Length == 0 || r.Name2.ToLowerInvariant().Contains(q) || r.Key.ToLowerInvariant().Contains(q) || r.Hint.ToLowerInvariant().Contains(q))
                                  && (!changedOnly.Checked || model.IsDirty(r.Key) || (model.Get(r.Key) != "default"));
                        r.Visible = ok; if (ok) { vis++; shown++; }
                    }
                    c.Visible = vis > 0;
                    c.Stack();
                }
                count.Text = shown == total ? total + " settings" : shown + " of " + total + " settings";
                allStack.Fit();
            };
            search.TextChanged += (s, e) => filter();
            changedOnly.CheckedChanged += (s, e) => filter();
            tips.SetToolTip(changedOnly, "Show only settings that are not 'default' or have unsaved changes.");
            filter();

            outer.Controls.Add(allStack);
            outer.Controls.Add(bar);
            return outer;
        }

        // ---------------- Saves
        Control BuildSaves()
        {
            var page = new Stack();
            var cur = new Card("Current save", null);
            currentSaveInfo = new Label2("", Theme.Body, Theme.Text) { Height = 26 };
            var btns = new Panel { Height = 38, BackColor = Color.Transparent, Margin = new Padding(0, 8, 0, 0) };
            var backup = new FlatButton("Back up now", true) { Icon = Glyph.Save, Size = new Size(170, 36) };
            var openSaves = new FlatButton("Open saves folder", false) { Icon = Glyph.Folder, Size = new Size(190, 36), Location = new Point(180, 0) };
            var openBackups = new FlatButton("Open backups folder", false) { Icon = Glyph.Folder, Size = new Size(200, 36), Location = new Point(380, 0) };
            btns.Controls.AddRange(new Control[] { backup, openSaves, openBackups });
            cur.Controls.AddRange(new Control[] { currentSaveInfo, btns });
            cur.Stack();
            backup.Click += (s, e) => BackupNow();
            openSaves.Click += (s, e) => { if (Directory.Exists(model.SavesDir)) Util.Open(model.SavesDir); };
            openBackups.Click += (s, e) => { Directory.CreateDirectory(model.BackupRoot); Util.Open(model.BackupRoot); };

            var listCard = new Card("Backups", "newest first - Restore swaps it in, after backing up your current save");
            backupList = new Stack { Dock = DockStyle.None, AutoScroll = false, Padding = new Padding(0), BackColor = Theme.Panel };
            backupList.Height = 60;
            listCard.Controls.Add(backupList);
            listCard.Stack();

            page.Controls.Add(cur);
            page.Controls.Add(listCard);
            return page;
        }

        void RefreshSaves()
        {
            if (Directory.Exists(model.SavesDir))
            {
                var t = Util.Newest(model.SavesDir);
                currentSaveInfo.Text = string.Format("Last written {0}  \u00b7  {1:0.0} MB  \u00b7  {2}",
                    t.HasValue ? Util.Ago(t.Value) + " (" + t.Value.ToString("MMM d, h:mm tt") + ")" : "never",
                    Util.DirSize(model.SavesDir) / 1048576.0, model.SavesDir);
            }
            else currentSaveInfo.Text = "No save yet. Play once and save in game.";

            backupList.SuspendLayout();
            backupList.Controls.Clear();
            var items = new List<DirectoryInfo>();
            if (Directory.Exists(model.BackupRoot))
                items = new DirectoryInfo(model.BackupRoot).GetDirectories()
                    .Where(d => Directory.Exists(Path.Combine(d.FullName, "saves"))).OrderByDescending(d => d.LastWriteTime).ToList();
            if (items.Count == 0)
                backupList.Controls.Add(new Label2("No save backups yet.", Theme.Body, Theme.Muted) { Height = 40 });
            foreach (var d in items)
            {
                var row = new Panel { Height = 50, BackColor = Theme.Panel, Margin = new Padding(0) };
                row.Paint += (s, e) => { using (var p = new Pen(Color.FromArgb(40, 255, 255, 255))) e.Graphics.DrawLine(p, 0, 0, row.Width, 0); };
                var savesPath = Path.Combine(d.FullName, "saves");
                var newest = Util.Newest(savesPath);
                var nameLbl = new Label2(d.Name, Theme.Bold, Theme.Text) { Location = new Point(0, 4), Size = new Size(420, 22) };
                var info = new Label2(string.Format("game save from {0}  \u00b7  backed up {1}", newest.HasValue ? newest.Value.ToString("MMM d, h:mm tt") : "?", d.CreationTime.ToString("MMM d, h:mm tt")), Theme.Small, Theme.Muted) { Location = new Point(0, 26), Size = new Size(520, 20) };
                var restore = new FlatButton("Restore", false) { Size = new Size(100, 32), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                var show = new FlatButton("Show", false) { Size = new Size(80, 32), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                row.Controls.AddRange(new Control[] { nameLbl, info, restore, show });
                row.Resize += (s, e) => { restore.Location = new Point(row.Width - 100, 9); show.Location = new Point(row.Width - 190, 9); };
                var src = savesPath;
                restore.Click += (s, e) => Restore(src);
                show.Click += (s, e) => Util.Open(d.FullName);
                backupList.Controls.Add(row);
            }
            backupList.Height = Math.Max(40, backupList.Controls.Cast<Control>().Sum(c => c.Height + c.Margin.Vertical));
            backupList.ResumeLayout();
            backupList.Fit();
            var card = backupList.Parent as Card; if (card != null) card.Stack();
            ((Stack)pages["saves"]).Fit();
        }

        void BackupNow()
        {
            if (!Directory.Exists(model.SavesDir)) { Dialog.Error("There is no save yet."); return; }
            if (Util.GameRunning() && !Dialog.Ask("The game is running and may be writing the save right now. Back up anyway?")) return;
            try
            {
                var dst = Path.Combine(model.BackupRoot, "saves-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Util.CopyDir(model.SavesDir, Path.Combine(dst, "saves"));
                Status("Save backed up to " + dst);
                RefreshSaves();
            }
            catch (Exception ex) { Dialog.Error("Backup failed: " + ex.Message); }
        }

        void Restore(string src)
        {
            if (Util.GameRunning()) { Dialog.Error("Close the game first. It would overwrite the restored save."); return; }
            if (!Dialog.Ask("Replace your current save with this backup?\n\n" + src + "\n\nYour current save is backed up first.")) return;
            try
            {
                string bk = "(there was no current save)";
                if (Directory.Exists(model.SavesDir))
                {
                    bk = Path.Combine(model.BackupRoot, "saves-before-restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                    Util.CopyDir(model.SavesDir, Path.Combine(bk, "saves"));
                    if (Util.FileCount(model.SavesDir) != Util.FileCount(Path.Combine(bk, "saves")))
                        throw new Exception("the backup of your current save is incomplete, so nothing was replaced");
                    Directory.Delete(model.SavesDir, true);
                }
                Util.CopyDir(src, model.SavesDir);
                Status("Save restored. Your previous save is in " + bk);
                RefreshSaves();
            }
            catch (Exception ex) { Dialog.Error("Restore failed: " + ex.Message); }
        }

        // ---------------- Tools
        Control BuildTools()
        {
            var page = new Stack();

            var game = new Card("Game folder", "where game_scarlett_master.exe is");
            gameDirLabel = new Label2("", Theme.Body, Theme.Text) { Height = 26 };
            var gbtns = new Panel { Height = 38, BackColor = Color.Transparent, Margin = new Padding(0, 8, 0, 0) };
            var change = new FlatButton("Change game folder", false) { Icon = Glyph.Folder, Size = new Size(200, 36) };
            var openGame = new FlatButton("Open", false) { Size = new Size(90, 36), Location = new Point(210, 0) };
            gbtns.Controls.AddRange(new Control[] { change, openGame });
            game.Controls.AddRange(new Control[] { gameDirLabel, gbtns });
            game.Stack();
            change.Click += (s, e) => ChangeGameDir();
            openGame.Click += (s, e) => { var gd = model.GameDir; if (gd != null && Directory.Exists(gd)) Util.Open(gd); };
            UpdateGameDirLabel();

            var fixes = new Card("Fixes", null);
            fixes.Controls.Add(ToolRow("NVIDIA shader fix", "Prevents the common 0x887A0005 Device Lost crash. Needed once; again if crashes return after a driver update.",
                new FlatButton("Run (2048 MB)", false) { Size = new Size(150, 34) }, () => NvProfile(2048),
                new FlatButton("8 GB cards: 1024", false) { Size = new Size(150, 34) }, () => NvProfile(1024)));
            fixes.Controls.Add(ToolRow("Logs zip", "Packs the latest logs and settings into a zip for a bug report. Check it for personal info before sharing.",
                new FlatButton("Make logs zip", false) { Size = new Size(150, 34) }, ZipLogs, null, null));
            fixes.Stack();

            var folders = new Card("Folders and files", null);
            folders.Controls.Add(ToolRow("Larp folder", model.LarpDir, new FlatButton("Open", false) { Size = new Size(100, 34) }, () => Util.Open(model.LarpDir), null, null));
            folders.Controls.Add(ToolRow("Logs folder", model.LogsDir, new FlatButton("Open", false) { Size = new Size(100, 34) }, () => { Directory.CreateDirectory(model.LogsDir); Util.Open(model.LogsDir); }, null, null));
            folders.Controls.Add(ToolRow("settings.ini", "Edit by hand in Notepad, then press Reload.",
                new FlatButton("Notepad", false) { Size = new Size(100, 34) }, () => { if (File.Exists(model.SettingsIni)) Process.Start("notepad.exe", "\"" + model.SettingsIni + "\""); },
                new FlatButton("Reload", false) { Size = new Size(100, 34) }, ReloadFromFiles));
            folders.Stack();

            var about = new Card("About", null);
            about.Controls.Add(new Label2("Riptide 1.0  \u00b7  a launcher for " + model.BuildName + ". Riptide only edits options.ini and settings.ini and starts Larp's own launch script; it contains no game files.", Theme.Body, Theme.Muted) { Height = 44, TextAlign = ContentAlignment.TopLeft });
            about.Stack();

            page.Controls.AddRange(new Control[] { game, fixes, folders, about });
            return page;
        }

        Control ToolRow(string title, string desc, FlatButton b1, Action a1, FlatButton b2, Action a2)
        {
            var row = new Panel { Height = 58, BackColor = Theme.Panel, Margin = new Padding(0) };
            row.Paint += (s, e) => { using (var p = new Pen(Color.FromArgb(40, 255, 255, 255))) e.Graphics.DrawLine(p, 0, 0, row.Width, 0); };
            var t = new Label2(title, Theme.Bold, Theme.Text) { Location = new Point(0, 8), Size = new Size(400, 22) };
            var d = new Label2(desc, Theme.Small, Theme.Muted) { Location = new Point(0, 30), Size = new Size(500, 20) };
            row.Controls.AddRange(new Control[] { t, d, b1 });
            b1.Click += (s, e) => a1();
            if (b2 != null) { row.Controls.Add(b2); b2.Click += (s, e) => a2(); }
            row.Resize += (s, e) =>
            {
                int x = row.Width;
                if (b2 != null) { x -= b2.Width; b2.Location = new Point(x, 12); x -= 10; }
                x -= b1.Width; b1.Location = new Point(x, 12);
                d.Width = Math.Max(50, x - 20); t.Width = d.Width;
            };
            return row;
        }

        void UpdateGameDirLabel()
        {
            var gd = model.GameDir;
            bool ok = gd != null && File.Exists(Path.Combine(gd, "game_scarlett_master.exe"));
            gameDirLabel.Text = gd == null ? "Not set." : gd + (ok ? "" : "   (game_scarlett_master.exe not found here)");
            gameDirLabel.ForeColor = ok ? Theme.Text : Theme.Amber;
        }

        void ChangeGameDir()
        {
            using (var fb = new FolderBrowserDialog { Description = "Pick the game folder (the one with game_scarlett_master.exe)" })
            {
                var gd = model.GameDir; if (gd != null && Directory.Exists(gd)) fb.SelectedPath = gd;
                if (fb.ShowDialog(this) != DialogResult.OK) return;
                if (!File.Exists(Path.Combine(fb.SelectedPath, "game_scarlett_master.exe"))) { Dialog.Error("That folder has no game_scarlett_master.exe."); return; }
                File.WriteAllText(model.GameDirFile, fb.SelectedPath + "\r\n", new UTF8Encoding(true));
                UpdateGameDirLabel();
                Status("Game folder set.");
            }
        }

        void NvProfile(int mb)
        {
            if (!Dialog.Ask(string.Format("This runs \"larp.exe nv-profile --mb {0}\" as administrator to change a setting in your NVIDIA driver profile. Windows will ask for permission.\n\nRun it?", mb))) return;
            try
            {
                var p = Process.Start(new ProcessStartInfo(model.LarpExe, "nv-profile --mb " + mb)
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = model.LarpDir });
                p.WaitForExit(60000);
                if (p.HasExited && p.ExitCode == 0) Dialog.Info("Done. The NVIDIA shader heap is set to " + mb + " MB.");
                else Dialog.Error("It did not finish cleanly (exit " + (p.HasExited ? p.ExitCode.ToString() : "still running") + ").");
            }
            catch (System.ComponentModel.Win32Exception) { Status("NVIDIA fix cancelled."); }
            catch (Exception ex) { Dialog.Error(ex.Message); }
        }

        void ZipLogs()
        {
            try
            {
                var psi = new ProcessStartInfo(model.LarpExe, "zip-logs")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = model.LarpDir };
                foreach (var kv in new Dictionary<string, string> { { "LARP_CACHE_DIR", Path.Combine(model.LarpDir, "cache") }, { "LARP_DATA_DIR", Path.Combine(model.LarpDir, "data") } })
                    psi.EnvironmentVariables[kv.Key] = kv.Value;
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(60000);
                    Status("Logs zip made. " + Regex.Replace(o, @"\x1b\[[0-9;]*m", "").Trim().Split('\n').LastOrDefault());
                }
                Directory.CreateDirectory(model.LogsDir);
                Util.Open(model.LogsDir);
            }
            catch (Exception ex) { Dialog.Error(ex.Message); }
        }

        void ReloadFromFiles()
        {
            if (model.DirtyKeys().Count > 0 && !Dialog.Ask("Throw away your unsaved changes and reload the files?")) return;
            model.Load();
            syncing = true;
            foreach (var kv in rows) foreach (var r in kv.Value) r.Combo.SetValue(model.Get(kv.Key));
            syncing = false;
            RefreshDirty();
            UpdateGameDirLabel();
            Status("Reloaded from files.");
        }

        // ---------------- Log
        Control BuildLog()
        {
            var outer = new Panel { BackColor = Theme.Bg, Padding = new Padding(28, 0, 28, 20) };
            var bar = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.Bg };
            var refresh = new FlatButton("Refresh", false) { Icon = Glyph.Refresh, Size = new Size(120, 36), Location = new Point(0, 2) };
            var open = new FlatButton("Open file", false) { Size = new Size(110, 36), Location = new Point(130, 2) };
            logWarnOnly = new Toggle("Warnings and errors only") { Location = new Point(258, 6), Width = 230 };
            logInfo = new Label2("", Theme.Small, Theme.Muted) { Location = new Point(500, 2), Size = new Size(500, 36) };
            bar.Controls.AddRange(new Control[] { refresh, open, logWarnOnly, logInfo });
            refresh.Click += (s, e) => RefreshLog();
            open.Click += (s, e) => { if (File.Exists(model.PlayLog)) Process.Start("notepad.exe", "\"" + model.PlayLog + "\""); };
            logWarnOnly.CheckedChanged += (s, e) => RefreshLog();

            var frame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1) };
            logBox = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill,
                BackColor = Hex2("#010409"), ForeColor = Theme.Text, Font = Theme.Mono, BorderStyle = BorderStyle.None
            };
            Native.Dark(logBox, "DarkMode_Explorer");
            frame.Controls.Add(logBox);
            outer.Controls.Add(frame);
            outer.Controls.Add(bar);
            return outer;
        }

        static Color Hex2(string h) { return ColorTranslator.FromHtml(h); }

        string lastLogStamp;
        void RefreshLog()
        {
            if (!File.Exists(model.PlayLog)) { logBox.Text = "No log yet. Play once."; logInfo.Text = ""; return; }
            var fi = new FileInfo(model.PlayLog);
            var stamp = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks + "|" + logWarnOnly.Checked;
            if (stamp == lastLogStamp) return;
            lastLogStamp = stamp;
            var lines = Util.ReadTail(model.PlayLog, 1500);
            if (logWarnOnly.Checked)
                lines = lines.Where(l => Regex.IsMatch(l, @"\b(WARN|ERROR)\b|exception|crash|exit -?\d", RegexOptions.IgnoreCase)).ToArray();
            bool atEnd = logBox.SelectionStart >= logBox.TextLength - 2 || logBox.TextLength == 0;
            logBox.Text = string.Join("\r\n", lines);
            if (atEnd) { logBox.SelectionStart = logBox.TextLength; logBox.ScrollToCaret(); }
            logInfo.Text = string.Format("{0:0} KB  \u00b7  updated {1}", fi.Length / 1024.0, Util.Ago(fi.LastWriteTime));
        }

        // ---------------- misc
        void RefreshAll()
        {
            RefreshDirty();
            RefreshMemory();
            RefreshLastSession();
            Tick();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (Program.SnapshotDir == null && model.DirtyKeys().Count > 0)
            {
                var r = MessageBox.Show("Save your changes before closing?", "Riptide", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel || (r == DialogResult.Yes && !DoSave())) { e.Cancel = true; return; }
            }
            timer.Stop();
            base.OnFormClosing(e);
        }

        // Test helper: render each page to PNG files.
        public void Snapshot(string dir)
        {
            Directory.CreateDirectory(dir);
            int i = 0;
            foreach (var k in new[] { "play", "graphics", "all", "saves", "tools", "log" })
            {
                ShowPage(k);
                Application.DoEvents();
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(Path.Combine(dir, string.Format("{0}-{1}.png", i++, k)), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
    }

    // ------------------------------------------------------------------ entry
    static class Program
    {
        public static string SnapshotDir;

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => Dialog.Error("Riptide hit an error:\n\n" + e.Exception.Message);

            var exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            var config = new AppConfig(Path.Combine(exeDir, "riptide-config.txt"));

            string larpDir = config.Get("larp_dir", null);
            if (!Model.IsLarpDir(larpDir))
            {
                larpDir = new[] { @"C:\Games\Larp\Larp", Path.Combine(exeDir, "Larp"), Path.Combine(Path.GetDirectoryName(exeDir) ?? exeDir, "Larp"), exeDir }
                    .FirstOrDefault(Model.IsLarpDir);
            }
            if (args.Length >= 2 && args[0] == "--selftest") return SelfTest(larpDir, args[1]);
            if (!Model.IsLarpDir(larpDir))
            {
                using (var fb = new FolderBrowserDialog { Description = "Pick your Larp folder (the one with series-s.cmd and the bin folder)" })
                {
                    while (true)
                    {
                        if (fb.ShowDialog() != DialogResult.OK) return 1;
                        if (Model.IsLarpDir(fb.SelectedPath)) { larpDir = fb.SelectedPath; break; }
                        Dialog.Error("That folder has no bin\\larp.exe and bin\\launch.ps1. Pick the Larp folder.");
                    }
                }
            }
            config.Set("larp_dir", larpDir);

            var model = new Model(larpDir);
            MainForm form;
            try
            {
                model.Load();
                form = new MainForm(model, config);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(exeDir, "riptide-error.txt"), ex.ToString()); } catch { }
                Dialog.Error("Riptide could not start:\n\n" + ex.Message);
                return 3;
            }
            if (args.Length >= 2 && args[0] == "--snapshot")
            {
                SnapshotDir = args[1];
                form.Shown += (s, e) => { form.Snapshot(SnapshotDir); form.Close(); };
            }
            Application.Run(form);
            return 0;
        }

        // Parses the real files and tests line edits on temp copies; writes a report.
        static int SelfTest(string larpDir, string outFile)
        {
            var sb = new StringBuilder();
            try
            {
                var m = new Model(larpDir); m.Load();
                sb.AppendLine("larp dir: " + larpDir);
                sb.AppendLine("settings: " + m.Settings.Count + " in " + string.Join(", ", m.Settings.Select(s => s.Section).Distinct()));
                sb.AppendLine("options: frame_rate=" + m.Get("opt:frame_rate") + " stream_budget=" + m.Get("opt:stream_budget"));
                sb.AppendLine("current upscaler=" + m.Get("upscaler") + " frame_generation=" + m.Get("frame_generation") + " reflex=" + m.Get("reflex") + " sync_interval=" + m.Get("sync_interval"));
                sb.AppendLine("no choices parsed: " + m.Settings.Count(s => s.Options.Count <= 1 && !s.Free));
                sb.AppendLine("game dir: " + m.GameDir);
                foreach (var t in new[] { new[] { m.SettingsIni, "texture_detail", "1 level down" }, new[] { m.OptionsIni, "stream_budget", "2500" } })
                {
                    var tmp = Path.GetTempFileName();
                    File.Copy(t[0], tmp, true);
                    bool bom; var text = Ini.ReadKeep(tmp, out bom);
                    Ini.WriteKeep(tmp, Ini.SetValue(text, t[1], t[2]), bom);
                    var a = File.ReadAllLines(t[0]); var b = File.ReadAllLines(tmp);
                    int diff = 0; string what = "";
                    for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
                    {
                        var x = i < a.Length ? a[i] : null; var y = i < b.Length ? b[i] : null;
                        if (x != y) { diff++; what += "  line " + (i + 1) + ": '" + x + "' -> '" + y + "'\r\n"; }
                    }
                    var ba = File.ReadAllBytes(t[0]); var bb = File.ReadAllBytes(tmp);
                    bool bomSame = (ba.Length >= 3 && ba[0] == 0xEF) == (bb.Length >= 3 && bb[0] == 0xEF);
                    sb.AppendLine(string.Format("edit {0} {1}: lines {2}->{3}, changed {4}, bom kept {5}", Path.GetFileName(t[0]), t[1], a.Length, b.Length, diff, bomSame));
                    sb.Append(what);
                    File.Delete(tmp);
                }
                // Full Model.Save round trip on a throwaway copy of both files.
                var tmpDir = Path.Combine(Path.GetTempPath(), "riptide-test-" + Guid.NewGuid().ToString("N"));
                var tmpLarp = Path.Combine(tmpDir, "Larp");
                Directory.CreateDirectory(Path.Combine(tmpLarp, @"data\" + Model.TitleId));
                File.Copy(m.OptionsIni, Path.Combine(tmpLarp, "options.ini"));
                File.Copy(m.SettingsIni, Path.Combine(tmpLarp, @"data\" + Model.TitleId + @"\settings.ini"));
                var tm = new Model(tmpLarp); tm.Load();
                tm.Current["opt:frame_rate"] = "40"; tm.Current["motion_blur"] = "off";
                var err = tm.Save();
                var tm2 = new Model(tmpLarp); tm2.Load();
                sb.AppendLine(string.Format("save round trip: err={0} frame_rate={1} motion_blur={2} dirty_after={3} backup_made={4}",
                    err ?? "none", tm2.Get("opt:frame_rate"), tm2.Get("motion_blur"), tm.DirtyKeys().Count,
                    Directory.Exists(Path.Combine(tmpDir, "save-backups"))));
                tm2.Current["opt:frame_rate"] = "45";
                sb.AppendLine("bad value rejected: " + (tm2.Save() ?? "NOT REJECTED"));
                Directory.Delete(tmpDir, true);
                File.WriteAllText(outFile, sb.ToString());
                return 0;
            }
            catch (Exception ex) { File.WriteAllText(outFile, sb + "\r\nFAILED: " + ex); return 2; }
        }
    }
}
