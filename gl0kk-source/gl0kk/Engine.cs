// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// The engine (GL0KK 1.4, 2026-12-06): GL0KK-Engine.exe in engine\amd (Radeon cards) or engine\nvidia (the others)
// beside GL0KK.exe, each with its runtime files: Microsoft's Direct3D 12 runtime (D3D12\) and the shader
// replacements (shader-replace\); AMD's FidelityFX DLLs come from GL0KK's fidelityfx folder. It is started with the player's settings as its switches (GL0KK_*);
// F1 in the game is GL0KK's menu (the engine's own do not open). The former renderer (victory.exe) stays in the package as "Classic", so that an
// update from 1.3 finds the files it checks for and a player can switch back.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Foxhound;

namespace GL0KK
{
    static class Engine
    {
        public const string ExeName = "GL0KK-Engine.exe";

        /// The engine's folder for this card: engine\amd on Radeon cards, engine\nvidia on the others (the other one
        /// when only that is there); null: this package has no engine.
        public static string Folder(string here, Card card)
        {
            string[] order = card.Amd ? new string[] { "amd", "nvidia" } : new string[] { "nvidia", "amd" };
            foreach (string flavour in order)
            {
                string dir = Path.Combine(here, "engine", flavour);
                if (File.Exists(Path.Combine(dir, ExeName))) return dir;
            }
            return null;
        }

        /// The renderer the player chose on the System page: the engine unless "classic".
        public static bool Wanted(Store s) { return s.Get("renderer", "engine") != "classic"; }

        /// Whether the next start is the engine's (for what is shown before it, such as the RAM it needs).
        public static bool On;

        public static void Refresh(Store s, string here, Card card) { On = Wanted(s) && Folder(here, card) != null; }

        /// For a test only (target\claude\envtest146): a folder in place of %LOCALAPPDATA%, so that a test never touches
        /// the player's data. Null in GL0KK.
        internal static string TestLocal;

        static string Local { get { return TestLocal ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }

        static string ProfileFolder(Store s)
        {
            string profile = s.Get("profile", "1");
            return profile == "2" || profile == "3" || profile == "4" ? "data-profile" + profile : "data";
        }

        /// The engine's data folder (saves, the game's settings): %LOCALAPPDATA%\GL0KK\data, or data-profile2..4.
        public static string DataDir(Store s) { return Path.Combine(Local, "GL0KK", ProfileFolder(s)); }

        /// GL0KK 1.4.6: profile `n`'s data folder (1: data, 2 to 4: data-profile2..4), as DataDir names the chosen one's.
        public static string DataDirOf(int n)
        {
            return Path.Combine(Local, "GL0KK", n >= 2 && n <= 4 ? "data-profile" + n.ToString(CultureInfo.InvariantCulture) : "data");
        }

        /// The folder GL0KK's Saves page opens with the engine: %LOCALAPPDATA%\GL0KK (data, data-profile2..4, archive).
        public static string DataRoot { get { return Path.Combine(Local, "GL0KK"); } }

        static bool HasFiles(string dir)
        {
            if (!Directory.Exists(dir)) return false;
            using (IEnumerator<string> e = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).GetEnumerator()) return e.MoveNext();
        }

        /// GL0KK 1.4.6: whether profile `n` has a save for the engine (the Saves page looked at the Classic renderer's
        /// folders only, also with the engine): a file in the engine's saves folder of it; while the engine has none
        /// for it, a file in the Classic renderer's (CopySaves copies those in at the engine's first start). True when it
        /// cannot be told.
        public static bool SaveUsed(int n)
        {
            try
            {
                string saves = Path.Combine(DataDirOf(n), "7952987A", "saves");
                if (Directory.Exists(saves)) return HasFiles(saves);
                string folder = n >= 2 && n <= 4 ? "data-profile" + n.ToString(CultureInfo.InvariantCulture) : "data";
                return HasFiles(Path.Combine(Local, "victory", folder, "7952987A", "saves"));
            }
            catch (Exception) { return true; }
        }

        /// GL0KK 1.4.6: profile `n`'s engine save put away for a new start, as Foxhound Monitor's Saves.Archive does for
        /// the Classic renderer: the title's folder of its data folder (saves, the game's stored settings) moved to
        /// %LOCALAPPDATA%\GL0KK\archive\<data folder>-<time> (nothing is deleted). The player's settings are put back
        /// (the game's settings file and the engine's settings.ini), and an empty saves folder keeps the Classic
        /// renderer's save from being copied in at the next start (CopySaves copies only when the engine has none).
        /// Null if it could not be moved (`error`; nothing changed then), else the folder it went to ("" if there was none).
        public static string ArchiveSave(int n, out string error)
        {
            error = null;
            string data = DataDirOf(n), title = Path.Combine(data, "7952987A"), to = "";
            try
            {
                if (Directory.Exists(title))
                {
                    to = Path.Combine(Local, "GL0KK", "archive", Path.GetFileName(data) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
                    if (Directory.Exists(to)) { error = "an archive of this second is there already"; return null; }
                    Directory.CreateDirectory(to);
                    try { Directory.Move(title, Path.Combine(to, "7952987A")); }
                    catch (Exception)
                    {
                        try { Directory.Delete(to); } catch (Exception) { }   // (only the empty folder just made, not recursively)
                        throw;
                    }
                }
            }
            catch (Exception e) { error = e.Message; return null; }
            try
            {
                Directory.CreateDirectory(Path.Combine(title, "saves"));
                if (to.Length > 0)
                    foreach (string keep in new string[] { "settings.ini", Path.Combine("storage", "settings", "settings.xml"), Path.Combine("storage", "settings", "settings.xml.gl0kk-backup") })
                    {
                        string from = Path.Combine(Path.Combine(to, "7952987A"), keep), back = Path.Combine(title, keep);
                        if (!File.Exists(from) || File.Exists(back)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(back));
                        File.Copy(from, back);
                    }
            }
            catch (Exception) { }
            return to;
        }

        /// The engine's caches (translated shaders, pipelines), one per flavour.
        public static string CacheDir(string engineDir) { return Path.Combine(Local, "GL0KK", "cache", Path.GetFileName(engineDir)); }

        /// Whether the shader cache of this card's engine is made (more than 50 MB in it).
        public static bool CacheReady(string here, Card card)
        {
            try
            {
                string dir = Folder(here, card);
                if (dir == null) return false;
                string cache = CacheDir(dir);
                if (!Directory.Exists(cache)) return false;
                long sum = 0;
                // (enumerated, not listed: the cache holds tens of thousands of files; it stops at 50 MB)
                foreach (string f in Directory.EnumerateFiles(cache, "*", SearchOption.AllDirectories))
                {
                    sum += new FileInfo(f).Length;
                    if (sum > (50L << 20)) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        /// GL0KK 1.4.6: the engine a cache was filled by, a stamp in it (this file: the MD5 of its GL0KK-Engine.exe, then
        /// GL0KK's version and the time), written when the engine's pipelines are made (gl0kk-ready, Play.cs). Another
        /// engine (an update of GL0KK that brings a new one) translates the shaders and makes the pipelines again, once,
        /// though the cache is full (CacheReady): about 5 minutes on a fast PC (RX 9070 XT, 7 December 2026: 4.4 to 4.8
        /// minutes with 1.4.5's engine from the cache of the one before). The engine itself only uses the folders in it.
        public const string StampName = "gl0kk-engine.txt";

        // The engines of GL0KK 1.4.5 (AMD v1.2.1, NVIDIA v1.2.3), whose caches have no stamp yet.
        static readonly string[] Engines145 = { "650485fa262b42f2bcd1875239859f03", "da279f579d6c4a84775eec6dfe1e1e4f" };
        // GL0KK 1.4.6's engines: 1.4.5's commits with GL0KK's speed-ups (perf_fix.py), which make the same pipelines, so a
        // cache 1.4.5's engines filled (no stamp) is theirs as well (7 December 2026: 1.4.5's AMD cache taken by 1.4.6's
        // engine as it was, every pipeline made in 67 s, nothing made again).
        // (16:20) The same engines built again with the switch for ray tracing (rt_fix.py: only apps/larp run.rs differs,
        // tag 149): the same pipelines too; the first build (a976d44f, 72f75446) stays listed for caches stamped by it.
        static readonly string[] Engines146 = { "a976d44f5ced474ba4aeb23a674bd655", "72f75446f02ffab646fbbcecda3a42c4",
                                                "39fbd593017ee408ec808163578d0069", "0bd9cfee17a36930036654988a3eb04f" };

        /// Whether an engine is one of those that make 1.4.5's pipelines (1.4.5's and 1.4.6's).
        static bool SamePipelines(string md5)
        {
            return Array.IndexOf(Engines145, md5) >= 0 || Array.IndexOf(Engines146, md5) >= 0;
        }

        static string md5Of, md5Value;
        static long md5Length;
        static DateTime md5Time;

        /// The MD5 of the GL0KK-Engine.exe in `engineDir`, worked out again only when that file changed; null if it
        /// cannot be read.
        public static string EngineMd5(string engineDir)
        {
            try
            {
                string exe = Path.Combine(engineDir, ExeName);
                FileInfo f = new FileInfo(exe);
                if (!f.Exists) return null;
                lock (Engines145)
                {
                    if (md5Of == exe && md5Length == f.Length && md5Time == f.LastWriteTimeUtc) return md5Value;
                    using (System.Security.Cryptography.MD5 h = System.Security.Cryptography.MD5.Create())
                    using (FileStream s = File.OpenRead(exe))
                        md5Value = BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
                    md5Of = exe; md5Length = f.Length; md5Time = f.LastWriteTimeUtc;
                    return md5Value;
                }
            }
            catch (Exception) { return null; }
        }

        /// GL0KK 1.4.6: whether the shader cache of this card's engine was filled by another engine, so that the next
        /// start prepares the shaders and pipelines again though CacheReady says made: its stamp names another engine,
        /// or it has none (made before 1.4.6) and this engine is not one of 1.4.5's or 1.4.6's (which make the same
        /// pipelines). False when there is no cache (a
        /// first start, not an update) or when it cannot be told.
        public static bool CacheStale(string here, Card card)
        {
            try
            {
                string dir = Folder(here, card);
                if (dir == null) return false;
                string cache = CacheDir(dir);
                if (!Directory.Exists(cache)) return false;
                string md5 = EngineMd5(dir);
                if (md5 == null) return false;
                string stamp = Path.Combine(cache, StampName);
                if (File.Exists(stamp))
                {
                    string[] lines = File.ReadAllLines(stamp);
                    if (lines.Length == 0) return true;
                    string was = lines[0].Trim();
                    // (16:20) a stamp of another engine of those that make the same pipelines counts as this one's
                    return was != md5 && !(SamePipelines(was) && SamePipelines(md5));
                }
                return !SamePipelines(md5);
            }
            catch (Exception) { return false; }
        }

        /// GL0KK 1.4.6: the stamp (StampName) written into `cacheDir` once the engine in `engineDir` has made its
        /// pipelines there; left as it is when it names that engine already. Best effort: a stamp not written only
        /// means the words of an engine update once more.
        public static void StampCache(string cacheDir, string engineDir)
        {
            try
            {
                string md5 = EngineMd5(engineDir);
                if (md5 == null || string.IsNullOrEmpty(cacheDir) || !Directory.Exists(cacheDir)) return;
                string stamp = Path.Combine(cacheDir, StampName);
                if (File.Exists(stamp))
                {
                    string[] lines = File.ReadAllLines(stamp);
                    if (lines.Length > 0 && lines[0].Trim() == md5) return;
                }
                File.WriteAllText(stamp, md5 + "\r\nGL0KK " + Program.Version + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\r\n");
            }
            catch (Exception) { }
        }

        /// The engine's list of the title's pipeline creations, kept in its cache (`cacheDir`, CacheDir or the one a
        /// further switch GL0KK_CACHE_DIR names) for the next start.
        public static string ListFile(string cacheDir) { return Path.Combine(cacheDir, "pipelines", "created-pipelines.bin"); }

        /// A list that names this many pipelines or more names the game world's too (RX 9070 XT, 6 December 2026: 83,627
        /// once the world was loaded, about 60,600 before; the title creates the same ones on every card).
        public const int WorldListed = 75000;

        /// Whether the game world was loaded with this engine's cache: its pipelines are then all in the engine's list,
        /// and a start makes all of them before the game opens (no first-start question). Noted with the time the
        /// cache's pipelines folder was made (a new cache is not loaded yet); a list made before that was noted counts
        /// when it is as large as one that names the world's pipelines (about 52 MB then, about 37 MB without).
        public static bool WorldKnown(Store s, string cacheDir)
        {
            string stamp = CacheStamp(cacheDir);
            if (stamp == null) return false;
            if (s.Get("engine_world_" + Path.GetFileName(cacheDir), "") == stamp) return true;
            try { return new FileInfo(ListFile(cacheDir)).Length >= 45000000; }
            catch (Exception) { return false; }
        }

        public static void NoteWorld(Store s, string cacheDir)
        {
            string stamp = CacheStamp(cacheDir);
            if (stamp != null) s.Set("engine_world_" + Path.GetFileName(cacheDir), stamp);
        }

        static string CacheStamp(string cacheDir)
        {
            try
            {
                string list = ListFile(cacheDir);
                if (!File.Exists(list)) return null;
                return Directory.GetCreationTimeUtc(Path.GetDirectoryName(list)).Ticks.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception) { return null; }
        }

        /// Once: the saves and the game's stored settings of the Classic renderer's data folder copied into the
        /// engine's (copied, never moved: the old ones stay where they are). A line for the status, or null.
        public static string CopySaves(Store s)
        {
            string from = Path.Combine(Local, "victory", ProfileFolder(s), "7952987A");
            string to = Path.Combine(DataDir(s), "7952987A");
            if (Directory.Exists(Path.Combine(to, "saves")) || !Directory.Exists(Path.Combine(from, "saves"))) return null;
            int n = 0;
            foreach (string part in new string[] { "saves", "storage" })
            {
                string src = Path.Combine(from, part);
                if (!Directory.Exists(src)) continue;
                foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    string dst = Path.Combine(Path.Combine(to, part), f.Substring(src.Length).TrimStart('\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    if (!File.Exists(dst)) { File.Copy(f, dst); n++; }
                }
            }
            return n > 0 ? string.Format(CultureInfo.InvariantCulture, "Your saves were copied for the new engine ({0} files; the old ones stay as they are).", n) : null;
        }

        /// NVIDIA's shader heap for the engine (driver setting 0x001ABC0F, read by `GL0KK-Engine.exe nv-profile`
        /// without administrator rights): true when set, false at the driver's 512 MB, null when not known (no NVIDIA
        /// driver). With 512 MB the game can end right after its loading screen (0x887A0005).
        public static bool? NvHeapSet(string engineExe)
        {
            try
            {
                ProcessStartInfo i = new ProcessStartInfo(engineExe, "nv-profile");
                i.UseShellExecute = false; i.CreateNoWindow = true;
                i.RedirectStandardOutput = true; i.RedirectStandardError = true;
                using (Process p = Process.Start(i))
                {
                    string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(15000);
                    if (o.IndexOf("not set", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                    if (o.IndexOf("MiB (0x", StringComparison.Ordinal) >= 0) return true;
                    return null;
                }
            }
            catch (Exception) { return null; }
        }

        /// The shader heap set to `mb` in NVIDIA's driver profile for the engine (`nv-profile --mb`), which needs
        /// administrator rights: Windows asks. False: declined or failed.
        public static bool SetNvHeap(string engineExe, int mb)
        {
            try
            {
                ProcessStartInfo i = new ProcessStartInfo(engineExe, "nv-profile --mb " + mb.ToString(CultureInfo.InvariantCulture));
                i.UseShellExecute = true; i.Verb = "runas"; i.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(i))
                {
                    p.WaitForExit(60000);
                    return p.HasExited && p.ExitCode == 0;
                }
            }
            catch (Exception) { return false; }
        }

        /// The scene's share of the output for an upscaling mode.
        static string Scale(string mode)
        {
            return mode == "dlaa" ? "1.0" : mode == "quality" ? "0.667" : mode == "performance" ? "0.5" : "0.58";
        }

        /// The engine's switches from the player's settings.
        public static Dictionary<string, string> Environment_(Store s, Card card, string gameExe, string engineDir)
        {
            Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            env["GL0KK_GAME_DIR"] = Path.GetDirectoryName(gameExe);
            env["GL0KK_DATA_DIR"] = DataDir(s);
            env["GL0KK_CACHE_DIR"] = CacheDir(engineDir);
            env["GL0KK_SHADER_REPLACE"] = Path.Combine(engineDir, "shader-replace");
            // AMD's FidelityFX DLLs: GL0KK's fidelityfx folder (shared with Classic), or the one the player set.
            // GL0KK 1.4.3: of the two, the one with the newer frame generation DLL. GL0KK brings AMD's SDK 2.4.0 (frame
            // generation 4.0.2, the version the engine is built for: its AI frame generation on Radeon RX 9000); a folder
            // set before (FIDELITYFX_DIR) can hold older DLLs, whose AI frame generation refuses the engine's version.
            string ownFfx = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(engineDir)), "fidelityfx");
            string setFfx = Setup.FfxPath(s);
            env["GL0KK_FSR_PATH"] = setFfx == null || FramegenVersion(ownFfx) > FramegenVersion(setFfx) ? ownFfx : setFfx;
            // The title's intro plays, as on the console (the owner, 6 December 2026); a line GL0KK_SKIP_INTRO=1 in the
            // further switches still skips it.
            // GL0KK's own start (the owner, 6 December 2026: as with 1.3, "nichts mehr von Larp"; ui_fix.py in the engine's
            // build): the game's window stays hidden while its pipelines are made, the launcher shows their count, then
            // the window (GL0KK_START_HIDDEN; the engine shows it itself if the launcher ends first, GL0KK_LAUNCHER_PID);
            // F1 in the game is GL0KK's menu, the engine's own menu (F10) and panel (F9) do not open
            // (GL0KK_LAUNCHER_KEYS). A line GL0KK_START_HIDDEN=0 in the further switches shows the window from the start.
            env["GL0KK_START_HIDDEN"] = "1";
            env["GL0KK_LAUNCHER_KEYS"] = "1";
            env["GL0KK_LAUNCHER_PID"] = Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture);
            // (GL0KK 1.4.6: 3440x1440 and 5120x1440 too, the engine's native ultrawide output: Setup.ResValues)
            string res = s.Get("resolution", "1440");
            env["GL0KK_RESOLUTION"] = Setup.ResWidth(res).ToString(CultureInfo.InvariantCulture) + "x" + Setup.ResHeight(res).ToString(CultureInfo.InvariantCulture);
            string fps = s.Get("fps", "title");
            env["GL0KK_FRAME_RATE"] = fps == "40" ? "40" : fps == "60" ? "60" : "30";
            string display = s.Get("display", "fullscreen");
            // GL0KK's "Fullscreen" is a borderless window that fills the monitor (as its label says), so the engine's
            // borderless; "Borderless window" and "Window" are the engine's window with a frame.
            env["GL0KK_DISPLAY_MODE"] = display == "fullscreen" ? "borderless" : "windowed";
            // GL0KK 1.4.6 (Graphics): HDR10 (the engine's hdr.rs: only while HDR is on in Windows, else SDR as before) and,
            // on its native ultrawide picture, the radar at the picture's edge (hud_layout.rs, experimental there; the
            // variable takes the option's text only, larp-hle settings.rs env: "centered" or "screen edges", not 0/1).
            if (s.Get("hdr", "off") == "on") env["GL0KK_HDR"] = "1";
            if (Setup.Ultrawide(res) && s.Get("hud_edges", "0") == "1") env["GL0KK_HUD_PLACEMENT"] = "screen edges";
            // Upscaling: DLSS where the launcher has NVIDIA's files (Streamline's folder holds nvngx_dlss.dll), else AMD FSR
            // (FSR 4 on Radeon RX 9000); "off" leaves the game's own upscaling.
            bool dlss = Settings.DlssUsable(s, card);
            if (dlss) env["GL0KK_DLSS_PATH"] = Settings.StreamlineDir(s);
            string up = Setup.Upscale(s, card);
            if (up == "off") env["GL0KK_UPSCALER"] = "off";
            else
            {
                env["GL0KK_UPSCALER"] = dlss ? "dlss" : "fsr";
                env["GL0KK_UPSCALER_SCALE"] = Scale(up);
                // GL0KK 1.4.6: FSR 3.1 on Radeon cards before the RX 9000, as the Graphics page says: the runtime's own
                // pick there can be FSR 4, which costs an RX 7000 about 11 % of its frame rate (measured on an RX 7900
                // XTX by VGLALALA's ReVictory-RDNA3). The engine's GL0KK_FSR_VERSION takes the newest 3.1.x the runtime
                // offers (and its own pick if it refuses that); a line GL0KK_FSR_VERSION=4 in the further switches below
                // still wins.
                if (!dlss && card.Amd && !Setup.Rdna4(card)) env["GL0KK_FSR_VERSION"] = "3.1";
            }
            // Frame generation: DLSS's on RTX 40/50 (3x and 4x on RTX 50), AMD's elsewhere; Lossless Scaling's is the
            // player's own app (a window for it, none of ours).
            string fg = Setup.Framegen(s);
            if (fg == "1" || fg == "3" || fg == "4")
            {
                env["GL0KK_FRAME_GENERATION"] = fg == "1" || !card.Rtx50 ? "2x" : fg + "x";
                env["GL0KK_FRAME_GENERATOR"] = dlss ? "dlss" : "fsr";
            }
            else if (fg == "fsr")
            {
                env["GL0KK_FRAME_GENERATION"] = "2x";
                env["GL0KK_FRAME_GENERATOR"] = "fsr";
            }
            else
            {
                env["GL0KK_FRAME_GENERATION"] = "off";
                if (fg == "lossless") env["GL0KK_DISPLAY_MODE"] = "windowed";
            }
            if (s.Get("textures", "auto") == "ondemand") env["GL0KK_TEXTURE_DETAIL"] = "1";
            // GL0KK 1.4.1: the button hints beside PLAY and the keys of the Controls page hold for the engine too (1.4
            // left them to the engine: its own keys, Shift on A, which is jump in this game, and Xbox hints whenever a
            // pad was connected). A line of the further switches below still wins.
            string prompts = Extra.Get(s, "KEY_PROMPTS");
            if (prompts == "1") env["GL0KK_PROMPTS"] = "keys";
            else if (prompts == "0") env["GL0KK_PROMPTS"] = "xbox";
            // GL0KK 1.4.4: a PlayStation pad's buttons (the engine redraws the title's button pictures: cross, circle,
            // square, triangle, L1 to R2, L3 and R3, the touchpad for View, Options for Menu).
            else if (prompts == "ps") env["GL0KK_PROMPTS"] = "playstation";
            if (WriteControls(ControlSet.Load(), ControlsIni(s))) env["GL0KK_CONTROLS_INI"] = ControlsIni(s);
            // GL0KK 1.4.2: the camera turned by the mouse directly, 1:1 (switch on the Controls page; on by default).
            env["GL0KK_MOUSE_CAMERA"] = s.Get("mouse_camera", "direct") == "stick" ? "stick" : "direct";
            // GL0KK 1.4.6: a PlayStation pad's effects (adaptive triggers, light bar, R2 notch, PS5 rumble), which the
            // engine forwards whenever such a pad is connected (its default), turned off by the switch on the Controls
            // page; on, nothing is set. A line of the further switches below still wins.
            if (s.Get("ds_triggers", "auto") == "off") env["GL0KK_DS_TRIGGERS"] = "0";
            // GL0KK 1.4.6 (Quality page, the owner on 7 December 2026: a switch that takes ray tracing out, asked for by
            // players, though it looks worse): Ray tracing Off is the engine's GL0KK_RAY_TRACING=off (rt_fix.py in its
            // build): the title's ray-tracing structures are not built and its ray programs are dropped. On an RX 9070 XT
            // about 1.4 GB less video memory, everything in shade much darker, the frame rate as before (bench\rt149-*).
            // "Reduced" goes into the engine's settings.ini (TitleSettings.ApplyRt). A line of the further switches wins.
            if (TitleSettings.RtMode(s) == "off") env["GL0KK_RAY_TRACING"] = "off";
            // The further switches (System page): those for the engine (GL0KK_...) go through as written.
            foreach (string raw in s.Get("extra", "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                string name = line.Substring(0, eq).Trim();
                if (name.StartsWith("GL0KK_", StringComparison.OrdinalIgnoreCase)) env[name.ToUpperInvariant()] = line.Substring(eq + 1).Trim();
            }
            // GL0KK 1.4.3: AMD's AI frame generation (Radeon RX 9000 with frame generation DLL 4.0.2 or newer) paced from
            // the title's present, not from when the generated frame is made: tested by the owner on an RX 9070 XT on
            // 6 December 2026 (even motion; paced from the made frame, 70 fps felt like 40 to 50). Decided after the
            // further switches, from what they leave; a line GL0KK_FG_PACE_MADE there still wins.
            string gen;
            if (Setup.Rdna4(card) && !env.ContainsKey("GL0KK_FG_PACE_MADE") && env["GL0KK_FRAME_GENERATION"] != "off"
                && env.TryGetValue("GL0KK_FRAME_GENERATOR", out gen) && gen == "fsr"
                && FramegenVersion(env["GL0KK_FSR_PATH"]) >= new Version(4, 0, 2))
                env["GL0KK_FG_PACE_MADE"] = "0";
            return env;
        }

        /// The version of AMD's frame generation DLL in `dir` beside its loader; 0.0 if either is missing or unreadable.
        static Version FramegenVersion(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return new Version(0, 0);
            try
            {
                string dll = Path.Combine(dir, Setup.FramegenDll);
                if (!File.Exists(dll) || !File.Exists(Path.Combine(dir, Setup.LoaderDll))) return new Version(0, 0);
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(dll);
                return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
            }
            catch (Exception) { return new Version(0, 0); }
        }

        /// The engine's controls.ini that GL0KK writes (GL0KK_CONTROLS_INI), in the engine's data folder.
        public static string ControlsIni(Store s) { return Path.Combine(DataDir(s), "controls.ini"); }

        // The pad's buttons in the order of ControlSet.Names (menu .. rt, then the four moves), as the engine's
        // controls.ini names them; the look keys have no counterpart there (the mouse looks).
        static readonly string[] IniButtons = { "menu", "view", "a", "b", "x", "y", "dpadup", "dpaddown", "dpadleft",
            "dpadright", "lb", "rb", "ls", "rs", "lt", "rt", "moveup", "movedown", "moveleft", "moveright" };
        // The engine's own keys beside the buttons (P and M pause, Enter A, Backspace B, E the D-pad right): off, so that
        // only the Controls page's keys press a button. Their other names, which the engine also reads, are left out.
        static readonly string[] IniOff = { "pause", "map", "confirm", "cancel", "interact" };
        static readonly string[] IniAliases = { "start", "back", "select", "sprint", "jump", "melee", "reload",
            "enter_vehicle", "weapon_wheel", "cover", "crouch", "look_behind", "dpad_up", "dpad_down", "dpad_left",
            "dpad_right", "aim_key", "shoot_key", "move_up", "move_down", "move_left", "move_right", "invert_y",
            "keyboard_driving" };

        /// Writes the keys of GL0KK's Controls page (c) as the engine's controls.ini at `path`: each button with the
        /// page's keys (virtual keys in hex, "none" for none), the engine's extra keys off, the look up/down setting, and
        /// W and S as gas and brake in a driver's seat (keyboard_driving), as with Classic. Lines the engine wrote itself
        /// (the mouse speed of [ and ]) stay. False if it cannot be written; the engine keeps its own keys then.
        public static bool WriteControls(ControlSet c, string path)
        {
            List<string> ours = new List<string>(IniButtons);
            ours.AddRange(IniOff);
            ours.AddRange(IniAliases);
            StringBuilder b = new StringBuilder();
            b.Append("; Written by GL0KK at every start from its Controls page: change the keys there.\r\n");
            try
            {
                if (File.Exists(path))
                    foreach (string line in File.ReadAllLines(path))
                    {
                        string t = line.Trim();
                        int eq = t.IndexOf('=');
                        if (t.Length == 0 || t.StartsWith(";") || t.StartsWith("#")) continue;
                        if (eq > 0 && ours.Contains(t.Substring(0, eq).Trim().ToLowerInvariant())) continue;
                        b.Append(t).Append("\r\n");
                    }
                for (int i = 0; i < IniButtons.Length; i++)
                {
                    List<string> keys = new List<string>();
                    for (int k = 0; k < 2; k++)
                        if (c.Keys[2 * i + k] != 0) keys.Add("0x" + c.Keys[2 * i + k].ToString("X2", CultureInfo.InvariantCulture));
                    b.Append(IniButtons[i]).Append(" = ").Append(keys.Count > 0 ? string.Join(", ", keys.ToArray()) : "none").Append("\r\n");
                }
                foreach (string off in IniOff) b.Append(off).Append(" = none\r\n");
                b.Append("invert_y = ").Append(c.InvertY ? "1" : "0").Append("\r\n");
                b.Append("keyboard_driving = 1\r\n");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, b.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
