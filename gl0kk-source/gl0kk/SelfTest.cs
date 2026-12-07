// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// --selftest <file>: GL0KK's settings logic on this PC's launcher.ini, in memory only (nothing is saved): what the
// game would be started with after each change, and whether foxhound's launcher would start it alike.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Foxhound;

namespace GL0KK
{
    static class SelfTest
    {
        static readonly string[] Watch = { "VICTORY_FSR_PC", "VICTORY_DLSS_MODE", "VICTORY_FIDELITYFX_DIR", "VICTORY_FSR_FRAMEGEN", "VICTORY_FG_RECT", "VICTORY_FG_BARS_CLEAR",
            "VICTORY_FRAME_INTERVAL_MS", "VICTORY_KEEP_SHOWN", "VICTORY_RENDER_1080P", "VICTORY_CARD_ROOM_FOR_TARGETS_MB", "VICTORY_DLSS", "VICTORY_FRAMEGEN" };
        static readonly Regex PathLike = new Regex(@"[A-Za-z]:[\\/][^\s""']*");
        static int fails;

        public static void Run(string outFile)
        {
            StringBuilder o = new StringBuilder();
            Store s = Store.Load();
            Card c = Card.Detect();
            string extraBefore = s.Get("extra", ""), fgBefore = s.Get("framegen", "0");
            Dictionary<string, string> start = Settings.Environment_(s, c);
            o.AppendLine("Karte: " + Setup.CardShort(c) + " · DLSS nutzbar: " + Setup.Dlss(s, c) + " · RDNA4: " + Setup.Rdna4(c));
            o.AppendLine("FidelityFX: Upscaler " + Setup.FfxUpscaler(s) + ", Frame Generation " + Setup.FfxFramegen(s));
            o.AppendLine();
            Show(o, "jetzt", s, c);
            string stampStart = Stamp(start), presetStart = Setup.PresetNow(s, c);

            Setup.Preset(s, c, "quality");
            Show(o, "Profil Beste Optik", s, c);
            Check(o, Setup.Upscale(s, c) == "quality" && Setup.Framegen(s) == "0", "Beste Optik: Qualität, ohne Frame Generation");

            Setup.Preset(s, c, "speed");
            Show(o, "Profil Max FPS", s, c);
            Check(o, Setup.Upscale(s, c) == "performance" && Setup.Framegen(s) != "0", "Max FPS: Leistung, Frame Generation an");

            Setup.Preset(s, c, "stream");
            Show(o, "Profil Stream 30+", s, c);
            Check(o, Setup.Upscale(s, c) == "balanced" && Setup.Framegen(s) != "0" && s.Get("fps", "title") == "title", "Stream 30+: Ausgewogen, Frame Generation an, 30 fps");
            Check(o, Setup.PresetNow(s, c) == "stream", "das Profil wird als aktiv erkannt");
            Dictionary<string, string> stream = Settings.Environment_(s, c);
            if (!Setup.Dlss(s, c))
            {
                Check(o, Get(stream, "VICTORY_FSR_PC") == "1" && Get(stream, "VICTORY_DLSS_MODE") == "balanced", "FSR 4: FSR_PC=1 und DLSS_MODE=balanced");
                Check(o, Get(stream, "VICTORY_FSR_FRAMEGEN") == "1" && Get(stream, "VICTORY_FG_RECT") == "auto" && Get(stream, "VICTORY_FG_BARS_CLEAR") == "1", "Frame Generation: die drei Schalter wie im Foxhound-Launcher");
                Check(o, Count(s.Get("extra", ""), "FSR_FRAMEGEN") == 0, "keine doppelte FSR_FRAMEGEN-Zeile in den weiteren Schaltern");
            }
            if (presetStart == "stream") Check(o, Stamp(stream) == stampStart, "Shader-Stempel wie vorher (kein neues Übersetzen)");

            Setup.SetUpscale(s, c, "off");
            string note = Setup.SetFramegen(s, c, "fsr");
            Show(o, "Upscaling aus, dann Frame Generation an", s, c);
            Check(o, Setup.Settings_SeriesS(s) || Setup.Upscale(s, c) == "balanced", "Frame Generation schaltet Upscaling (Ausgewogen) dazu: " + note);

            Setup.SetUpscale(s, c, "quality");
            note = Setup.SetFramegen(s, c, "fsr");
            if (c.Gb >= 15.5)
                Check(o, Setup.Upscale(s, c) == "quality", "Qualität + AMD-Frame-Generation bleibt Qualität (Karte mit 16 GB, gemessen auf RX 9070 XT): " + (note.Length > 0 ? note : "kein Hinweis"));
            else
                Check(o, Setup.Upscale(s, c) == "balanced", "Qualität + Frame Generation wird Ausgewogen (wie im Foxhound-Launcher, Karte unter 16 GB): " + note);
            Setup.SetUpscale(s, c, "quality");
            note = Setup.SetFramegen(s, c, "lossless");
            Check(o, Setup.Upscale(s, c) == "balanced", "Qualität + Lossless Scaling wird Ausgewogen (nicht gemessen): " + note);
            Setup.SetFramegen(s, c, "fsr");

            Extra.Set(s, "VICTORY_KEEP_SHOWN", "2");
            Check(o, Extra.Get(s, "KEEP_SHOWN") == "2" && Count(s.Get("extra", ""), "KEEP_SHOWN") == 1, "Schalter mit VICTORY_ davor wird erkannt, nur eine Zeile");
            Extra.Set(s, "KEEP_SHOWN", null);
            Check(o, Extra.Get(s, "KEEP_SHOWN") == null, "Schalter entfernt");
            Check(o, s.Get("extra", "").Contains("# "), "Kommentarzeilen bleiben");

            Check(o, Setup.PortConstants(s, c) == (Extra.Get(s, "PORT_CONSTANTS") == null ? Setup.Rdna4(c) : Extra.Get(s, "PORT_CONSTANTS") == "1"), "Konstanten direkt: Standard " + (Setup.Rdna4(c) ? "an (Radeon RX 9000)" : "aus (keine Radeon RX 9000)"));
            Setup.SetPortConstants(s, c, !Setup.Rdna4(c));
            Check(o, Setup.PortConstants(s, c) == !Setup.Rdna4(c) && Count(s.Get("extra", ""), "PORT_CONSTANTS") == 1, "Konstanten direkt umgeschaltet: eine Zeile PORT_CONSTANTS=" + (Setup.Rdna4(c) ? "0" : "1"));
            Setup.SetPortConstants(s, c, Setup.Rdna4(c));
            Check(o, Setup.PortConstants(s, c) == Setup.Rdna4(c) && Count(s.Get("extra", ""), "PORT_CONSTANTS") == 0, "Konstanten direkt zurück: keine Zeile mehr");

            int treeBefore = Setup.TreeFix(s);
            Setup.SetTreeFix(s, 0);
            Check(o, Setup.TreeFix(s) == 0 && Extra.Get(s, "INDIRECT_BATCH") == "2" && Extra.Get(s, "INDIRECT_WINDOW") == null
                && Settings.Environment_(s, c)["VICTORY_INDIRECT_BATCH"] == "2", "Bäume-Fix Aus: eine Zeile INDIRECT_BATCH=2, das Spiel startet mit 2");
            Setup.SetTreeFix(s, 2);
            Check(o, Setup.TreeFix(s) == 2 && Extra.Get(s, "INDIRECT_BATCH") == "0" && Extra.Get(s, "INDIRECT_WINDOW") == "0", "Bäume-Fix Stark: INDIRECT_BATCH=0 und INDIRECT_WINDOW=0");
            Setup.SetTreeFix(s, 1);
            Check(o, Setup.TreeFix(s) == 1 && Extra.Get(s, "INDIRECT_BATCH") == null && Extra.Get(s, "INDIRECT_WINDOW") == null
                && Settings.Environment_(s, c)["VICTORY_INDIRECT_BATCH"] == "1", "Bäume-Fix An (Standard): keine Zeile, das Spiel startet mit VICTORY_INDIRECT_BATCH=1");
            o.AppendLine("  (Bäume-Fix vorher: " + new string[] { "Aus", "An", "Stark" }[treeBefore] + ")");

            // DLSS once Streamline is there (fetched or picked): AMD FSR's lines go, its mode goes on with DLSS; a DLSS mode
            // chosen before stays. (Only the store: on this PC's card DLSS may not run.)
            string extraSl = s.Get("extra", ""), dlssSl = s.Get("dlss", "off");
            Extra.Set(s, "FSR_PC", "1"); Extra.Set(s, "DLSS_MODE", "quality"); s.Set("dlss", "off");
            Setup.ToDlss(s, c);
            Check(o, Extra.Get(s, "FSR_PC") == null && Extra.Get(s, "DLSS_MODE") == null && s.Get("dlss", "") == "quality", "DLSS nach Streamline: FSR-Zeilen weg, Modus Qualität bleibt");
            s.Set("dlss", "performance"); Setup.ToDlss(s, c);
            Check(o, s.Get("dlss", "") == "performance", "DLSS nach Streamline: ein schon gewählter DLSS-Modus bleibt");
            Extra.Set(s, "FSR_PC", null); s.Set("dlss", "off"); Setup.ToDlss(s, c);
            Check(o, s.Get("dlss", "") == "balanced", "DLSS nach Streamline: ohne FSR-Modus Balanced");
            s.Set("extra", extraSl); s.Set("dlss", dlssSl);
            Check(o, StreamlineGet.Rtx(c) == (c.Nvidia && c.Name.ToUpperInvariant().Contains("RTX")), "DLSS-Angebot nur für GeForce RTX: " + (StreamlineGet.Rtx(c) ? "ja" : "nein"));

            // Keys, with a key pair made for this test only: a key opens, a changed one or one of another owner does not,
            // one bound to this PC opens here and not on another.
            {
                string pubA, pubB, idA, why;
                byte[] privA = Access.NewPair(out pubA), privB = Access.NewPair(out pubB);
                Access.Info info;
                string k1 = Access.Make("Test Spieler", null, privA, out idA);
                Check(o, Access.Check(k1, pubA, Access.PcHash(), out info, out why) && info.Name == "Test Spieler" && !info.Bound, "Key: gültig, Name gelesen");
                char last = k1[k1.Length - 3];
                string bent = k1.Substring(0, k1.Length - 3) + (last == 'A' ? 'B' : 'A') + k1.Substring(k1.Length - 2);
                Check(o, !Access.Check(bent, pubA, Access.PcHash(), out info, out why), "Key: verändert ungültig (" + why + ")");
                Check(o, !Access.Check(k1, pubB, Access.PcHash(), out info, out why), "Key: eines anderen Besitzers ungültig (" + why + ")");
                string k2 = Access.Make("Test PC", Access.PcCode(), privA, out idA);
                Check(o, Access.Check(k2, pubA, Access.PcHash(), out info, out why) && info.Bound, "Key: an diesen PC gebunden gilt hier");
                Check(o, !Access.Check(k2, pubA, new byte[8], out info, out why), "Key: an diesen PC gebunden gilt woanders nicht (" + why + ")");
                Check(o, !Access.Check("GL0KK1.abc", pubA, Access.PcHash(), out info, out why) && !Access.Check("hallo", pubA, Access.PcHash(), out info, out why), "Key: Unsinn ungültig");
                o.AppendLine("  (PC-Code dieses PCs: " + Access.PcCode() + "; eingebauter Besitzer-Schlüssel: " + (Access.OwnerPublicKey.Length > 0 ? "ja" : "nein") + ")");
            }

            // FPS as on the screen: frames shown per frame of the game, from the frame generation's counts in the log
            // (lines as the layer writes them, 2026-12-02).
            FoxhoundMonitor.GfxStats gs = new FoxhoundMonitor.GfxStats();
            Check(o, gs.Shown() == 1, "FPS-Anzeige: ohne Zählung 1 Bild je Spielbild");
            gs.Line("2026-12-02T00:04:29.599231Z  INFO victory_gpu::streamline: FSR 3 frame generation: 0 presents with it on (0 with the colour without the interface), 305 off, 0 prepare dispatches failed");
            Check(o, gs.Shown() == 1, "FPS-Anzeige: im Menü (aus) 1");
            gs.Line("2026-12-02T00:07:06.343194Z  INFO victory_gpu::streamline: FSR 3 frame generation: 302 presents with it on (302 with the colour without the interface), 0 off, 0 prepare dispatches failed");
            Check(o, Math.Abs(gs.Shown() - 2) < 1e-9, "FPS-Anzeige: im Spiel (an) 2 Bilder je Spielbild");
            gs.Line("2026-12-02T00:07:16.343194Z  INFO victory_gpu::streamline: FSR 3 frame generation: 150 presents with it on (150 with the colour without the interface), 150 off, 0 prepare dispatches failed");
            Check(o, Math.Abs(gs.Shown() - 1.5) < 1e-9, "FPS-Anzeige: halb an 1,5");
            gs.Line("2026-12-02T00:07:26.343194Z  INFO victory_gpu::streamline: DLSS Frame Generation: 100 presents with it on, 0 off, 200 frames shown by it (status 0x0, 2 generated a frame asked)");
            Check(o, Math.Abs(gs.Shown() - 3) < 1e-9, "FPS-Anzeige: DLSS 3x 3");
            gs.Line("2026-12-02T00:08:10.000000Z  INFO victory_gpu::host: something else");
            Check(o, gs.Shown() == 1, "FPS-Anzeige: keine Zählung seit über 30 s → 1");

            // Keys: the PC layout for keys never changed (Foxhound's default layout, the old PC layout), not for changed ones.
            {
                ControlSet d = new ControlSet();
                Check(o, MainWindow.ToPcLayout(d) && d.Layers && d.Keys[2 * 5] == 0x46 && d.Keys[2 * 3] == 0x11,
                    "Tasten: altes Standard-Layout wird zum PC-Layout (F einsteigen, Strg ducken), Ebenen an");
                ControlSet m = new ControlSet();
                m.Keys[0] = 0x70;
                Check(o, !MainWindow.ToPcLayout(m) && m.Keys[0] == 0x70 && !m.Layers, "Tasten: von Hand geänderte bleiben, wie sie sind");
                ControlSet p = new ControlSet();
                MainWindow.ToPcLayout(p);
                p.Layers = false;
                Check(o, !MainWindow.ToPcLayout(p) && !p.Layers, "Tasten: das neue PC-Layout wird nicht noch einmal umgestellt");
            }

            // Quality page: presets and what they write into a settings.xml (a made-up one, in memory; launcher.ini
            // and the game's files are not touched).
            {
                Store q = new Store();
                string xml = "<advancedGraphics>\n"
                    + "  <texLodScale_Global value=\"1.000000\" />\n  <shadowParticleShadows value=\"true\" />\n"
                    + "  <shadowAlphaTintedShadows value=\"true\" />\n  <rtDynamicShadows value=\"true\" />\n"
                    + "  <lodScale value=\"1.000000\" />\n  <grassLod value=\"1.000000\" />\n"
                    + "  <waterReflectionResX value=\"512\" />\n  <waterReflectionResY value=\"256\" />\n"
                    + "  <waterReflectionSSR value=\"true\" />\n  <vehicleHDCount value=\"2\" />\n"
                    + "  <motionBlur value=\"true\" />\n  <sharpenEnabled value=\"true\" />\n</advancedGraphics>\n";
                List<string> miss = new List<string>();
                Check(o, TitleSettings.Preset(q) == TitleSettings.Game && TitleSettings.Entries(q).Count == 0, "Qualität: ohne Wahl schreibt GL0KK nichts");
                TitleSettings.SetPreset(q, "low");
                string low = TitleSettings.ApplyText(xml, TitleSettings.Entries(q), miss);
                Check(o, low.Contains("<texLodScale_Global value=\"4.000000\"") && low.Contains("<rtDynamicShadows value=\"false\"")
                    && low.Contains("<shadowParticleShadows value=\"false\"") && low.Contains("<lodScale value=\"0.500000\"")
                    && low.Contains("<waterReflectionResX value=\"128\"") && low.Contains("<waterReflectionSSR value=\"false\"")
                    && low.Contains("<vehicleHDCount value=\"0\"") && low.Contains("<motionBlur value=\"true\"") && miss.Count == 0,
                    "Qualität Low: Texturen 4, Schatten aus, Sichtweite 0.5, Wasser 128 ohne SSR, Autos 0, Unschärfe bleibt");
                TitleSettings.SetPreset(q, "medium");
                string medium = TitleSettings.ApplyText(xml, TitleSettings.Entries(q), miss);
                Check(o, medium.Contains("<texLodScale_Global value=\"2.000000\"") && medium.Contains("<rtDynamicShadows value=\"true\"")
                    && medium.Contains("<shadowParticleShadows value=\"false\"") && medium.Contains("<waterReflectionResX value=\"256\""), "Qualität Medium: Mittelwerte");
                TitleSettings.SetPreset(q, "high");
                Check(o, TitleSettings.ApplyText(xml, TitleSettings.Entries(q), miss) == xml && miss.Count == 0, "Qualität High: genau die Werte der Konsole");
                TitleSettings.SetOption(q, TitleSettings.Options[1], "low");
                Check(o, TitleSettings.Preset(q) == TitleSettings.Custom && TitleSettings.Value(q, TitleSettings.Options[0]) == "high"
                    && TitleSettings.Value(q, TitleSettings.Options[1]) == "low", "Qualität: eine Einstellung von Hand → Custom, die anderen bleiben");
                TitleSettings.SetOption(q, TitleSettings.Options[1], "high");
                Check(o, TitleSettings.Preset(q) == "high", "Qualität: wieder alles wie High → Preset High");
                List<string> none = new List<string>();
                TitleSettings.ApplyText("<advancedGraphics />", TitleSettings.Entries(q), none);
                Check(o, none.Count == TitleSettings.Entries(q).Count / 2, "Qualität: fehlende Einträge werden nicht angelegt, nur gemeldet");
                Check(o, TitleSettings.FilePath(TitleSettings.DataDir(new Dictionary<string, string>())).EndsWith(@"victory\data\7952987A\storage\settings\settings.xml"),
                    "Qualität: Profil 1 schreibt in victory\\data\\7952987A\\storage\\settings\\settings.xml");
            }

            // GL0KK 1.1: the game's own files (a made-up folder in %TEMP%), the RAM booster's lists, an update's manifest
            // (with a key pair made for this test only), the button hints beside PLAY.
            {
                string dir = Path.Combine(Path.GetTempPath(), "gl0kk-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(dir);
                List<string> made = new List<string>();
                try
                {
                    string exe = Path.Combine(dir, "Game.exe");
                    File.WriteAllText(exe, "MZ");
                    made.Add(exe);
                    Check(o, GameFiles.Missing(exe, false).Count == 5 && GameFiles.Missing(exe, true).Count == 4, "Spielordner: leer → 5 Dateien fehlen, davon 4 DLLs");
                    foreach (string f in GameFiles.Needed)
                    {
                        string p = Path.Combine(dir, f.ToLowerInvariant());
                        File.WriteAllText(p, "x");
                        made.Add(p);
                    }
                    Check(o, GameFiles.Missing(exe, false).Count == 0, "Spielordner: alle da (Groß-/Kleinschreibung egal)");
                    string bink = Path.Combine(dir, "bink2scarlett.dll");
                    File.Delete(bink);
                    made.Remove(bink);
                    List<string> gone = GameFiles.Missing(exe, true);
                    Check(o, gone.Count == 1 && gone[0] == "Bink2Scarlett.dll", "Spielordner: eine DLL fehlt → genau die genannt");
                }
                finally
                {
                    foreach (string f in made) { try { File.Delete(f); } catch (Exception) { } }
                    try { Directory.Delete(dir); } catch (Exception) { }
                }

                Check(o, Ram.KindOf("Opera") == RamKind.Browser && Ram.KindOf("Discord") == RamKind.Messenger && Ram.KindOf("Spotify") == RamKind.Background
                    && Ram.KindOf("notepad") == RamKind.Other, "RAM: Browser, Messenger und Hintergrund-Apps erkannt");
                Check(o, Ram.Untouchable("MsMpEng") && Ram.Untouchable("FanControl") && Ram.Untouchable("Voicemeeter8x64") && Ram.Untouchable("victory")
                    && Ram.Untouchable("GL0KK") && !Ram.Untouchable("opera"), "RAM: Defender, Lüfter, Audio, Spiel und GL0KK nie in der Liste");
                bool clean = true;
                List<BigProgram> listed = Ram.Big(300);
                foreach (BigProgram b in listed) if (Ram.Untouchable(b.Name)) clean = false;
                Check(o, clean, "RAM: die Liste dieses PCs ohne geschützte Programme (" + listed.Count + " Programme)");
                Check(o, Ram.GameNeedGb(true) < Ram.GameNeedGb(false), "RAM: 1080p (Series S) braucht weniger");

                string pub, why;
                byte[] priv = Access.NewPair(out pub);
                byte[] text = Encoding.UTF8.GetBytes("GL0KK-Update 1\nversion=9.9\ndate=2026-12-03\nzip=https://github.com/" + Updater.Repo +
                    "/releases/download/v9.9/GL0KK-foxhound.zip\nsize=123\nsha256=" + new string('a', 64) + "\nnotes=eins|zwei\n");
                byte[] sig = Encoding.ASCII.GetBytes(Updater.Sign(text, priv));
                UpdateInfo u = Updater.Parse(text, sig, pub, out why);
                Check(o, u != null && u.Version == "9.9" && u.Size == 123 && u.Notes.Count == 2 && Updater.Newer(u), "Update: signiert gelesen, neuer als " + Program.Version);
                Check(o, Updater.Parse(text, sig, Access.OwnerPublicKey, out why) == null, "Update: mit einem anderen Schlüssel signiert abgelehnt (" + why + ")");
                byte[] bent = (byte[])text.Clone();
                bent[bent.Length - 3] ^= 1;
                Check(o, Updater.Parse(bent, sig, pub, out why) == null, "Update: verändert abgelehnt (" + why + ")");
                byte[] away = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(text).Replace("https://github.com/" + Updater.Repo + "/", "https://example.com/x/"));
                Check(o, Updater.Parse(away, Encoding.ASCII.GetBytes(Updater.Sign(away, priv)), pub, out why) == null, "Update: Paket außerhalb der Releases des Besitzers abgelehnt (" + why + ")");
                byte[] same = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(text).Replace("version=9.9", "version=" + Program.Version));
                UpdateInfo now = Updater.Parse(same, Encoding.ASCII.GetBytes(Updater.Sign(same, priv)), pub, out why);
                Check(o, now != null && !Updater.Newer(now), "Update: dieselbe Version wird nicht angeboten");

                Store hs = new Store();
                Extra.Set(hs, "KEY_PROMPTS", "1");
                string kp;
                bool keys = Settings.Environment_(hs, c).TryGetValue("VICTORY_KEY_PROMPTS", out kp) && kp == "1";
                Extra.Set(hs, "KEY_PROMPTS", null);
                Check(o, keys && !Settings.Environment_(hs, c).ContainsKey("VICTORY_KEY_PROMPTS"), "Knopf-Hinweise: Keyboard → VICTORY_KEY_PROMPTS=1, Auto → keiner");
            }

            Restore(extraBefore, fgBefore, s);
            Check(o, Stamp(Settings.Environment_(s, c)) == stampStart, "zurückgesetzt: wieder wie am Anfang");
            o.AppendLine();
            o.AppendLine(fails == 0 ? "ALLES OK" : fails + " FEHLER");
            o.AppendLine("(nichts gespeichert: launcher.ini ist unverändert)");
            File.WriteAllText(outFile, PathLike.Replace(o.ToString(), "<pfad>"), new UTF8Encoding(false));
        }

        static Store Restore(string extra, string fg, Store s)
        {
            s.Set("extra", extra);
            s.Set("framegen", fg);
            return s;
        }

        static string Get(Dictionary<string, string> env, string key) { string v; return env.TryGetValue(key, out v) ? v : null; }

        static int Count(string extra, string name)
        {
            int n = 0;
            foreach (string raw in extra.Split('\n'))
            {
                string l = raw.Trim().ToUpperInvariant();
                if (l.StartsWith("#")) continue;
                if (l.StartsWith(name + "=") || l.StartsWith("VICTORY_" + name + "=")) n++;
            }
            return n;
        }

        static string Stamp(Dictionary<string, string> env)
        {
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, string> p in env)
                if (Array.IndexOf(Settings.NotOfShaders, p.Key.ToUpperInvariant()) < 0) parts.Add(p.Key + "=" + p.Value);
            parts.Sort(StringComparer.Ordinal);
            return string.Join(" ", parts.ToArray());
        }

        static void Show(StringBuilder o, string what, Store s, Card c)
        {
            Dictionary<string, string> env = Settings.Environment_(s, c);
            o.AppendLine("== " + what + ": Upscaling " + Setup.Upscale(s, c) + ", Frame Generation " + Setup.Framegen(s) + ", fps " + s.Get("fps", "title") + ", Profil-Knopf: " + (Setup.PresetNow(s, c).Length > 0 ? Setup.PresetNow(s, c) : "keiner"));
            foreach (string k in Watch)
            {
                string v = Get(env, k);
                if (v != null) o.AppendLine("   " + k + "=" + v);
            }
        }

        static void Check(StringBuilder o, bool ok, string what)
        {
            if (!ok) fails++;
            o.AppendLine((ok ? "  OK    " : "  FEHLER ") + what);
        }
    }
}
