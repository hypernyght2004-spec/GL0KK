// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK 1.4's start page as a dashboard (design B of 6 December 2026): the expected performance before a start,
// the PC, the presets, the last sessions as bars, what is new; the cells under PLAY; the estimate of the frame
// rate; the engine's sessions read back from its logs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;
using Foxhound;

namespace GL0KK
{
    /// One cell under PLAY: what (Memory), how it is (12,3 GB to spare), its colour (good, warning, bad).
    class Cell
    {
        public string Label, Value;
        public Color Color;
        public bool Ok;

        public Cell(string label, string value, Color color, bool ok)
        {
            Label = label;
            Value = value;
            Color = color;
            Ok = ok;
        }
    }

    /// What the cards of the start page share: their plate, their title in capitals, opening a link or a file.
    static class Dash
    {
        public const string Discord = "https://discord.gg/NxTvFBydUS";

        public static void Card(Graphics g, Control c, float hot)
        {
            RectangleF r = new RectangleF(0.5f, 0.5f, c.Width - 1f, c.Height - 1f);
            using (GraphicsPath p = Gl.Round(r, 18 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Gl.Mix(Gl.Card, Gl.CardHi, hot * 0.6f))) g.FillPath(b, p);
                using (Pen pen = new Pen(Gl.Mix(Gl.Line, Gl.Edge2, hot), Gl.K)) g.DrawPath(pen, p);
            }
        }

        public static void Title(Graphics g, string text, Rectangle r)
        {
            Gl.Write(g, text.ToUpperInvariant(), Gl.Heading, Gl.Sub, r, Gl.LeftMid);
        }

        public static void Open(string target)
        {
            try { Process.Start(target); }
            catch (Exception) { }
        }

        /// "Today", "Yesterday", "Friday", "28 Nov".
        public static string Day(DateTime t)
        {
            if (t.Date == DateTime.Today) return "Today";
            if (t.Date == DateTime.Today.AddDays(-1)) return "Yesterday";
            if (t.Date > DateTime.Today.AddDays(-7)) return t.ToString("dddd", CultureInfo.InvariantCulture);
            return t.ToString("d MMM", CultureInfo.InvariantCulture);
        }

        /// "< 1 min", "7 min", "1 h 05".
        public static string Span(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 60) return "< 1 min";
            int m = (int)(seconds / 60);
            return m < 60 ? m + " min" : (m / 60) + " h " + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// A frame rate as the cards show it: to 5 when it is an estimate of 20 or more.
        public static string Fps(double v, bool rough)
        {
            if (double.IsNaN(v)) return "?";
            if (rough && v >= 20) return ((int)Math.Round(v / 5.0) * 5).ToString(CultureInfo.InvariantCulture);
            return ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// The frame rate a start will likely bring, before it. The card's class (an RX 9070 XT = 100, with ray tracing;
    /// rough, from public measurements) times what was measured on the development PC (RX 9070 XT, 7800X3D, 1440p,
    /// AMD FSR 4 Balanced, ray tracing on, AMD's frame generation 2x, frame rate 60), scaled by the pixels the scene
    /// draws, limited by the frame rate set and by a small processor; frame generation multiplies what is shown.
    class Estimate
    {
        public double Gpu = double.NaN;        // what the PC could draw a second, without the frame rate's limit
        public double Rendered = double.NaN;   // what the game draws a second
        public double Screen = double.NaN;     // what is shown a second
        public int Mult = 1, Cap = 30;
        public bool Capped, Known;
        public string Tier = "", Resolution = "", Upscaling = "", FrameGen = "", FrameRate = "", RayTracing = "On";
        public readonly List<string> Notes = new List<string>();

        // Measured on 6 December 2026 with the settings above: the engine 43.5-49.5 fps on three 6-minute walks in the city
        // and 48.1 over 32 minutes of fighting; Classic (the layer) 23-29.
        const double EngineAnchor = 47, ClassicAnchor = 26;
        const double AnchorPixels = 2560.0 * 1440 * 0.58 * 0.58;

        // More exact names first (a "4070 Ti SUPER" before the "4070 Ti", that before the "4070").
        static readonly string[,] Classes = {
            { @"RTX\s*5090", "190" }, { @"RTX\s*4090", "165" }, { @"RTX\s*5080", "130" }, { @"RTX\s*4080\s*SUPER", "120" },
            { @"RTX\s*4080", "115" }, { @"RTX\s*5070\s*Ti", "110" }, { @"RTX\s*4070\s*Ti\s*SUPER", "100" }, { @"RTX\s*4070\s*Ti", "92" },
            { @"RTX\s*5070", "88" }, { @"RTX\s*4070\s*SUPER", "85" }, { @"RTX\s*3090\s*Ti", "85" }, { @"RTX\s*3090", "78" },
            { @"RTX\s*3080\s*Ti", "75" }, { @"RTX\s*4070", "72" }, { @"RTX\s*3080", "68" }, { @"RTX\s*5060\s*Ti", "62" },
            { @"RTX\s*4060\s*Ti", "55" }, { @"RTX\s*3070\s*Ti", "55" }, { @"RTX\s*5060", "52" }, { @"RTX\s*3070", "50" },
            { @"RTX\s*2080\s*Ti", "45" }, { @"RTX\s*4060", "45" }, { @"RTX\s*3060\s*Ti", "44" }, { @"RTX\s*2080", "36" },
            { @"RTX\s*3060", "35" }, { @"RTX\s*2070", "31" }, { @"RTX\s*2060", "25" }, { @"RTX\s*3050", "22" },
            { @"RX\s*9070\s*XT", "100" }, { @"RX\s*9070\s*GRE", "75" }, { @"RX\s*9070", "90" }, { @"RX\s*9060\s*XT", "58" },
            { @"RX\s*9060", "50" }, { @"RX\s*7900\s*XTX", "85" }, { @"RX\s*7900\s*XT", "72" }, { @"RX\s*7900\s*GRE", "62" },
            { @"RX\s*7800\s*XT", "56" }, { @"RX\s*7700", "46" }, { @"RX\s*7600", "32" }, { @"RX\s*6950\s*XT", "52" },
            { @"RX\s*6900\s*XT", "48" }, { @"RX\s*6800\s*XT", "45" }, { @"RX\s*6800", "38" }, { @"RX\s*6750", "33" },
            { @"RX\s*6700", "31" }, { @"RX\s*66[05]0", "24" }, { @"Arc\s*B580", "45" }, { @"Arc\s*B570", "40" },
            { @"Arc\s*A770", "38" }, { @"Arc\s*A750", "33" } };

        static double Class(string name)
        {
            for (int i = 0; i < Classes.GetLength(0); i++)
                if (Regex.IsMatch(name, Classes[i, 0], RegexOptions.IgnoreCase))
                {
                    double v = double.Parse(Classes[i, 1], CultureInfo.InvariantCulture);
                    if (name.IndexOf("Laptop", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Mobile", StringComparison.OrdinalIgnoreCase) >= 0) v *= 0.65;
                    return v;
                }
            return double.NaN;
        }

        static string Gb(double v) { return v.ToString("0", CultureInfo.InvariantCulture); }

        public static Estimate For(Store s, Card c, bool engine)
        {
            Estimate e = new Estimate();
            // (GL0KK 1.4.6: the ultrawide sizes too; the Classic renderer shows 1440p for them)
            string res = s.Get("resolution", "1440");
            if (!engine && Setup.Ultrawide(res)) res = "1440";
            int w = Setup.ResWidth(res), h = Setup.ResHeight(res);
            e.Resolution = Setup.ResWords(res);
            string u = Setup.Upscale(s, c);
            bool dlss = Setup.Dlss(s, c);
            // ("off": the game's own upscaling, about three quarters of the output)
            double scale = u == "dlaa" ? 1.0 : u == "off" ? 0.75 : u == "quality" ? 0.667 : u == "performance" ? 0.5 : 0.58;
            e.Upscaling = u == "off" ? "The game's own" : (dlss ? "DLSS" : "AMD " + Setup.FsrName(c)) + " · " + Setup.Mode(u);
            string fg = Setup.Framegen(s);
            int cap, shown;
            if (!int.TryParse(Setup.FpsWords(s), NumberStyles.Integer, CultureInfo.InvariantCulture, out cap)) cap = 30;
            if (!int.TryParse(Setup.ScreenFps(s, c), NumberStyles.Integer, CultureInfo.InvariantCulture, out shown)) shown = cap;
            e.Cap = cap;
            e.Mult = Math.Max(1, shown / Math.Max(1, cap));
            e.FrameGen = fg == "0" ? "Off" : Setup.FramegenWords(fg) + (e.Mult > 1 ? " · " + e.Mult + "×" : "");
            e.FrameRate = cap + " fps" + (s.Get("fps", "title") == "title" ? " (the game's)" : "");
            // GL0KK 1.4.6: the Quality page's Ray tracing, the engine's; Classic has none (an estimate replaces the indirect
            // light there: Graphics -> Dark areas). Before, this row said "On" for both.
            string rt = TitleSettings.RtMode(s);
            e.RayTracing = !engine ? "Off (Classic)" : rt == "off" ? "Off" : rt == "reduced" ? "Reduced" : "On";
            double cls = Class(c.Name ?? "");
            e.Known = !double.IsNaN(cls);
            if (!e.Known) return e;
            double pixels = w * (double)h * scale * scale;
            double gpu = (engine ? EngineAnchor : ClassicAnchor) * cls / 100.0 * Math.Pow(AnchorPixels / pixels, 0.75);
            if (e.Mult == 1) gpu *= 1.08;   // without frame generation its cost goes
            // The engine's video memory, measured on 6 December 2026 on a 16 GB card: 10.6-11.6 GB at 1080p (Series S
            // profile, the textures full or two levels down), 12.7 GB at 1440p. Not yet tried on a smaller card.
            bool tightCard = engine && c.Gb > 0 && c.Gb < 12.5;
            if (tightCard)
            {
                gpu *= c.Gb < 10 ? 0.75 : 0.9;
                // (GL0KK 1.4.6: the Quality page's Ray tracing named, 7 December 2026: Off about 1.4 GB less, bench\rt149-*)
                e.Notes.Add("The engine took 11-13 GB of video memory in our tests; with " + Gb(c.Gb) + " GB on the card it can stutter (not tried on such a card yet). Ray tracing “Off” on the Quality page takes about 1.4 GB less.");
            }
            else if (!engine && c.Gb > 0 && c.Gb < 6) { gpu *= 0.7; e.Notes.Add("Only " + Gb(c.Gb) + " GB on the card: textures can load late."); }
            else if (!engine && c.Gb > 0 && c.Gb < 8) { gpu *= 0.85; e.Notes.Add(Gb(c.Gb) + " GB on the card is tight: 1080p suits it best."); }
            else if (res == "4k" && c.Gb > 0 && c.Gb < 12) { gpu *= 0.9; e.Notes.Add("4K with " + Gb(c.Gb) + " GB on the card is tight."); }
            // GL0KK 1.4.6: the engine's ultrawide picture is new: 3440x1440 and 5120x1440 run up to the title screen on an
            // RX 9070 XT (7 December 2026, target\claude\envtest146\UwTest146.cs), its frame rate not measured.
            if (engine && Setup.Ultrawide(res)) e.Notes.Add("Ultrawide is new (tested by us up to the game's title screen): if your copy of the game does not take it, GL0KK goes back to 1440p.");
            int threads = Environment.ProcessorCount;
            double cpu = threads < 8 ? 40 : threads < 12 ? 55 : double.PositiveInfinity;
            if (cpu < gpu && cpu < cap) e.Notes.Add("The processor (" + threads + " threads) may hold it back.");
            double ram = MemoryCheck.RamGb();
            if (!double.IsNaN(ram) && ram > 0 && ram < 15) e.Notes.Add("16 GB of RAM or more is better.");
            else if (engine && !double.IsNaN(ram) && ram > 0 && ram < 24) e.Notes.Add("With " + Gb(ram) + " GB of RAM, close other programs while playing (the engine takes about 10 GB).");
            e.Gpu = Math.Min(gpu, cpu);
            e.Rendered = Math.Min(e.Gpu, cap);
            e.Capped = e.Gpu >= cap;
            e.Screen = e.Rendered * e.Mult;
            e.Tier = e.Gpu >= 45 ? "HIGH" : e.Gpu >= 30 ? "GOOD" : e.Gpu >= 24 ? "OK" : "LOW";
            if (tightCard && c.Gb < 10 && (e.Tier == "HIGH" || e.Tier == "GOOD")) e.Tier = "OK";
            if (e.Capped && cap < 60 && e.Gpu >= cap * 1.35) e.Notes.Add("Room to spare: a frame rate of " + (e.Gpu >= 58 ? "60" : "40") + " should work too (Graphics).");
            return e;
        }
    }

    /// The engine's sessions, read back from GL0KK's logs of it (gl0kk-<yyyyMMdd-HHmmss>.log, the last 8 are kept):
    /// its line every 5 seconds ("47.9 fps, 20.9 ms/frame ..."), times the frames that frame generation adds (the
    /// launcher's first line names it), and the launcher's last line ("# exit <code>").
    static class EngineHistory
    {
        static readonly Regex FpsLine = new Regex(@"(\d+(?:\.\d+)?) fps, \d+(?:\.\d+)? ms/frame", RegexOptions.Compiled);
        static readonly Regex Stamp = new Regex(@"(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)", RegexOptions.Compiled);
        static readonly Dictionary<string, SessionRow> known = new Dictionary<string, SessionRow>();

        public static List<SessionRow> Last(int count)
        {
            List<SessionRow> rows = new List<SessionRow>();
            try
            {
                if (!Directory.Exists(Store.LogDir)) return rows;
                string[] files = Directory.GetFiles(Store.LogDir, "gl0kk-*.log");
                Array.Sort(files, StringComparer.Ordinal);
                for (int i = files.Length - 1; i >= 0 && rows.Count < count; i--)
                {
                    SessionRow r = Read(files[i]);
                    if (r != null) rows.Add(r);
                }
            }
            catch (Exception) { }
            return rows;
        }

        static SessionRow Read(string path)
        {
            FileInfo fi = new FileInfo(path);
            string key = path + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            SessionRow r;
            if (known.TryGetValue(key, out r)) return r;
            r = null;
            try { r = Parse(path, fi); }
            catch (Exception) { }
            known[key] = r;
            return r;
        }

        static SessionRow Parse(string path, FileInfo fi)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            SessionRow r = new SessionRow();
            if (name.Length < 21 || !DateTime.TryParseExact(name.Substring(6, 15), "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out r.Start)) return null;
            r.Profile = 1;
            int mult = 1, n = 0, exit = int.MinValue;
            double sum = 0;
            DateTime first = DateTime.MinValue, last = DateTime.MinValue;
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(f))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.StartsWith("# launcher ", StringComparison.Ordinal))
                    {
                        Match m1 = Regex.Match(line, @"GL0KK_FRAME_GENERATION=(\d)x");
                        if (m1.Success) mult = int.Parse(m1.Groups[1].Value, CultureInfo.InvariantCulture);
                        Match m2 = Regex.Match(line, @"data-profile(\d)");
                        if (m2.Success) r.Profile = int.Parse(m2.Groups[1].Value, CultureInfo.InvariantCulture);
                        continue;
                    }
                    if (line.StartsWith("# exit ", StringComparison.Ordinal))
                    {
                        int code;
                        if (int.TryParse(line.Substring(7).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out code)) exit = code;
                        continue;
                    }
                    Match m = FpsLine.Match(line);
                    if (!m.Success) continue;
                    double v;
                    if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                    sum += v;
                    n++;
                    Match t = Stamp.Match(line);
                    DateTime at;
                    if (t.Success && DateTime.TryParseExact(t.Groups[1].Value, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at))
                    {
                        if (first == DateTime.MinValue) first = at;
                        last = at;
                    }
                }
            }
            r.Crash = exit != int.MinValue && exit != 0;
            if (n == 0 && !r.Crash) return null;
            r.Fps = n > 0 ? sum / n * mult : double.NaN;
            r.Seconds = first != DateTime.MinValue && last > first ? (last - first).TotalSeconds + 5 : Math.Max(0, (fi.LastWriteTime - r.Start).TotalSeconds);
            // (starts that ended within a minute without a crash say nothing about the game, as in the monitor's history)
            if (!r.Crash && r.Seconds < 60) return null;
            r.End = r.Start.AddSeconds(r.Seconds);
            r.Log = path;
            return r;
        }
    }

    /// The processor's and Windows' names, from the registry.
    static class PcInfo
    {
        static string cpu, windows;

        public static string Cpu()
        {
            if (cpu != null) return cpu;
            cpu = "";
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    if (k != null) cpu = Clean(Convert.ToString(k.GetValue("ProcessorNameString"), CultureInfo.InvariantCulture));
            }
            catch (Exception) { }
            return cpu;
        }

        static string Clean(string n)
        {
            n = (n ?? "").Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "");
            n = Regex.Replace(n, @"\s+\d+-Core Processor", "");
            n = Regex.Replace(n, @"\s+CPU\b", "");
            n = Regex.Replace(n, @"\s+@.*$", "");
            n = Regex.Replace(n, @"\s{2,}", " ").Trim();
            if (n.StartsWith("AMD ", StringComparison.Ordinal)) n = n.Substring(4);
            return n;
        }

        public static string Windows()
        {
            if (windows != null) return windows;
            windows = "Windows";
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (k != null)
                    {
                        int build;
                        int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber"), CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out build);
                        string shown = Convert.ToString(k.GetValue("DisplayVersion"), CultureInfo.InvariantCulture);
                        windows = (build >= 22000 ? "Windows 11" : "Windows 10") + (string.IsNullOrEmpty(shown) ? "" : " " + shown);
                    }
            }
            catch (Exception) { }
            return windows;
        }
    }

    /// "Expected performance": the estimate in large, frame generation's share as a bar, the settings it is for, and
    /// what was measured.
    class PerfCard : Widget
    {
        public Estimate Est = new Estimate();
        public string Measured = "";

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Dash.Card(g, this, hot);
            Estimate est = Est;
            int pad = Gl.P(28), w = Width - 2 * pad;
            Dash.Title(g, "Expected performance", new Rectangle(pad, Gl.P(24), w - Gl.P(90), Gl.P(24)));
            if (est.Tier.Length > 0)
            {
                Color tc = est.Tier == "LOW" ? Gl.Bad : est.Tier == "OK" ? Gl.Warn : Gl.A2;
                Size ts = Gl.Measure(est.Tier, Gl.Caps);
                Rectangle br = new Rectangle(Width - pad - ts.Width - Gl.P(20), Gl.P(24), ts.Width + Gl.P(20), Gl.P(24));
                using (GraphicsPath bp = Gl.Round(br, 7 * Gl.K))
                using (SolidBrush bb = new SolidBrush(Gl.Mix(Gl.Card, tc, 0.16f)))
                    g.FillPath(bb, bp);
                Gl.Write(g, est.Tier, Gl.Caps, tc, br, Gl.Center);
            }
            int y = Gl.P(60);
            bool any = !double.IsNaN(est.Screen);
            string big = any ? (est.Capped ? "" : "~") + Dash.Fps(est.Screen, !est.Capped) : "?";
            Size bs = Gl.Measure(big, Gl.NumHuge);
            Gl.Write(g, big, Gl.NumHuge, Gl.Text, new Rectangle(pad - Gl.P(3), y, bs.Width + Gl.P(8), Gl.P(76)), Gl.LeftMid);
            Gl.Write(g, any ? "fps on screen" : "not measured yet", Gl.BodyLarge, Gl.Sub,
                new Rectangle(pad + bs.Width + Gl.P(10), y + Gl.P(35), Math.Max(Gl.P(40), w - bs.Width - Gl.P(10)), Gl.P(34)), Gl.LeftMid);
            y += Gl.P(90);
            Rectangle bar = new Rectangle(pad, y, w, Gl.P(10));
            if (any)
            {
                float part = est.Mult > 1 ? bar.Width / (float)est.Mult : bar.Width;
                RectangleF a = new RectangleF(bar.X, bar.Y, est.Mult > 1 ? part - Gl.P(2) : bar.Width, bar.Height);
                using (GraphicsPath p = Gl.Round(a, bar.Height / 2f))
                using (SolidBrush b = new SolidBrush(Gl.A2))
                    g.FillPath(b, p);
                if (est.Mult > 1)
                {
                    RectangleF rest = new RectangleF(bar.X + part + Gl.P(1), bar.Y, bar.Width - part - Gl.P(1), bar.Height);
                    using (GraphicsPath p = Gl.Round(rest, bar.Height / 2f))
                    using (SolidBrush b = new SolidBrush(Gl.Mix(Gl.Card, Gl.A2, 0.38f)))
                        g.FillPath(b, p);
                }
                string left = (est.Capped ? "" : "~") + Dash.Fps(est.Rendered, !est.Capped) + " rendered";
                string right = est.Mult > 1 ? (est.Capped ? "" : "~") + Dash.Fps(est.Screen - est.Rendered, !est.Capped) + " generated" : "no frame generation";
                Gl.Write(g, left, Gl.Small, Gl.Text, new Rectangle(pad, y + Gl.P(16), w / 2, Gl.P(20)), Gl.LeftMid);
                Gl.Write(g, right, Gl.Small, Gl.Sub, new Rectangle(pad + w / 2, y + Gl.P(16), w - w / 2, Gl.P(20)), Gl.RightMid);
            }
            else
                using (GraphicsPath p = Gl.Round(bar, bar.Height / 2f))
                using (SolidBrush b = new SolidBrush(Gl.Well))
                    g.FillPath(b, p);
            y += Gl.P(46);
            string[,] rows = { { "Resolution", est.Resolution }, { "Upscaling", est.Upscaling }, { "Frame generation", est.FrameGen },
                { "Frame rate", est.FrameRate }, { "Ray tracing", est.RayTracing } };
            int rh = Gl.P(31);
            using (Pen line = new Pen(Gl.Line, Gl.K))
                for (int i = 0; i < rows.GetLength(0); i++)
                {
                    g.DrawLine(line, pad, y, pad + w, y);
                    Gl.Write(g, rows[i, 0], Gl.Body, Gl.Mute, new Rectangle(pad, y, w / 2, rh), Gl.LeftMid);
                    Gl.Write(g, rows[i, 1], Gl.Body, Gl.Text, new Rectangle(pad + w / 3, y, w - w / 3, rh), Gl.RightMid);
                    y += rh;
                }
            string note = Measured.Length > 0 ? Measured + " " : "";
            if (est.Notes.Count > 0) note += string.Join(" ", est.Notes.ToArray());
            else if (est.Known) note += "Estimated from your graphics card, processor and these settings.";
            else note += "This card is not in GL0KK's list yet: play once, and the measured frame rate shows here.";
            Gl.Write(g, note, Gl.Small, Gl.Sub, new Rectangle(pad, y + Gl.P(10), w, Math.Max(Gl.P(18), Height - y - Gl.P(10) - Gl.P(18))), Gl.Wrap);
        }
    }

    /// Rows of a name above its value (the card of the PC).
    class KeyValues : Widget
    {
        public List<KeyValuePair<string, string>> Rows = new List<KeyValuePair<string, string>>();

        public KeyValues() { Cursor = Cursors.Default; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int y = 0, h = Gl.P(46);
            using (Pen line = new Pen(Gl.Line, Gl.K))
                for (int i = 0; i < Rows.Count; i++)
                {
                    if (y + Gl.P(40) > Height) break;
                    Gl.Write(g, Rows[i].Key, Gl.Small, Gl.Mute, new Rectangle(0, y + Gl.P(4), Width, Gl.P(18)), Gl.LeftMid);
                    Gl.Write(g, Rows[i].Value, Gl.Body, Gl.Text, new Rectangle(0, y + Gl.P(22), Width, Gl.P(20)), Gl.LeftMid);
                    if (i < Rows.Count - 1) g.DrawLine(line, 0, y + h - Gl.P(1), Width, y + h - Gl.P(1));
                    y += h;
                }
        }
    }

    /// A preset: its name and what it sets; outlined in the accent while the settings are the preset's.
    class PresetButton : Widget
    {
        public string Note = "";
        public bool Selected;

        public PresetButton(string text, string note)
        {
            Text = text;
            Note = note;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            float s = press * Gl.K;
            RectangleF r = new RectangleF(0.5f + s, 0.5f + s, Width - 1f - 2 * s, Height - 1f - 2 * s);
            using (GraphicsPath p = Gl.Round(r, 12 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Selected ? Gl.CardHi : Gl.Mix(Gl.Card, Gl.CardHi, hot))) g.FillPath(b, p);
                using (Pen pen = new Pen(Selected ? Gl.A2 : Gl.Mix(Gl.Edge2, Gl.A2, hot * 0.5f), Gl.K * (Selected ? 1.5f : 1f))) g.DrawPath(pen, p);
            }
            int pad = Gl.P(14);
            Gl.Write(g, Text, Gl.BodyBold, Enabled ? Gl.Text : Gl.Mute, new Rectangle(pad, Gl.P(7), Width - 2 * pad, Gl.P(22)), Gl.LeftMid);
            Gl.Write(g, Note, Gl.Small, Selected ? Gl.Sub : Gl.Mute, new Rectangle(pad, Gl.P(28), Width - 2 * pad, Gl.P(18)), Gl.LeftMid);
        }
    }

    /// The last sessions as bars: the average frame rate on the screen, the oldest on the left; a crash in red.
    class SessionBars : Widget
    {
        public List<SessionRow> Rows = new List<SessionRow>();   // the newest first
        public event Action<SessionRow> Opened;
        int over = -1;

        public SessionBars() { Cursor = Cursors.Default; }

        Rectangle Column(int i)
        {
            int n = Math.Max(1, Rows.Count), gap = Gl.P(14);
            int cw = (Width - gap * (n - 1)) / n;
            return new Rectangle(i * (cw + gap), 0, cw, Height);
        }

        SessionRow At(int i) { return Rows[Rows.Count - 1 - i]; }

        int Hit(Point p)
        {
            for (int i = 0; i < Rows.Count; i++) if (Column(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = Hit(e.Location);
            if (i != over) { over = i; Invalidate(); }
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { over = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = Hit(e.Location);
            if (i >= 0 && Opened != null) Opened(At(i));
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            if (Rows.Count == 0)
            {
                Gl.Write(g, "No session yet. After your first game, its frame rate shows here.", Gl.Small, Gl.Sub, ClientRectangle, Gl.Wrap);
                return;
            }
            double top = 1;
            foreach (SessionRow r in Rows) if (!double.IsNaN(r.Fps)) top = Math.Max(top, r.Fps);
            int above = Gl.P(28), below = Gl.P(44);
            int room = Math.Max(Gl.P(10), Height - above - below - Gl.P(6));
            for (int i = 0; i < Rows.Count; i++)
            {
                SessionRow r = At(i);
                Rectangle col = Column(i);
                int bw = Math.Min(col.Width, Gl.P(64));
                int bx = col.X + (col.Width - bw) / 2;
                double v = double.IsNaN(r.Fps) ? 0 : r.Fps;
                int bh = Math.Max(Gl.P(4), (int)(room * v / top));
                int by = above + Gl.P(2) + room - bh;
                Color c = r.Crash ? Gl.Bad : Gl.A2;
                if (i == over) c = Gl.Mix(c, Color.White, 0.25f);
                using (GraphicsPath p = Top(new RectangleF(bx, by, bw, bh), 6 * Gl.K))
                using (SolidBrush b = new SolidBrush(c))
                    g.FillPath(b, p);
                string value = double.IsNaN(r.Fps) ? "–" : Dash.Fps(r.Fps, false);
                Gl.Write(g, value, Gl.H3, Gl.Text, new Rectangle(col.X, by - above, col.Width, above), Gl.Center);
                Gl.Write(g, Dash.Day(r.Start), Gl.Small, Gl.Sub, new Rectangle(col.X, Height - below + Gl.P(2), col.Width, Gl.P(20)), Gl.Center | TextFormatFlags.EndEllipsis);
                string sub = r.Crash ? "crash" : r.Start.ToString("HH:mm", CultureInfo.InvariantCulture) + " · " + Dash.Span(r.Seconds);
                Gl.Write(g, sub, Gl.Small, r.Crash ? Gl.Bad : Gl.Mute, new Rectangle(col.X, Height - below + Gl.P(22), col.Width, Gl.P(20)), Gl.Center | TextFormatFlags.EndEllipsis);
            }
        }

        /// A bar with rounded top corners.
        static GraphicsPath Top(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height * 2));
            if (d < 1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Y + d / 2, r.Right, r.Bottom);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.CloseFigure();
            return p;
        }
    }

    /// "New in 1.4": a head and its points. (GL0KK 1.4.6: its own; 1.4 to 1.4.5 showed 1.4's, "The GL0KK engine": "About
    /// twice the frames", "Half the RAM", "Ray tracing, FSR 4 and DLSS", "Frame generation". GL0KK 1.4.5 as released
    /// on 7 December 2026 (the builds 1.4.5 and 1.4.6 before it were not released): the newer engine first, then the
    /// points of 1.4.6's build, which had "Ultrawide, HDR, backups" and "“GL0KK Play” shortcut" as its fourth point.
    /// GL0KK 1.4.6 (7 December 2026): 1.4.5's was "New engine, ultrawide, HDR": "Newest GL0KK engine: fewer hangs",
    /// "Ultrawide 21:9 and 32:9", "HDR (Graphics → HDR)", "Backups of your saves".)
    class NewsBody : Widget
    {
        public string Head = "Faster on Radeon RX 7000";
        public string[] Points = { "RX 7000: FSR 3.1, faster there", "Engine skips empty GPU work", "DualSense effects: a switch", "No new shader wait" };

        public NewsBody() { Cursor = Cursors.Default; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Gl.Write(g, Head, Gl.H2, Gl.Text, new Rectangle(0, 0, Width, Gl.P(32)), Gl.LeftMid);
            int y = Gl.P(42);
            foreach (string p in Points)
            {
                if (y + Gl.P(22) > Height) break;
                using (SolidBrush b = new SolidBrush(Gl.A2)) g.FillEllipse(b, 0, y + Gl.P(9), Gl.P(5), Gl.P(5));
                Gl.Write(g, p, Gl.Body, Gl.Sub, new Rectangle(Gl.P(16), y, Width - Gl.P(16), Gl.P(22)), Gl.LeftMid);
                y += Gl.P(26);
            }
        }
    }

    /// A link in words ("Patch notes →").
    class LinkButton : Widget
    {
        public LinkButton(string text) { Text = text; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color c = Enabled ? Gl.Mix(Gl.Link, Color.White, hot * 0.45f) : Gl.Mute;
            Gl.Write(e.Graphics, Text, Gl.BodyBold, c, ClientRectangle, Gl.LeftMid);
        }
    }
}
