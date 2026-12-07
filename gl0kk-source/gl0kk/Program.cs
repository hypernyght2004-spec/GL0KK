// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK: a game launcher for foxhound. One window for everything: start the game, its settings (with AMD FSR 4
// and FSR 3 frame generation as plain choices), the frame rate and what limits it while playing (Foxhound
// Monitor's recording, overlay and reports), and the saves.
//
// Built (build.py) together with foxhound's launcher (launcher\Launcher.cs: settings store, environment
// switches, the preparation of shaders and pipelines, the F1 menu) and Foxhound Monitor (monitor\Monitor.cs:
// frame lines, threads, GPU, memory, overlay, reports, saves), both unchanged. C# 5: the compiler of the .NET
// Framework every Windows 10/11 has.
//
// Options: --play, --prepare, --game <folder>   as foxhound's launcher
//          --snapshot <png> [--page start|live|grafik|saves|system]   draw a page into a PNG and end
//                                               (nothing is saved, started or recorded)
//          --size <w>x<h>                       with --snapshot: the work area the window fills (2560x1368)
//          --make-icon <ico>                    write the program's icon
//          --get-streamline <file>              NVIDIA's Streamline fetched and checked as GL0KK offers it on a GeForce
//                                               RTX card (no question, no setting changed); what happened into <file>
//          --remove-streamline                  the folder of a fetched Streamline goes
//          --new-keys <file>                    the owner's key pair (once; private key in AppData\Local\GL0KK-owner)
//          --make-key <name> --pc <code> --out <file>    a player's key for the PC with that code (owner only;
//                                               --pc any: a key for every PC, which can be passed on)
//          --check-key <key> --out <file>       what this GL0KK says of a key on this PC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("GL0KK")]
[assembly: AssemblyProduct("GL0KK")]
[assembly: AssemblyDescription("GL0KK - game launcher")]
[assembly: AssemblyCompany("GL0KK")]
[assembly: AssemblyCopyright("Copyright (C) 2026 GL0KK Team. GPL-3.0-or-later")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace GL0KK
{
    static class Program
    {
        /// Drawing a page for --snapshot: no store saved, no game, no recording, no hotkey, no overlay.
        public static bool Snapshot;
        /// --snapshot with --card "<name>;<GB>": the pages drawn as on that card (nothing else changes).
        public static Foxhound.Card FakeCard;
        /// --trial: as a snapshot (nothing saved or started), but with the live recording's start and its check of the
        /// PC before a game; the Live page after some seconds into a PNG, its words into a .txt beside it.
        public static bool Trial;
        /// Where the window goes (design B: the screen's working area, so the taskbar stays seen); --snapshot: --size.
        public static Rectangle Area;
        public const string Version = "1.3";

        [STAThread]
        static int Main(string[] args)
        {
            string snap = null, page = "start", icon = null, test = null, trial = null, reportLog = null, reportOut = null;
            string getStreamline = null;
            bool removeStreamline = false;
            string newKeys = null, makeKey = null, checkKey = null, pcCode = null, outFile = null;
            string applyFrom = null, applyTo = null, applyPid = null, signZip = null, signVersion = null, signNotes = null, updateTest = null;
            List<string> rest = new List<string>();
            string size = "2560x1368";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--snapshot" && i + 1 < args.Length) snap = args[++i];
                else if (args[i] == "--page" && i + 1 < args.Length) page = args[++i];
                else if (args[i] == "--size" && i + 1 < args.Length) size = args[++i];
                else if (args[i] == "--make-icon" && i + 1 < args.Length) icon = args[++i];
                else if (args[i] == "--selftest" && i + 1 < args.Length) test = args[++i];
                else if (args[i] == "--get-streamline" && i + 1 < args.Length) getStreamline = args[++i];
                else if (args[i] == "--remove-streamline") removeStreamline = true;
                else if (args[i] == "--new-keys" && i + 1 < args.Length) newKeys = args[++i];
                else if (args[i] == "--make-key" && i + 1 < args.Length) makeKey = args[++i];
                else if (args[i] == "--check-key" && i + 1 < args.Length) checkKey = args[++i];
                else if (args[i] == "--pc" && i + 1 < args.Length) pcCode = args[++i];
                else if (args[i] == "--out" && i + 1 < args.Length) outFile = args[++i];
                else if (args[i] == "--apply-update" && i + 3 < args.Length) { applyFrom = args[++i]; applyTo = args[++i]; applyPid = args[++i]; }
                else if (args[i] == "--sign-update" && i + 1 < args.Length) signZip = args[++i];
                else if (args[i] == "--version" && i + 1 < args.Length) signVersion = args[++i];
                else if (args[i] == "--notes" && i + 1 < args.Length) signNotes = args[++i];
                else if (args[i] == "--update-test" && i + 1 < args.Length) updateTest = args[++i];
                else if (args[i] == "--card" && i + 1 < args.Length)
                {
                    string[] c = args[++i].Split(';');
                    FakeCard = new Foxhound.Card();
                    FakeCard.Name = c[0];
                    double gb;
                    if (c.Length > 1 && double.TryParse(c[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out gb)) FakeCard.Gb = gb;
                }
                else if (args[i] == "--trial" && i + 1 < args.Length) trial = args[++i];
                else if (args[i] == "--report-test" && i + 2 < args.Length) { reportLog = args[++i]; reportOut = args[++i]; }
                else rest.Add(args[i]);
            }
            // (A card named with --card only for pictures of the pages.)
            if (snap == null) FakeCard = null;
            try { Win.SetProcessDPIAware(); }
            catch (Exception) { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Gl.Init();
            if (icon != null)
            {
                IconMaker.Save(icon);
                return 0;
            }
            // --apply-update <from> <to> <pid>: an update put in place once GL0KK has ended, then started (Update.cs).
            if (applyFrom != null) return Updater.ApplyTool(applyFrom, applyTo, applyPid);
            // --sign-update <zip> --version <x.y> --notes <file> --out <log>: on the owner's PC, an update's manifest and
            // its signature beside the ZIP (Update.cs).
            if (signZip != null && outFile != null) return Updater.SignTool(signZip, signVersion, signNotes, outFile);
            // --update-test <out>: the newest release as GL0KK sees it, its package downloaded and checked, not put in place.
            if (updateTest != null) return Updater.TestTool(updateTest);
            // --report-test <log> <out>: the report a session of that log alone would get (for checking its text).
            if (reportLog != null)
            {
                MonitorFolders();
                System.IO.File.WriteAllText(reportOut, FoxhoundMonitor.Report.SelfTest(reportLog), new System.Text.UTF8Encoding(false));
                return 0;
            }
            if (test != null)
            {
                Snapshot = true;
                MonitorFolders();
                SelfTest.Run(test);
                return 0;
            }
            if (getStreamline != null)
            {
                System.Text.StringBuilder o = new System.Text.StringBuilder();
                DateTime began = DateTime.Now;
                long shown = -1;
                string why;
                string folder = StreamlineGet.Get(delegate(long a, long b, string step)
                {
                    long tenth = a * 10 / Math.Max(1, b);
                    if (tenth == shown && step == "Downloading") return;
                    shown = tenth;
                    o.AppendLine(step + ": " + (a >> 20) + " of " + (b >> 20) + " MB after " + (int)(DateTime.Now - began).TotalSeconds + " s");
                }, delegate { return false; }, out why);
                o.AppendLine(folder != null ? "OK after " + (int)(DateTime.Now - began).TotalSeconds + " s" : "FAILED: " + why);
                if (folder != null)
                    foreach (string f in Directory.GetFiles(folder))
                        o.AppendLine("  " + Path.GetFileName(f) + " " + new FileInfo(f).Length + (f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? " " + (StreamlineGet.Signed(f) ?? "signed by NVIDIA") : ""));
                File.WriteAllText(getStreamline, o.ToString());
                return folder != null ? 0 : 1;
            }
            if (newKeys != null) return Access.NewKeysTool(newKeys);
            if (makeKey != null && outFile != null) return Access.MakeKeyTool(makeKey, pcCode, outFile);
            if (checkKey != null && outFile != null) return Access.CheckKeyTool(checkKey, outFile);
            if (removeStreamline)
            {
                try
                {
                    if (Directory.Exists(StreamlineGet.Root)) Directory.Delete(StreamlineGet.Root, true);
                    return 0;
                }
                catch (Exception) { return 1; }
            }
            if (trial != null)
            {
                Snapshot = true;
                Trial = true;
                MonitorFolders();
                using (MainWindow w = new MainWindow(rest.ToArray())) w.TrialRun(trial, 8);
                return 0;
            }
            MonitorFolders();
            // --snapshot <png> --page key: the window that asks for the key, with a key pasted that is not valid.
            if (snap != null && page == "key")
            {
                using (KeyDialog d = new KeyDialog("this key is made for another PC"))
                {
                    d.Pretend(Access.Prefix + "AQ7cWn0AASNFZ4mrze8GTWF4LXRlc3QgYnV0IG5vdCB2YWxpZA");
                    d.StartPosition = FormStartPosition.Manual;
                    d.Location = new Point(-32000, -32000);
                    d.Show();
                    Application.DoEvents();
                    d.Refresh();
                    using (Bitmap b = new Bitmap(d.Width, d.Height))
                    {
                        d.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        b.Save(snap, ImageFormat.Png);
                    }
                    d.Hide();
                }
                return 0;
            }
            // --snapshot <png> --page firststart|pipes: the question before the game at the first start with the engine;
            // GL0KK's panel over the game with a count of pipelines (the first load of the game world).
            if (snap != null && (page == "firststart" || page == "pipes"))
            {
                Snapshot = true;
                Gl.Init(Gl.ZoomFor(new Size(2560, 1368)));
                using (Form d = page == "firststart" ? (Form)new FirstStartDialog() : new InGamePanel())
                {
                    InGamePanel panel = d as InGamePanel;
                    if (panel != null) panel.Pretend(14321, 23512, false, true);
                    d.StartPosition = FormStartPosition.Manual;
                    d.Location = new Point(-32000, -32000);
                    d.Show();
                    Application.DoEvents();
                    d.Refresh();
                    using (Bitmap b = new Bitmap(d.Width, d.Height))
                    {
                        d.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        b.Save(snap, ImageFormat.Png);
                    }
                    d.Hide();
                }
                return 0;
            }
            // --snapshot <png> --page dlss: the window of the DLSS download, half done (nothing is fetched).
            if (snap != null && page == "dlss")
            {
                using (StreamlineDialog d = new StreamlineDialog())
                {
                    d.Pretend(StreamlineGet.Size / 2, "Downloading");
                    d.StartPosition = FormStartPosition.Manual;
                    d.Location = new Point(-32000, -32000);
                    d.Show();
                    Application.DoEvents();
                    d.Refresh();
                    using (Bitmap b = new Bitmap(d.Width, d.Height))
                    {
                        d.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        b.Save(snap, ImageFormat.Png);
                    }
                    d.Hide();
                }
                return 0;
            }
            if (snap != null)
            {
                Snapshot = true;
                int sw = 2560, sh = 1368;
                string[] wh = size.Split('x');
                if (wh.Length == 2) { int.TryParse(wh[0], out sw); int.TryParse(wh[1], out sh); }
                Area = new Rectangle(0, 0, Math.Max(800, sw), Math.Max(600, sh));
                Gl.Init(Gl.ZoomFor(Area.Size));
                using (MainWindow w = new MainWindow(rest.ToArray())) return w.RenderTo(snap, page) ? 0 : 1;
            }
            bool first;
            // The same lock as foxhound's launcher: both keep launcher.ini in memory and save it whole.
            using (Mutex one = new Mutex(true, "FoxhoundLauncher-7c1e", out first))
            {
                if (!first)
                {
                    MessageBox.Show("GL0KK is already open.", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Area = Screen.FromPoint(Cursor.Position).WorkingArea;
                Gl.Init(Gl.ZoomFor(Area.Size));
                Application.Run(new MainWindow(rest.ToArray()));
            }
            return 0;
        }

        /// Foxhound Monitor's folders, as its own start sets them.
        static void MonitorFolders()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            FoxhoundMonitor.Program.LogsDir = Path.Combine(local, "foxhound", "logs");
            FoxhoundMonitor.Program.OutDir = Path.Combine(local, "foxhound", "monitor");
            FoxhoundMonitor.Program.DataRoot = Path.Combine(local, "victory");
            FoxhoundMonitor.Program.LauncherIni = Path.Combine(local, "foxhound", "launcher.ini");
            // GL0KK 1.4: the engine's game is recorded too (its FPS from its window's title, build14.py lets the
            // monitor read its "| GL0KK <fps> fps ..."), and the overlay shows over it.
            FoxhoundMonitor.Program.ProcessNames = new string[] { "victory", "victory-diag", "GL0KK-Engine" };
            if (!Snapshot)
            {
                try { Directory.CreateDirectory(FoxhoundMonitor.Program.OutDir); }
                catch (Exception) { }
            }
            try { FoxhoundMonitor.Hardware.Read(); }
            catch (Exception) { }
        }
    }

    static class Win
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr h, string app, string ids);

        /// Moves the window as its title bar would.
        public static void Drag(Form f)
        {
            ReleaseCapture();
            SendMessage(f.Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }

        /// Windows 11: round corners and a dark frame; elsewhere nothing.
        public static void Round(Form f) { Round(f, true); }

        /// (`round` false: square corners, as on a window that fills the screen.)
        public static void Round(Form f, bool round)
        {
            try
            {
                int corner = round ? 2 : 1;
                DwmSetWindowAttribute(f.Handle, 33, ref corner, 4);
                int dark = 1;
                DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);
            }
            catch (Exception) { }
        }

        /// Dark scroll bars (Windows 10 1809 and later).
        public static void Dark(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
            catch (Exception) { }
        }
    }

    /// GL0KK's look: colours, fonts, and the drawing every part shares.
    static class Gl
    {
        public static float K = 1f, Z = 1f;
        /// Design B (6 December 2026): no glows, no orbs.
        public static bool Flat = true;
        public static Color Bg, Side, Card, CardHi, Well, Line, Text, Sub, Mute, A1, A2, A3, Good, Warn, Bad, OnAccent, Edge2, Link;
        public static string HeadFamily, NumFamily, LogoFamily, IconFamily;
        public static Font Body, BodyBold, BodyLarge, Small, SmallBold, Caps, Heading, Nav, NavBold, H1, H2, H3, Display, Num, NumBig, NumHuge,
            Button, ButtonBig, Mono;
        public static Font Icon, IconSmall, IconBig, IconHuge;

        // Segoe MDL2 Assets / Segoe Fluent Icons
        public const string GPlay = "", GHome = "", GLive = "", GDisplay = "", GGame = "", GSettings = "",
            GClose = "", GMin = "", GDown = "", GCheck = "", GBolt = "", GVideo = "", GStar = "",
            GFolder = "", GRefresh = "", GWarn = "", GInfo = "", GSave = "", GFlag = "", GDoc = "",
            GChip = "", GStop = "", GKey = "", GLink = "", GAdd = "", GSpeed = "", GEye = "";

        static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        public static void Init() { Init(1f); }

        /// Design B (6 December 2026): one cyan accent on near black, flat cards. `zoom` makes everything larger with
        /// the screen the window fills (the start page's sizes are for 1440 x 900 at the screen's scaling).
        public static void Init(float zoom)
        {
            Z = zoom;
            K = Foxhound.Scaling.Dpi / 96f * Z;
            Bg = Hex(0x0A0C11); Side = Hex(0x0C0E14); Card = Hex(0x11141B); CardHi = Hex(0x161A23); Well = Hex(0x0D1016);
            Line = Hex(0x1F2430); Edge2 = Hex(0x2A3040); Text = Hex(0xE8EAF0); Sub = Hex(0xA3ABBD); Mute = Hex(0x8B93A6);
            A1 = Hex(0x38D9F5); A2 = Hex(0x38D9F5); A3 = Hex(0x38D9F5); OnAccent = Hex(0x04141A); Link = Hex(0x7FE3F7);
            Good = Hex(0x7FE0AE); Warn = Hex(0xF5C542); Bad = Hex(0xF87171);
            HashSet<string> have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (InstalledFontCollection fonts = new InstalledFontCollection())
                    foreach (FontFamily f in fonts.Families) have.Add(f.Name);
            }
            catch (Exception) { }
            HeadFamily = Pick(have, "Bahnschrift SemiBold", "Segoe UI Semibold");
            NumFamily = Pick(have, "Bahnschrift", "Segoe UI");
            LogoFamily = Pick(have, "Bahnschrift SemiBold", "Segoe UI Black");
            IconFamily = Pick(have, "Segoe Fluent Icons", "Segoe MDL2 Assets");
            string body = Pick(have, "Segoe UI", "Tahoma"), bold = Pick(have, "Segoe UI Semibold", "Segoe UI");
            float z = Z;
            Body = new Font(body, 10f * z);
            BodyBold = new Font(bold, 10f * z);
            BodyLarge = new Font(body, 12f * z);
            Small = new Font(body, 8.75f * z);
            SmallBold = new Font(bold, 8.75f * z);
            Caps = new Font(bold, 7.75f * z);
            Heading = new Font(bold, 9.75f * z);
            Nav = new Font(body, 11f * z);
            NavBold = new Font(bold, 11f * z);
            H1 = new Font(HeadFamily, 27f * z);
            H2 = new Font(HeadFamily, 17f * z);
            H3 = new Font(HeadFamily, 11.5f * z);
            Display = new Font(HeadFamily, 38f * z);
            Num = new Font(HeadFamily, 19f * z);
            NumBig = new Font(HeadFamily, 30f * z);
            NumHuge = new Font(HeadFamily, 46f * z);
            Button = new Font(HeadFamily, 10.5f * z);
            ButtonBig = new Font(HeadFamily, 15f * z);
            Mono = new Font(Pick(have, "Cascadia Mono", "Consolas"), 9.5f * z);
            Icon = new Font(IconFamily, 12f * z);
            IconSmall = new Font(IconFamily, 10f * z);
            IconBig = new Font(IconFamily, 15f * z);
            IconHuge = new Font(IconFamily, 22f * z);
        }

        /// The zoom for a window that fills `area` (pixels): 1 where the screen's scaling leaves 1440 x 900, more on a
        /// larger screen, a little less (down to 0.85) on a small one.
        public static float ZoomFor(Size area)
        {
            float dpi = Foxhound.Scaling.Dpi / 96f;
            float z = Math.Min(area.Width / dpi / 1440f, area.Height / dpi / 900f);
            return Math.Max(0.85f, Math.Min(2.4f, z));
        }

        static string Pick(HashSet<string> have, string want, string otherwise) { return have.Contains(want) ? want : otherwise; }

        public static int P(float v) { return (int)Math.Round(v * K); }
        public static Rectangle R(float x, float y, float w, float h) { return new Rectangle(P(x), P(y), P(w), P(h)); }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d < 1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Hq(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Alpha(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }

        public const TextFormatFlags LeftMid = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        public const TextFormatFlags RightMid = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        public const TextFormatFlags Wrap = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;

        public static void Write(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(s)) return;
            TextRenderer.DrawText(g, s, f, r, c, flags);
        }

        public static Size Measure(string s, Font f)
        {
            return string.IsNullOrEmpty(s) ? Size.Empty : TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        public static void Glyph(Graphics g, string glyph, Font f, Color c, Rectangle r)
        {
            if (string.IsNullOrEmpty(glyph)) return;
            TextRenderer.DrawText(g, glyph, f, r, c, Center);
        }

        /// A soft glow around `r`: rings of the colour, fading outwards.
        public static void Glow(Graphics g, RectangleF r, float radius, Color c, int strength, float spread)
        {
            if (Flat) return;
            int layers = 10;
            for (int i = layers; i >= 1; i--)
            {
                float grow = spread * i / layers;
                RectangleF o = RectangleF.Inflate(r, grow, grow);
                int a = (int)(strength * (1f - (float)i / (layers + 1)) / layers * 2.2f);
                using (GraphicsPath p = Round(o, radius + grow))
                using (SolidBrush b = new SolidBrush(Alpha(c, a)))
                    g.FillPath(b, p);
            }
        }

        /// A radial glow: the colour at the centre, nothing at the edge.
        public static void Orb(Graphics g, float cx, float cy, float rx, float ry, Color c, int alpha)
        {
            if (Flat) return;
            if (rx < 2 || ry < 2) return;
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterColor = Alpha(c, alpha);
                    b.SurroundColors = new Color[] { Alpha(c, 0) };
                    Blend blend = new Blend();
                    blend.Factors = new float[] { 0f, 0.35f, 0.75f, 1f };
                    blend.Positions = new float[] { 0f, 0.35f, 0.7f, 1f };
                    b.Blend = blend;
                    g.FillPath(b, p);
                }
            }
        }

        /// "GL0KK" as a path, its zero with a slash (no O); `slash` gets the slash, to be filled after the letters.
        public static GraphicsPath Mark(float em, PointF at, out GraphicsPath slash)
        {
            GraphicsPath text = new GraphicsPath(FillMode.Winding);
            slash = new GraphicsPath(FillMode.Winding);
            using (FontFamily f = new FontFamily(LogoFamily))
            {
                float x = at.X;
                foreach (string part in new string[] { "GL", "0", "KK" })
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddString(part, f, (int)FontStyle.Bold, em, new PointF(x, at.Y), StringFormat.GenericTypographic);
                        RectangleF b = p.GetBounds();
                        if (part == "0")
                        {
                            float w = b.Width, h = b.Height, t = Math.Max(1f, w * 0.17f);
                            PointF a = new PointF(b.X + w * 0.27f, b.Bottom - h * 0.25f), c = new PointF(b.Right - w * 0.27f, b.Y + h * 0.25f);
                            float dx = c.X - a.X, dy = c.Y - a.Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
                            float nx = -dy / len * t / 2, ny = dx / len * t / 2;
                            slash.AddPolygon(new PointF[] { new PointF(a.X + nx, a.Y + ny), new PointF(c.X + nx, c.Y + ny), new PointF(c.X - nx, c.Y - ny), new PointF(a.X - nx, a.Y - ny) });
                        }
                        text.AddPath(p, false);
                        x = b.Right + em * 0.07f;
                    }
            }
            return text;
        }

        /// The mark in parts to colour: the letters (returned), the zero, its slash.
        public static GraphicsPath Mark(float em, PointF at, out GraphicsPath zero, out GraphicsPath slash)
        {
            GraphicsPath letters = new GraphicsPath(FillMode.Winding);
            zero = new GraphicsPath(FillMode.Winding);
            slash = new GraphicsPath(FillMode.Winding);
            using (FontFamily f = new FontFamily(LogoFamily))
            {
                float x = at.X;
                foreach (string part in new string[] { "GL", "0", "KK" })
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddString(part, f, (int)FontStyle.Bold, em, new PointF(x, at.Y), StringFormat.GenericTypographic);
                        RectangleF b = p.GetBounds();
                        if (part == "0")
                        {
                            float w = b.Width, h = b.Height, t = Math.Max(1f, w * 0.17f);
                            PointF a = new PointF(b.X + w * 0.27f, b.Bottom - h * 0.25f), c = new PointF(b.Right - w * 0.27f, b.Y + h * 0.25f);
                            float dx = c.X - a.X, dy = c.Y - a.Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
                            float nx = -dy / len * t / 2, ny = dx / len * t / 2;
                            slash.AddPolygon(new PointF[] { new PointF(a.X + nx, a.Y + ny), new PointF(c.X + nx, c.Y + ny), new PointF(c.X - nx, c.Y - ny), new PointF(a.X - nx, a.Y - ny) });
                            zero.AddPath(p, false);
                        }
                        else letters.AddPath(p, false);
                        x = b.Right + em * 0.07f;
                    }
            }
            return letters;
        }

        public static Color ForFps(double fps)
        {
            if (double.IsNaN(fps)) return Mute;
            return fps >= 29 ? Good : fps >= 24 ? Warn : Bad;
        }
    }

    /// The program's icon: the mark on a violet-to-cyan tile, at every size Windows asks for.
    static class IconMaker
    {
        public static Bitmap Draw(int size)
        {
            Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                Gl.Hq(g);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float pad = Math.Max(0.5f, size * 0.03f), radius = size * 0.23f;
                RectangleF r = new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad);
                using (GraphicsPath p = Gl.Round(r, radius))
                using (LinearGradientBrush br = new LinearGradientBrush(r, Gl.A1, Gl.A2, 45f))
                    g.FillPath(br, p);
                float edge = Math.Max(1f, size * 0.075f);
                RectangleF inner = RectangleF.Inflate(r, -edge, -edge);
                using (GraphicsPath p = Gl.Round(inner, Math.Max(1f, radius - edge)))
                using (SolidBrush d = new SolidBrush(Color.FromArgb(245, 9, 12, 22)))
                    g.FillPath(d, p);
                string mark = size >= 40 ? "GK" : "G";
                using (FontFamily family = new FontFamily(Gl.LogoFamily))
                using (GraphicsPath text = new GraphicsPath())
                {
                    float em = size * (mark.Length == 1 ? 0.62f : 0.46f);
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    text.AddString(mark, family, (int)FontStyle.Bold, em, inner, sf);
                    RectangleF tb = text.GetBounds();
                    using (Matrix m = new Matrix())
                    {
                        m.Translate(inner.X + inner.Width / 2 - (tb.X + tb.Width / 2), inner.Y + inner.Height / 2 - (tb.Y + tb.Height / 2));
                        text.Transform(m);
                    }
                    using (LinearGradientBrush tbr = new LinearGradientBrush(inner, Gl.Mix(Gl.A2, Color.White, 0.35f), Gl.Mix(Gl.A1, Color.White, 0.2f), 90f))
                        g.FillPath(tbr, text);
                }
            }
            return b;
        }

        /// An .ico with PNG images (Windows Vista and later read those).
        public static byte[] Ico()
        {
            int[] sizes = { 256, 64, 48, 32, 24, 16 };
            List<byte[]> pngs = new List<byte[]>();
            foreach (int s in sizes)
                using (Bitmap b = Draw(s))
                using (MemoryStream ms = new MemoryStream())
                {
                    b.Save(ms, ImageFormat.Png);
                    pngs.Add(ms.ToArray());
                }
            using (MemoryStream o = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(o))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length);
                    w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (byte[] p in pngs) w.Write(p);
                w.Flush();
                return o.ToArray();
            }
        }

        public static void Save(string path) { File.WriteAllBytes(path, Ico()); }

        public static Icon Make()
        {
            try { return new Icon(new MemoryStream(Ico())); }
            catch (Exception) { return null; }
        }
    }
}
