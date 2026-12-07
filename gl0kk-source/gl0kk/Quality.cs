// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// The Quality page: the game's own graphics settings (the advancedGraphics block of its settings.xml) as a PC game's
// quality settings, with presets. GL0KK writes them into the settings.xml of the profile that starts, right before the
// game starts. As long as no preset was ever picked, the file stays as the game left it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Foxhound;

namespace GL0KK
{
    /// One of the game's graphics settings on the Quality page: its levels, and what each level writes into settings.xml.
    class TitleOption
    {
        public readonly string Key, Name, Note, Tip;
        public readonly string[] Values, Labels;
        /// Per level, the settings.xml entries it writes: { name, value, name, value, ... }.
        public readonly string[][] Writes;
        /// The level the console (Series X) has.
        public readonly string Console;

        public TitleOption(string key, string name, string note, string tip, string console, string[] values, string[] labels, string[][] writes)
        {
            Key = key; Name = name; Note = note; Tip = tip; Console = console; Values = values; Labels = labels; Writes = writes;
        }
    }

    static class TitleSettings
    {
        /// The game's folder in a data folder (its title id).
        public const string TitleId = "7952987A";
        public const string Game = "game", Custom = "custom";
        /// The presets, low to high; "high" is the console's own (Series X).
        public static readonly string[] Presets = { "low", "medium", "high" };

        public static readonly TitleOption[] Options = {
            new TitleOption("q_textures", "Textures", "detail, video memory", TIPS_TEXTURES, "high",
                new string[] { "low", "medium", "high" }, new string[] { "Low", "Medium", "High" },
                new string[][] {
                    new string[] { "texLodScale_Global", "4.000000" },
                    new string[] { "texLodScale_Global", "2.000000" },
                    new string[] { "texLodScale_Global", "1.000000" } }),
            new TitleOption("q_shadows", "Shadows", "the biggest gain", TIPS_SHADOWS, "high",
                new string[] { "low", "medium", "high" }, new string[] { "Low", "Medium", "High" },
                new string[][] {
                    new string[] { "shadowParticleShadows", "false", "shadowAlphaTintedShadows", "false", "rtDynamicShadows", "false" },
                    new string[] { "shadowParticleShadows", "false", "shadowAlphaTintedShadows", "false", "rtDynamicShadows", "true" },
                    new string[] { "shadowParticleShadows", "true", "shadowAlphaTintedShadows", "true", "rtDynamicShadows", "true" } }),
            new TitleOption("q_distance", "View distance", "detail far away", TIPS_DISTANCE, "high",
                new string[] { "low", "medium", "high" }, new string[] { "Low", "Medium", "High" },
                new string[][] {
                    new string[] { "lodScale", "0.500000" },
                    new string[] { "lodScale", "0.750000" },
                    new string[] { "lodScale", "1.000000" } }),
            new TitleOption("q_grass", "Grass", "how far grass grows", TIPS_GRASS, "high",
                new string[] { "low", "medium", "high" }, new string[] { "Low", "Medium", "High" },
                new string[][] {
                    new string[] { "grassLod", "0.250000" },
                    new string[] { "grassLod", "0.500000" },
                    new string[] { "grassLod", "1.000000" } }),
            new TitleOption("q_water", "Water reflections", "size, mirrored scene", TIPS_WATER, "high",
                new string[] { "low", "medium", "high" }, new string[] { "Low", "Medium", "High" },
                new string[][] {
                    new string[] { "waterReflectionResX", "128", "waterReflectionResY", "64", "waterReflectionSSR", "false" },
                    new string[] { "waterReflectionResX", "256", "waterReflectionResY", "128", "waterReflectionSSR", "true" },
                    new string[] { "waterReflectionResX", "512", "waterReflectionResY", "256", "waterReflectionSSR", "true" } }),
            new TitleOption("q_vehicles", "Vehicle detail", "cars in full detail", TIPS_VEHICLES, "high",
                new string[] { "low", "medium", "high" }, new string[] { "Low", "Medium", "High" },
                new string[][] {
                    new string[] { "vehicleHDCount", "0" },
                    new string[] { "vehicleHDCount", "1" },
                    new string[] { "vehicleHDCount", "2" } }),
            new TitleOption("q_motionblur", "Motion blur", "blur when moving fast", TIPS_BLUR, "on",
                new string[] { "off", "on" }, new string[] { "Off", "On" },
                new string[][] {
                    new string[] { "motionBlur", "false" },
                    new string[] { "motionBlur", "true" } }),
            new TitleOption("q_sharpen", "Sharpening", "the game's own", TIPS_SHARPEN, "on",
                new string[] { "off", "on" }, new string[] { "Off", "On" },
                new string[][] {
                    new string[] { "sharpenEnabled", "false" },
                    new string[] { "sharpenEnabled", "true" } }),
        };

        // Measured on 3 December 2026 (RX 9070 XT + 7800X3D, 1440p, FSR 4 Balanced, still scenes from the same save, runs
        // of 2.5 minutes; two runs with the same settings gave 29.9 and 36.5 fps): shadows are the one setting with a clear
        // effect; the others stayed within that spread.
        const string TIPS_TEXTURES = "How sharp the game asks textures to be at a distance (its texture LOD scale: High 1, Medium 2, Low 4). Lower: blurrier surfaces further away. In our test no clear change in fps or video memory.";
        const string TIPS_SHADOWS = "High: as on the console. Medium: no shadows of particles (smoke, sparks) and of tinted glass. Low: also no ray-traced shadows of moving objects (cars, people). The setting with the biggest effect: in our test Medium drew about 3,700 instead of 5,200–6,800 objects a frame, about 40 instead of 30–36 fps.";
        const string TIPS_DISTANCE = "How far away buildings, objects and trees keep their detail (the game's LOD scale: High 1, Medium 0.75, Low 0.5). Lower: details switch to simpler models sooner. In our test a small effect, within the spread.";
        const string TIPS_GRASS = "How far grass and small plants are drawn (High 1, Medium 0.5, Low 0.25). In our test a small effect, within the spread.";
        const string TIPS_WATER = "The size of the water's mirror image (High 512×256, Medium 256×128, Low 128×64) and, on High and Medium, reflections from the screen picture. Matters near water only.";
        const string TIPS_VEHICLES = "How many cars near you are drawn with their full-detail model (High 2, Medium 1, Low 0). In our test a small effect.";
        const string TIPS_BLUR = "The game's motion blur when the camera or a car moves fast. A matter of taste: no effect on fps seen.";
        const string TIPS_SHARPEN = "The game's own sharpening of the finished picture (as on the console). Upscaling has its own. A matter of taste.";

        /// The preset picked: low, medium, high, custom; "game" while none was ever picked (the file is left alone).
        public static string Preset(Store s)
        {
            string p = s.Get("q_preset", Game);
            return p == Custom || Array.IndexOf(Presets, p) >= 0 ? p : Game;
        }

        /// The level of `o` now: the preset's, the one set by hand (custom), or the console's (game).
        public static string Value(Store s, TitleOption o)
        {
            string p = Preset(s);
            if (p == Custom)
            {
                string v = s.Get(o.Key, o.Console);
                return Array.IndexOf(o.Values, v) >= 0 ? v : o.Console;
            }
            if (p == Game) return o.Console;
            return PresetValue(o, p);
        }

        /// The level a preset gives `o`: low the lowest, high the console's, medium the middle (or, with two levels, on).
        public static string PresetValue(TitleOption o, string preset)
        {
            if (preset == "high") return o.Console;
            if (o.Values.Length == 2) return o.Console;
            return preset == "low" ? o.Values[0] : o.Values[o.Values.Length / 2];
        }

        public static void SetPreset(Store s, string preset)
        {
            s.Set("q_preset", preset);
            if (preset == Custom) return;
            foreach (TitleOption o in Options) s.Set(o.Key, PresetValue(o, preset));
        }

        /// One setting changed by hand: the others keep what they show; if all then match a preset, that preset.
        public static void SetOption(Store s, TitleOption changed, string value)
        {
            foreach (TitleOption o in Options) s.Set(o.Key, o == changed ? value : Value(s, o));
            string matched = Custom;
            foreach (string p in Presets)
            {
                bool all = true;
                foreach (TitleOption o in Options) if (s.Get(o.Key, "") != PresetValue(o, p)) { all = false; break; }
                if (all) { matched = p; break; }
            }
            s.Set("q_preset", matched);
        }

        /// The settings.xml entries for the levels now (name, value, ...); none while no preset was ever picked.
        public static List<string> Entries(Store s)
        {
            List<string> e = new List<string>();
            if (Preset(s) == Game) return e;
            foreach (TitleOption o in Options)
            {
                int i = Array.IndexOf(o.Values, Value(s, o));
                if (i >= 0) e.AddRange(o.Writes[i]);
            }
            return e;
        }

        /// `text` (a settings.xml) with `entries` written into it: each `<name value="..."` that is there gets its value;
        /// names not there are listed in `missing` (nothing is added).
        public static string ApplyText(string text, List<string> entries, List<string> missing)
        {
            for (int i = 0; i + 1 < entries.Count; i += 2)
            {
                Regex r = new Regex("(<" + Regex.Escape(entries[i]) + " value=\")[^\"]*(\")");
                if (!r.IsMatch(text)) { missing.Add(entries[i]); continue; }
                string value = entries[i + 1];
                text = r.Replace(text, delegate(Match m) { return m.Groups[1].Value + value + m.Groups[2].Value; });
            }
            return text;
        }

        /// The data folder the game starts with: the profile's (VICTORY_DATA_DIR) or the default one.
        public static string DataDir(Dictionary<string, string> env)
        {
            string d;
            if (env.TryGetValue("GL0KK_DATA_DIR", out d) && d.Length > 0) return d;
            if (env.TryGetValue("VICTORY_DATA_DIR", out d) && d.Length > 0) return d;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "victory", "data");
        }

        public static string FilePath(string dataDir)
        {
            return Path.Combine(dataDir, TitleId, "storage", "settings", "settings.xml");
        }

        /// Right before the game starts: the levels written into the settings.xml of its data folder (the file's first
        /// version kept once beside it as settings.xml.gl0kk-backup). Returns a line for the status, or null.
        public static string Apply(Store s, Dictionary<string, string> env)
        {
            List<string> entries = Entries(s);
            if (entries.Count == 0) return null;
            string path = FilePath(DataDir(env));
            if (!File.Exists(path)) return "Quality settings: the game makes its settings file at its first start; they apply from the next start.";
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                string text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
                List<string> missing = new List<string>();
                string changed = ApplyText(text, entries, missing);
                if (changed != text)
                {
                    string backup = path + ".gl0kk-backup";
                    if (!File.Exists(backup)) File.Copy(path, backup);
                    byte[] body = new UTF8Encoding(false).GetBytes(changed);
                    byte[] all = new byte[(bom ? 3 : 0) + body.Length];
                    if (bom) { all[0] = 0xEF; all[1] = 0xBB; all[2] = 0xBF; }
                    Buffer.BlockCopy(body, 0, all, bom ? 3 : 0, body.Length);
                    string temp = path + ".gl0kk-new";
                    File.WriteAllBytes(temp, all);
                    File.Copy(temp, path, true);
                    File.Delete(temp);
                }
                return missing.Count > 0 ? "Quality settings: not in the game's settings file, left out: " + string.Join(", ", missing.ToArray()) : null;
            }
            catch (IOException e) { return "Quality settings not written: " + e.Message; }
            catch (UnauthorizedAccessException e) { return "Quality settings not written: " + e.Message; }
        }

        // GL0KK 1.4.6, the owner on 7 December 2026 (for cards with 8 GB, and players who asked for ray tracing off):
        // Ray tracing on the Quality page, the GL0KK engine only (Classic has none), not part of the presets. Measured on
        // an RX 9070 XT (1440p, FSR Balanced, frame generation; target\claude\bench\rt149-*): "Reduced" looked the same
        // and took about 0.4 GB less video memory, "Off" about 1.4 GB less but everything in shade much darker; neither
        // moved the frame rate beyond the spread of two runs alike.
        public static readonly string[] RtModes = { "normal", "reduced", "off" };
        /// What "Reduced" puts into the engine's settings.ini ([untested], the title's own settings block): its global
        /// illumination one level below the console's (medium to low) and its ray-tracing structures at the level of
        /// the smaller console (high to low). "Off" is the engine's switch GL0KK_RAY_TRACING=off (Engine.Environment_).
        public static readonly string[][] RtReduced = {
            new string[] { "global_illumination_quality", "low" },
            new string[] { "bvh_quality", "low" } };

        public static string RtMode(Store s)
        {
            string m = s.Get("q_raytracing", "normal");
            return Array.IndexOf(RtModes, m) >= 0 ? m : "normal";
        }

        /// The engine's settings file of a data folder (larp-hle runtime.rs settings_file: beside the title's storage).
        public static string EngineIni(string dataDir)
        {
            return Path.Combine(dataDir, TitleId, "settings.ini");
        }

        /// `text` (the engine's settings.ini; "" when there is none) with Reduced's keys at its levels (reduced), or
        /// back at default where they hold those levels (not reduced: a level set by other means stays). A key not in
        /// the file goes under its [untested] (a new one at the end if there is none). Null when nothing changes.
        public static string RtText(string text, bool reduced)
        {
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            string t = text;
            foreach (string[] kv in RtReduced)
            {
                Match m = Regex.Match(t, @"(?m)^([ \t]*" + Regex.Escape(kv[0]) + @"[ \t]*=[ \t]*)([^\r\n;#]*?)([ \t]*(?:[;#][^\r\n]*)?)\r?$");
                if (m.Success)
                {
                    string v = m.Groups[2].Value.Trim();
                    string want = reduced ? kv[1] : (v == kv[1] ? "default" : v);
                    if (v != want) t = t.Substring(0, m.Groups[2].Index) + want + t.Substring(m.Groups[2].Index + m.Groups[2].Length);
                    continue;
                }
                if (!reduced) continue;
                string line = kv[0] + " = " + kv[1] + nl;
                Match sec = Regex.Match(t, @"(?m)^[ \t]*\[untested\][ \t]*\r?$");
                if (sec.Success)
                {
                    int end = t.IndexOf('\n', sec.Index);
                    if (end < 0) { t += nl; end = t.Length - 1; }
                    t = t.Substring(0, end + 1) + line + t.Substring(end + 1);
                }
                else
                {
                    if (t.Length > 0 && !t.EndsWith("\n")) t += nl;
                    t += (t.Length > 0 ? nl : "; GL0KK: Ray tracing Reduced (Quality page)" + nl) + "[untested]" + nl + line;
                }
            }
            return t == text ? null : t;
        }

        /// Right before the engine starts: Ray tracing Reduced into the engine's settings.ini of the data folder that
        /// starts, or its levels taken out again (Normal, Off). No file is made for Normal or Off. Returns a line for
        /// the status, or null.
        public static string ApplyRt(Store s, Dictionary<string, string> env)
        {
            string path = EngineIni(DataDir(env));
            bool reduced = RtMode(s) == "reduced";
            try
            {
                bool there = File.Exists(path);
                if (!there && !reduced) return null;
                byte[] bytes = there ? File.ReadAllBytes(path) : new byte[0];
                bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                string text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
                string changed = RtText(text, reduced);
                if (changed == null) return null;
                byte[] body = new UTF8Encoding(false).GetBytes(changed);
                byte[] all = new byte[(bom ? 3 : 0) + body.Length];
                if (bom) { all[0] = 0xEF; all[1] = 0xBB; all[2] = 0xBF; }
                Buffer.BlockCopy(body, 0, all, bom ? 3 : 0, body.Length);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".gl0kk-new";
                File.WriteAllBytes(temp, all);
                File.Copy(temp, path, true);
                File.Delete(temp);
                return null;
            }
            catch (IOException e) { return "Ray tracing setting not written: " + e.Message; }
            catch (UnauthorizedAccessException e) { return "Ray tracing setting not written: " + e.Message; }
        }
    }

    partial class MainWindow
    {
        Seg qPresetSeg, qRtSeg;
        Words qState, qExplain;
        const string TipsRt = "Normal: the game's own ray tracing. Reduced: its indirect light and its ray-tracing data one level lower: looked the same in our test, about 0.4 GB less video memory. Off: none: about 1.4 GB less, but shade gets much darker. On a fast card hardly more frames; for cards with 8 GB. GL0KK engine only, from the next start.";
        readonly List<KeyValuePair<TitleOption, Seg>> qRows = new List<KeyValuePair<TitleOption, Seg>>();

        void BuildQuality()
        {
            Panel page = NewPage("quality");
            Title(page, "Quality");
            Words note = new Words("Written into the game's settings at the next start", Gl.Small, Gl.Mute);
            note.Flags = Gl.RightMid;
            note.Bounds = Gl.R(540, 14, 392, 24);
            page.Controls.Add(note);

            Plate pre = NewCard(page, "Preset", Gl.GStar, Gl.R(28, 52, 904, 124));
            Words pl = new Words("Low · Medium · High (as on the console)", Gl.BodyBold, Gl.Text);
            pl.Bounds = Gl.R(20, 56, 420, 20);
            pre.Controls.Add(pl);
            qState = new Words("", Gl.Small, Gl.Sub);
            qState.Flags = Gl.Wrap;
            qState.Bounds = Gl.R(20, 78, 440, 38);
            pre.Controls.Add(qState);
            qPresetSeg = new Seg("Low", "Medium", "High", "Custom");
            qPresetSeg.Bounds = Gl.R(904 - 20 - 400, 60, 400, 34);
            qPresetSeg.Picked += delegate(int i)
            {
                if (filling) return;
                if (i == 3) { TitleSettings.SetOption(store, TitleSettings.Options[0], TitleSettings.Value(store, TitleSettings.Options[0])); store.Set("q_preset", TitleSettings.Custom); }
                else TitleSettings.SetPreset(store, TitleSettings.Presets[i]);
                Saved();
            };
            pre.Controls.Add(qPresetSeg);
            tips.SetToolTip(qPresetSeg, "Low and Medium: fewer shadows (the biggest gain), less detail far away, smaller water reflections: more frames and less work for the card. High: the game as on the Xbox Series X. Change one setting below and the preset becomes Custom.");

            Plate pic = NewCard(page, "Picture", Gl.GDisplay, Gl.R(28, 192, 444, 324));
            Plate fx = NewCard(page, "Effects", Gl.GEye, Gl.R(488, 192, 444, 324));
            int yp = 54, yf = 54;
            foreach (TitleOption o in TitleSettings.Options)
            {
                TitleOption opt = o;
                Seg seg = new Seg(o.Labels);
                seg.Picked += delegate(int i) { if (filling) return; TitleSettings.SetOption(store, opt, opt.Values[i]); Saved(); };
                bool picture = o.Key == "q_textures" || o.Key == "q_shadows" || o.Key == "q_distance" || o.Key == "q_grass" || o.Key == "q_water";
                if (picture) yp = Row(pic, yp, o.Name, o.Note, seg, o.Values.Length == 2 ? 130 : 210, o.Tip);
                else yf = Row(fx, yf, o.Name, o.Note, seg, o.Values.Length == 2 ? 130 : 210, o.Tip);
                qRows.Add(new KeyValuePair<TitleOption, Seg>(o, seg));
            }
            // GL0KK 1.4.6: ray tracing, the GL0KK engine's only (not part of the presets; TitleSettings.RtModes)
            qRtSeg = new Seg("Normal", "Reduced", "Off");
            qRtSeg.Picked += delegate(int i) { if (filling) return; store.Set("q_raytracing", TitleSettings.RtModes[i]); Saved(); };
            yf = Row(fx, yf, "Ray tracing", "video memory · engine only", qRtSeg, 210, TipsRt);

            Plate info = NewCard(page, "What does it do?", Gl.GInfo, Gl.R(28, 532, 904, 120));
            qExplain = new Words("Hover over a setting: this shows what it does. The game reads these settings when it starts. Less RAM or video memory: on the Graphics page, “1080p” (the Series S profile, about 2 GB less RAM) and “VRAM limit” (tested down to 6 GB: it runs, textures load later); here Ray tracing “Reduced” or “Off”.", Gl.Body, Gl.Sub);
            qExplain.Flags = Gl.Wrap;
            qExplain.Bounds = Gl.R(20, 48, 864, 62);
            info.Controls.Add(qExplain);
        }

        void FillQuality()
        {
            if (qPresetSeg == null) return;
            string p = TitleSettings.Preset(store);
            qPresetSeg.Index = p == TitleSettings.Custom ? 3 : Array.IndexOf(TitleSettings.Presets, p);
            if (p == TitleSettings.Game)
                qState.Show("Now: the game's own settings (GL0KK changes nothing until you pick a preset or a setting).", Gl.Sub);
            else if (p == TitleSettings.Custom)
                qState.Show("Now: your own mix of the settings below.", Gl.Sub);
            else if (p == "high")
                qState.Show("Now: High – the game as on the Xbox Series X.", Gl.Sub);
            else
                qState.Show("Now: " + qPresetSeg.Names[qPresetSeg.Index] + " – fewer shadows" + (p == "low" ? ", less detail far away" : "") + "; applies at the next start.", Gl.Sub);
            foreach (KeyValuePair<TitleOption, Seg> r in qRows)
            {
                r.Value.Index = Math.Max(0, Array.IndexOf(r.Key.Values, TitleSettings.Value(store, r.Key)));
                r.Value.Invalidate();
            }
            if (qRtSeg != null)
            {
                qRtSeg.Index = Math.Max(0, Array.IndexOf(TitleSettings.RtModes, TitleSettings.RtMode(store)));
                qRtSeg.Invalidate();
            }
            qPresetSeg.Invalidate();
        }
    }
}
