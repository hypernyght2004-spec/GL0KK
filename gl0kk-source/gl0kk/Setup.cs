// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// What GL0KK sets, kept where foxhound's launcher keeps it (launcher.ini), so that both start the game alike:
// the launcher's own lists, and for what it has no list for (AMD FSR on the host, the scene's size, the card's
// room for targets, shown objects kept) lines of its "Further switches".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Foxhound;

namespace GL0KK
{
    static class Extra
    {
        static string Norm(string name)
        {
            name = name.Trim().ToUpperInvariant();
            return name.StartsWith("VICTORY_") ? name.Substring(8) : name;
        }

        /// The value of switch `name` (with or without VICTORY_ in front) in the further switches; null if none.
        /// The last line wins, as in the launcher.
        public static string Get(Store s, string name)
        {
            string want = Norm(name), found = null;
            foreach (string raw in s.Get("extra", "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                if (Norm(line.Substring(0, eq)) == want) found = line.Substring(eq + 1).Trim();
            }
            return found;
        }

        /// Sets switch `name` to `value` (null: its lines go); other lines stay as they are.
        public static void Set(Store s, string name, string value)
        {
            string want = Norm(name);
            List<string> rows = new List<string>();
            bool done = false;
            foreach (string raw in s.Get("extra", "").Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq > 0 && !line.StartsWith("#") && Norm(line.Substring(0, eq)) == want)
                {
                    if (value != null && !done) { rows.Add(want + "=" + value); done = true; }
                    continue;
                }
                rows.Add(raw);
            }
            if (value != null && !done) rows.Add(want + "=" + value);
            while (rows.Count > 0 && rows[rows.Count - 1].Trim().Length == 0) rows.RemoveAt(rows.Count - 1);
            while (rows.Count > 0 && rows[0].Trim().Length == 0) rows.RemoveAt(0);
            s.Set("extra", string.Join("\n", rows.ToArray()));
        }
    }

    static class Setup
    {
        public static readonly string Here = Path.GetDirectoryName(Application.ExecutablePath);
        public const string LoaderDll = "amd_fidelityfx_loader_dx12.dll", UpscalerDll = "amd_fidelityfx_upscaler_dx12.dll", FramegenDll = "amd_fidelityfx_framegeneration_dx12.dll";

        static bool Has(string dir, params string[] names)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try
            {
                foreach (string n in names) if (!File.Exists(Path.Combine(dir, n))) return false;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// The folder of AMD's FidelityFX DLLs: the one the switch names, the fidelityfx folder beside victory.exe,
        /// or foxhound's own (%LOCALAPPDATA%\foxhound\fidelityfx); null: none of them has the loader.
        public static string FfxPath(Store s)
        {
            string set = Extra.Get(s, "FIDELITYFX_DIR");
            if (Has(set, LoaderDll)) return set;
            string beside = Path.Combine(Here, "fidelityfx");
            if (Has(beside, LoaderDll)) return beside;
            string mine = Path.Combine(Store.Dir, "fidelityfx");
            if (Has(mine, LoaderDll)) return mine;
            return null;
        }

        public static bool FfxUpscaler(Store s) { return Has(FfxPath(s), LoaderDll, UpscalerDll); }
        public static bool FfxFramegen(Store s) { return Has(FfxPath(s), LoaderDll, FramegenDll); }

        /// The switch the layer needs to find them (none for the folder beside victory.exe).
        static void PointToFfx(Store s)
        {
            string path = FfxPath(s);
            if (path == null) return;
            bool beside = string.Equals(Path.GetFullPath(path).TrimEnd('\\'), Path.GetFullPath(Path.Combine(Here, "fidelityfx")).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            Extra.Set(s, "FIDELITYFX_DIR", beside ? null : path);
        }

        public static bool Rdna4(Card c) { return c.Amd && System.Text.RegularExpressions.Regex.IsMatch(c.Name, @"RX\s*9\d\d\d"); }

        /// GL0KK 1.4.6: the resolutions (Graphics → Resolution): the value kept in launcher.ini, the output size and the
        /// words for it. 3440x1440 and 5120x1440 are the engine's native ultrawide output (21:9 and 32:9:
        /// GL0KK_RESOLUTION, the engine's hooks.rs ultrawide_output, for the title's retail build only), with the Series X
        /// profile as 1440p; the Classic renderer shows 1440p for them (Settings.Environment_).
        public static readonly string[] ResValues = { "1080", "1440", "4k", "3440x1440", "5120x1440" };
        public static readonly string[] ResNames = { "1080p · Series S", "1440p · Series X", "4K · Series X", "3440×1440 · 21:9", "5120×1440 · 32:9" };
        public static bool Ultrawide(string res) { return res == "3440x1440" || res == "5120x1440"; }
        public static int ResWidth(string res) { return res == "1080" ? 1920 : res == "4k" ? 3840 : res == "3440x1440" ? 3440 : res == "5120x1440" ? 5120 : 2560; }
        public static int ResHeight(string res) { return res == "1080" ? 1080 : res == "4k" ? 2160 : 1440; }
        public static string ResWords(string res)
        {
            return res == "1080" ? "1080p" : res == "4k" ? "4K" : res == "3440x1440" ? "3440×1440 (21:9)" : res == "5120x1440" ? "5120×1440 (32:9)" : "1440p";
        }

        /// DLSS where the launcher can run it (an NVIDIA card with Streamline's folder); else AMD FSR on the host.
        public static bool Dlss(Store s, Card c) { return Settings.DlssUsable(s, c); }

        public static string FsrName(Card c) { return Rdna4(c) ? "FSR 4" : "FSR"; }

        /// "off", "dlaa", "quality", "balanced", "performance".
        public static string Upscale(Store s, Card c)
        {
            if (Dlss(s, c)) return s.Get("dlss", "balanced");
            if (Extra.Get(s, "FSR_PC") != "1") return "off";
            string m = (Extra.Get(s, "DLSS_MODE") ?? "balanced").ToLowerInvariant();
            return m == "quality" || m == "performance" || m == "dlaa" ? m : "balanced";
        }

        public static void SetUpscale(Store s, Card c, string mode)
        {
            if (Dlss(s, c)) { s.Set("dlss", mode); return; }
            if (mode == "off")
            {
                Extra.Set(s, "FSR_PC", null);
                Extra.Set(s, "DLSS_MODE", null);
                return;
            }
            Extra.Set(s, "FSR_PC", "1");
            Extra.Set(s, "DLSS_MODE", mode);
            PointToFfx(s);
        }

        /// Streamline's folder was just set on an NVIDIA card: AMD FSR's lines go (the launcher's DLSS takes the title's
        /// upscaling, and DLSS_MODE in the further switches would override its mode), and the mode chosen with AMD FSR
        /// goes on with DLSS (Balanced when there was none). A DLSS mode chosen before stays.
        public static void ToDlss(Store s, Card c)
        {
            string fsr = Extra.Get(s, "FSR_PC") == "1" ? (Extra.Get(s, "DLSS_MODE") ?? "balanced").ToLowerInvariant() : "";
            Extra.Set(s, "FSR_PC", null);
            Extra.Set(s, "DLSS_MODE", null);
            string now = s.Get("dlss", "off");
            if (now.Length > 0 && now != "off") return;
            s.Set("dlss", fsr == "quality" || fsr == "performance" || fsr == "dlaa" ? fsr : "balanced");
        }

        /// "0" off, "fsr" AMD FSR 3, "1"/"3"/"4" DLSS Frame Generation, "lossless".
        public static string Framegen(Store s)
        {
            string fg = s.Get("framegen", "0");
            if (fg == "0" && Extra.Get(s, "FSR_FRAMEGEN") == "1") return "fsr";
            return fg;
        }

        /// Frame generation; the launcher's own list sets its switches (copies in the further switches go). AMD's and
        /// Lossless Scaling's froze the development PC with the scene at Quality and not at Balanced: Balanced then, as
        /// the launcher does, on cards with less than 16 GB. On 16 GB, Quality stays (measured 2026-12-02 on an RX 9070 XT
        /// 16 GB, 7800X3D: FSR 4 Quality with AMD's frame generation, a 10-minute walk, 28.5 fps against 28.8 at
        /// Balanced, 3.6 % of frames over 50 ms against 3.5 %, 13.1 GB of the card in use, no freeze); Native (DLAA) is
        /// not measured with it and becomes Quality. AMD's needs an upscaling to take its inputs from: AMD FSR at
        /// Balanced when there is none.
        public static string SetFramegen(Store s, Card c, string value)
        {
            s.Set("framegen", value);
            Extra.Set(s, "FSR_FRAMEGEN", null);
            Extra.Set(s, "FG_RECT", null);
            Extra.Set(s, "FG_BARS_CLEAR", null);
            string note = "";
            if (value == "fsr" || value == "lossless")
            {
                string u = Upscale(s, c);
                // (Lossless Scaling's is not measured at Quality on 16 GB: Balanced, as before.)
                bool big = c.Gb >= 15.5 && value == "fsr";
                if (big && u == "dlaa") { SetUpscale(s, c, "quality"); note = "Upscaling set to Quality (Native is not tested with frame generation)."; }
                else if (!big && (u == "quality" || u == "dlaa")) { SetUpscale(s, c, "balanced"); note = "Upscaling set to Balanced (with Quality, the developer's PC froze with frame generation)."; }
                if (value == "fsr" && u == "off" && !Settings.SeriesS(s)) { SetUpscale(s, c, "balanced"); note = "Frame generation needs upscaling: " + (Dlss(s, c) ? "DLSS" : "AMD " + FsrName(c)) + " Balanced is on."; }
            }
            if (value == "fsr") PointToFfx(s);
            return note;
        }

        /// The frame generation for this card: DLSS on an RTX 40 or 50 with DLSS, else AMD's.
        public static string FramegenOn(Store s, Card c)
        {
            bool rtx = c.Nvidia && System.Text.RegularExpressions.Regex.IsMatch(c.Name, @"RTX\s*[45]0\d\d");
            return rtx && Dlss(s, c) ? "1" : "fsr";
        }

        public static string UpscaleWords(Store s, Card c)
        {
            string u = Upscale(s, c);
            if (u == "off") return "Off";
            return Mode(u);
        }

        public static string Mode(string u)
        {
            return u == "quality" ? "Quality" : u == "performance" ? "Performance" : u == "dlaa" ? "Native (DLAA)" : u == "balanced" ? "Balanced" : "Off";
        }

        public static string FramegenWords(string fg)
        {
            return fg == "fsr" ? "AMD FSR 3" : fg == "1" ? "DLSS" : fg == "3" ? "DLSS 3x" : fg == "4" ? "DLSS 4x" : fg == "lossless" ? "Lossless Scaling" : "Off";
        }

        public static string FpsWords(Store s)
        {
            string f = s.Get("fps", "title");
            return f == "40" ? "40" : f == "60" ? "60" : "30";
        }

        /// The target frame rate as on the screen: the game's, times the frames frame generation shows for each of the
        /// game's (2; DLSS on an RTX 50: 3 or 4) when its files are there; Lossless Scaling's own is not known here.
        public static string ScreenFps(Store s, Card c)
        {
            string fg = Framegen(s);
            int n = int.Parse(FpsWords(s));
            bool files = fg != "fsr" || FfxFramegen(s);
            int mult = !files ? 1 : fg == "fsr" || fg == "1" ? 2 : fg == "3" || fg == "4" ? (c.Rtx50 ? int.Parse(fg) : 2) : 1;
            return (n * mult).ToString();
        }

        // Quick profiles.
        public static readonly string[] Presets = { "stream", "quality", "speed" };

        public static void Preset(Store s, Card c, string name)
        {
            if (name == "stream")
            {
                SetUpscale(s, c, "balanced");
                SetFramegen(s, c, FramegenOn(s, c));
                s.Set("fps", "title");
                s.Set("priority", "high");
            }
            else if (name == "quality")
            {
                SetFramegen(s, c, "0");
                SetUpscale(s, c, "quality");
                s.Set("fps", "title");
            }
            else if (name == "speed")
            {
                SetUpscale(s, c, "performance");
                SetFramegen(s, c, FramegenOn(s, c));
                s.Set("fps", "title");
                s.Set("priority", "high");
            }
        }

        public static string PresetNow(Store s, Card c)
        {
            string u = Upscale(s, c), fg = Framegen(s), fps = s.Get("fps", "title");
            bool fgOn = fg != "0";
            if (fps != "title") return "";
            if (u == "balanced" && fgOn) return "stream";
            if (u == "quality" && !fgOn) return "quality";
            if (u == "performance" && fgOn) return "speed";
            return "";
        }

        public static bool Settings_SeriesS(Store s) { return Settings.SeriesS(s); }

        // The water's light: the launcher's list leaves out its two programs ("nopatches"); a LEAVE_OUT line of the
        // further switches takes the launcher's place whole, so it is looked at too.
        const string WaterA = "5dc3b25986622949", WaterB = "6f225b641c5b0708";
        const string AlwaysOut = "02384a60fda6f2d0,731a39171b568298";

        public static bool WaterLight(Store s)
        {
            string line = Extra.Get(s, "LEAVE_OUT");
            if (line != null) return line.IndexOf(WaterA, StringComparison.OrdinalIgnoreCase) < 0;
            return s.Get("water", "light") != "nopatches";
        }

        public static void SetWater(Store s, bool light)
        {
            s.Set("water", light ? "light" : "nopatches");
            string line = Extra.Get(s, "LEAVE_OUT");
            if (line == null) return;
            List<string> keep = new List<string>();
            foreach (string h in line.Split(','))
            {
                string t = h.Trim();
                if (t.Length == 0 || t.Equals(WaterA, StringComparison.OrdinalIgnoreCase) || t.Equals(WaterB, StringComparison.OrdinalIgnoreCase)) continue;
                if (!keep.Contains(t)) keep.Add(t);
            }
            string rest = string.Join(",", keep.ToArray());
            // Only what the launcher leaves out anyway: the line goes, the launcher's list (with "water") decides.
            if (rest == AlwaysOut || rest.Length == 0) { Extra.Set(s, "LEAVE_OUT", null); return; }
            Extra.Set(s, "LEAVE_OUT", light ? rest : rest + "," + WaterA + "," + WaterB);
        }

        // The trees' fix: indirect draws' arguments read again after each of the title's computations
        // (INDIRECT_BATCH=1: the code's own default, and the launcher's since 2 December 2026), only where the title
        // waits (INDIRECT_BATCH=2, the launcher's before: a culling pass's list can then be read before it is written,
        // and trees and objects miss a frame), or each draw's on its own (INDIRECT_BATCH=0 and INDIRECT_WINDOW=0).
        // 0 off, 1 on (the default: no line), 2 strong. Measured 2026-12-02 from the same save on the same walk
        // (RX 9070 XT, 7800X3D): on 27.1 fps against 26.2 off, 15 % fewer blinking blocks and 28 % fewer in the worst
        // frame; the player saw the trees better too. (Earlier walks without a save: on 1-2 fps slower.)
        public static int TreeFix(Store s)
        {
            string batch = Extra.Get(s, "INDIRECT_BATCH"), window = Extra.Get(s, "INDIRECT_WINDOW");
            if (batch == "0" && window == "0") return 2;
            if (batch == "2") return 0;
            return 1;
        }

        public static void SetTreeFix(Store s, int level)
        {
            Extra.Set(s, "INDIRECT_BATCH", level == 0 ? "2" : level == 1 ? null : "0");
            Extra.Set(s, "INDIRECT_WINDOW", level == 2 ? "0" : null);
        }

        // The title's constants read in place (VICTORY_PORT_CONSTANTS, renderer port 1): on by default on Radeon RX 9000
        // cards (measured on an RX 9070 XT: 24 -> 30 fps), off elsewhere (foxhound measured it slower on a 12 GB RTX 4070
        // SUPER: the card then waits; other cards are not measured). An extra line PORT_CONSTANTS=1 or =0 says otherwise.
        public static bool PortConstants(Store s, Card c)
        {
            string v = Extra.Get(s, "PORT_CONSTANTS");
            return v == null ? Rdna4(c) : v == "1";
        }

        public static void SetPortConstants(Store s, Card c, bool on)
        {
            Extra.Set(s, "PORT_CONSTANTS", on == Rdna4(c) ? null : on ? "1" : "0");
        }

        /// The card's short name ("Radeon RX 9070 XT", "GeForce RTX 4070 SUPER").
        public static string CardShort(Card c)
        {
            string n = c.Name ?? "";
            foreach (string cut in new string[] { "AMD ", "NVIDIA ", "(R)", "(TM)" }) n = n.Replace(cut, "");
            n = n.Trim();
            return n.Length == 0 ? "not found" : n;
        }
    }

    /// Foxhound Monitor's history (verlauf.csv): one line a session.
    static class History
    {
        public static List<SessionRow> Last(int count)
        {
            List<SessionRow> rows = new List<SessionRow>();
            try
            {
                string path = FoxhoundMonitor.Saves.HistoryPath;
                if (!File.Exists(path))
                {
                    if (Program.Snapshot) return rows;
                    FoxhoundMonitor.Saves.Stats();   // the first time: made from the reports so far
                    if (!File.Exists(path)) return rows;
                }
                foreach (string line in FoxhoundMonitor.Util.ReadLinesShared(path))
                {
                    string[] c = line.Split(';');
                    int n;
                    if (c.Length < 11 || c[0] != "Sitzung" || !int.TryParse(c[1], NumberStyles.None, CultureInfo.InvariantCulture, out n)) continue;
                    SessionRow r = new SessionRow();
                    r.Profile = n;
                    if (!DateTime.TryParseExact(c[2], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out r.Start)) continue;
                    DateTime.TryParseExact(c[3], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out r.End);
                    r.Seconds = FoxhoundMonitor.Util.Num(c[4]);
                    r.Fps = FoxhoundMonitor.Util.Num(c[7]);
                    r.Low = FoxhoundMonitor.Util.Num(c[8]);
                    r.Crash = c[9] == "absturz";
                    r.File = c[10];
                    // Starts that ended within a minute without a frame and without a crash (cancelled, a folder without
                    // the game's files) say nothing about the game: left out.
                    if (!r.Crash && double.IsNaN(r.Fps) && !(r.Seconds >= 60)) continue;
                    rows.Add(r);
                }
            }
            catch (Exception) { }
            rows.Sort(delegate(SessionRow a, SessionRow b) { return b.Start.CompareTo(a.Start); });
            if (rows.Count > count) rows.RemoveRange(count, rows.Count - count);
            return rows;
        }
    }
}
