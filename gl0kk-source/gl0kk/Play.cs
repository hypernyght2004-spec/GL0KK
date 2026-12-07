// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// Starting the game: foxhound's launcher's way, step for step (launcher\Launcher.cs, MainForm): the same switches,
// the shaders translated once per build and set of switches (the same stamp file, so either launcher knows what the
// other prepared), the pipelines compiled, the same log, F1 and F2 from the game's window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Foxhound;

namespace GL0KK
{
    partial class MainWindow
    {
        Process game;          // the running title
        Process tool;          // a preparing tool
        volatile bool cancelled;
        bool preparing, quitting;
        StreamWriter log;
        string logPath = "";
        IntPtr window = IntPtr.Zero;
        GameMenu menu;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();

        // The engine started with its window hidden (GL0KK_START_HIDDEN, ui_fix.py in the engine's build): the title's
        // window ("gl0kk-window"), whether its pipelines are made ("gl0kk-ready") and the window shown, the engine's
        // cache folder, whether the list it keeps names the game world's pipelines (from its line "... in earlier runs are
        // queued listed=<n>"), the frames shown per frame of the game (frame generation, for the FPS shown).
        IntPtr engineWindow = IntPtr.Zero;
        bool engineReady, engineShown, engineListedWorld;
        string engineCache = "";
        bool engineKeysFromPage;        // the engine runs with the Controls page's keys (controls.ini by GL0KK)
        bool enginePlayStation;         // GL0KK 1.4.4: the engine was started with a PlayStation pad's buttons (GL0KK_PROMPTS)
        double engineShownPerFrame = 1;
        DateTime engineStarted;
        // GL0KK 1.4.6: the engine's folder of this session (its stamp goes into the cache at "gl0kk-ready"), and whether
        // its cache was filled by another engine (Engine.CacheStale: the words of a first start at once, not after 20 s).
        string engineDirUsed = "";
        bool engineStale;
        // GL0KK's own panel over the game for a batch of pipelines made in it (in place of the engine's): the batch's
        // count, since when it runs, whether it is the first load of the game world.
        InGamePanel pipes;
        int batchMade, batchOf;
        bool batchCache, batchOn, batchFirstWorld;
        DateTime batchFrom;

        string Victory { get { return Path.Combine(here, Settings.Diag(store) ? "victory-diag.exe" : "victory.exe"); } }

        void FirstStart()
        {
            Engine.Refresh(store, here, card);
            if (!File.Exists(Victory) && Engine.Folder(here, card) == null)
            {
                Say("GL0KK's files are incomplete – please unpack the whole GL0KK package again.", Gl.Bad);
                return;
            }
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe))
            {
                MessageBox.Show(this, "Welcome to GL0KK.\n\nPick the folder with your own copy of the game (the folder with its .exe). You are asked this only once.", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Information);
                PickGame();
                RefreshAll();
            }
            if (store.Get("gl0kk_shortcut", "0") != "1" && File.Exists(store.Get("game_exe", "")))
            {
                if (MakeShortcut()) Say("A shortcut to GL0KK is now on the desktop.", Gl.Good);
                store.Set("gl0kk_shortcut", "1");
                store.Save();
            }
            // Once, at the first start that has a game folder: this PC is looked at and settings are proposed (as foxhound's
            // launcher does; not when a shortcut starts the game at once).
            if (!playAtOnce && store.Get("recommended_asked", "0") != "1" && File.Exists(store.Get("game_exe", "")))
            {
                store.Set("recommended_asked", "1");
                store.Save();
                if (Recommended.Ask(this, store, card, true)) { store.Save(); RefreshAll(); }
                Say("Tip: the preset “Balanced” (below) sets everything up for a Discord stream.", Gl.A2);
            }
            if (playAtOnce && File.Exists(store.Get("game_exe", ""))) Play();
        }

        void PickGame()
        {
            while (true)
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "The folder with your own copy of the game (the folder with its .exe).";
                    d.ShowNewFolderButton = false;
                    string now = store.Get("game_exe", "");
                    if (now.Length > 0) d.SelectedPath = Path.GetDirectoryName(now);
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    string exe = Settings.FindExecutable(d.SelectedPath);
                    if (exe != null)
                    {
                        // The game's own files beside its .exe (GL0KK 1.1): asked before such a folder is taken.
                        List<string> missing = GameFiles.Missing(exe, false);
                        if (missing.Count > 0 && MessageBox.Show(this, GameFiles.Text(missing) + "\n\nUse this folder anyway?", "GL0KK", MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) continue;
                        store.Set("game_exe", exe);
                        store.Save();
                        Say("Game found.", Gl.Good);
                        return;
                    }
                    if (MessageBox.Show(this, "The game's .exe was not found in this folder (or one level below). Pick another folder?", "GL0KK", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return;
                }
            }
        }

        // The folder of sl.interposer.dll: the folder given, or below it (an SDK's bin\x64).
        static string InterposerFolder(string folder, int depth)
        {
            try
            {
                if (File.Exists(Path.Combine(folder, "sl.interposer.dll"))) return folder;
                if (depth == 0) return null;
                foreach (string sub in Directory.GetDirectories(folder))
                {
                    string name = Path.GetFileName(sub).ToLowerInvariant();
                    if (name == "development" || name == "arm64" || name == "x86") continue;
                    string found = InterposerFolder(sub, depth - 1);
                    if (found != null) return found;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        void FindStreamline()
        {
            foreach (string guess in new string[] { Environment.GetEnvironmentVariable("VICTORY_STREAMLINE_DIR"), Path.Combine(here, "streamline") })
            {
                if (string.IsNullOrEmpty(guess) || !Directory.Exists(guess)) continue;
                string found = InterposerFolder(guess, 3);
                if (found != null) { store.Set("streamline_dir", found); return; }
            }
            if (!store.Has("dlss")) store.Set("dlss", "off");
        }

        void PickCache()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "A folder for the caches (translated shaders, pipelines: a few GB). They are made there once more at the next start. Pick the default folder to go back.";
                d.ShowNewFolderButton = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string chosen = Path.GetFullPath(d.SelectedPath);
                bool isDefault = string.Equals(chosen.TrimEnd(Path.DirectorySeparatorChar), Settings.DefaultCacheDir.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
                store.Set("cache_dir", isDefault ? "" : chosen);
                store.Save();
            }
        }

        void PickStreamline()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "The folder of NVIDIA's Streamline SDK (its bin\\x64 has sl.interposer.dll).";
                d.ShowNewFolderButton = false;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string found = InterposerFolder(d.SelectedPath, 3);
                if (found == null)
                {
                    MessageBox.Show(this, "No sl.interposer.dll in this folder or below.", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                store.Set("streamline_dir", found);
                Setup.ToDlss(store, card);
                store.Save();
            }
        }

        /// System -> NVIDIA Streamline: on a GeForce RTX card without it, the download is offered first (No: a folder
        /// picked by hand, as before).
        void ChangeStreamline()
        {
            if (StreamlineGet.Missing(store, card)) AskStreamline();
            else PickStreamline();
        }

        /// The download offered with NVIDIA's licence, size and source (Yes: fetched; No: a folder picked by hand).
        /// True when DLSS is set up afterwards.
        bool AskStreamline()
        {
            DialogResult r = MessageBox.Show(this, StreamlineGet.Question(false), "GL0KK – DLSS", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Yes) return GetStreamline();
            if (r == DialogResult.No)
            {
                PickStreamline();
                return Setup.Dlss(store, card);
            }
            return false;
        }

        /// At PLAY on a GeForce RTX card without Streamline: DLSS offered (No: not asked again). False: not started.
        bool OfferDlss()
        {
            if (!StreamlineGet.Missing(store, card) || store.Get("dlss_offer", "") == "no") return true;
            DialogResult r = MessageBox.Show(this, StreamlineGet.Question(true), "GL0KK – DLSS", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.No)
            {
                store.Set("dlss_offer", "no");
                store.Save();
                return true;
            }
            GetStreamline();
            return true;
        }

        /// NVIDIA's Streamline fetched and checked (StreamlineGet), with its progress; true when DLSS is set up.
        bool GetStreamline()
        {
            using (StreamlineDialog d = new StreamlineDialog())
            {
                d.ShowDialog(this);
                if (d.Result == null)
                {
                    if (d.Why != "cancelled")
                        MessageBox.Show(this, "DLSS could not be set up: " + d.Why + ".\n\nTry again under System → NVIDIA Streamline, or pick an unpacked Streamline SDK folder there.", "GL0KK – DLSS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Say(d.Why == "cancelled" ? "DLSS download stopped." : "DLSS is not set up: " + d.Why, Gl.Warn);
                    return false;
                }
                store.Set("streamline_dir", d.Result);
                Setup.ToDlss(store, card);
                store.Save();
                Say("DLSS is set up (" + Setup.Mode(Setup.Upscale(store, card)) + "; change it under Graphics).", Gl.Good);
                return true;
            }
        }

        /// The shortcut on the desktop to GL0KK; GL0KK 1.4.6: `play`, "GL0KK Play", one that starts the game at once
        /// (GL0KK.exe --play), straight into the game.
        bool MakeShortcut(bool play = false)
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), play ? "GL0KK Play.lnk" : "GL0KK.lnk");
            return WriteShortcut(path, Application.ExecutablePath, play ? "--play" : "", here,
                play ? "GL0KK – starts the game at once" : "GL0KK – Game Launcher");
        }

        static bool WriteShortcut(string path, string exe, string arguments, string folder, string description)
        {
            try
            {
                IShellLinkW link = (IShellLinkW)new ShellLinkObject();
                link.SetPath(exe);
                if (arguments.Length > 0) link.SetArguments(arguments);
                link.SetWorkingDirectory(folder);
                link.SetDescription(description);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(path, false);
                return true;
            }
            catch (Exception) { return false; }
        }

        // ---- preparing and starting ----

        void Play()
        {
            if (game != null || preparing || Program.Snapshot) return;
            SaveExtraBox();
            store.Save();
            // GL0KK 1.4: the engine, unless the player chose Classic (System page) or this package has none.
            Engine.Refresh(store, here, card);
            string engineDir = Engine.Wanted(store) ? Engine.Folder(here, card) : null;
            if (engineDir != null) { PlayEngine(engineDir); return; }
            if (!File.Exists(Victory)) { Say("The Classic renderer is not in GL0KK's folder.", Gl.Bad); return; }
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe))
            {
                PickGame();
                exe = store.Get("game_exe", "");
                if (exe.Length == 0 || !File.Exists(exe)) return;
            }
            List<string> lacking = GameFiles.Missing(exe, true);
            if (lacking.Count > 0)
            {
                // Without them the game stops at its first call into one (victory.exe says so only in its log).
                Say("Game files missing: " + string.Join(", ", lacking.ToArray()) + ".", Gl.Bad);
                if (MessageBox.Show(this, GameFiles.Text(lacking) + "\n\nPick the game's folder again?", "GL0KK", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    PickGame();
                    RefreshAll();
                }
                return;
            }
            string memory = MemoryCheck.Warning();
            if (memory != null && MessageBox.Show(this, memory, "GL0KK", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!FreeUpRam()) return;
            if (!OfferDlss()) return;
            bool fetchD3d12 = D3d12Check.Missing(here);
            if (fetchD3d12 && MessageBox.Show(this, D3d12Check.Question, "GL0KK", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                Say("On Windows 10 the game needs Microsoft's Direct3D 12 runtime next to victory.exe.", Gl.Warn);
                return;
            }
            Dictionary<string, string> env = Settings.Environment_(store, card);
            // AMD's frame generation: its presenter sleeps instead of spinning, unless switched off (System page).
            if (Setup.Framegen(store) == "fsr" && Extra.Get(store, "FG_LESS_CPU") == null) env["VICTORY_FG_LESS_CPU"] = "1";
            // The title's constants read in place (renderer port 1), on Radeon RX 9000 cards unless switched off (System page):
            // measured 2026-12-02 on an RX 9070 XT + 7800X3D, same scene, A/B: preparing 31.7 -> 22.5 ms a frame,
            // copies 140 -> 29 MB a frame, 24.4 -> 30 fps (the title's cap), the card no busier (63 %).
            if (Setup.PortConstants(store, card)) env["VICTORY_PORT_CONSTANTS"] = "1";
            // The layer's helpers kept awake while a submission is made (VICTORY_PASSES_HOT=1 in foxhound's switch set,
            // its PR #13: the longest frame 525 -> 145 ms on a 16-core CPU) take the cores the game's own threads need on
            // a CPU of 16 threads or fewer: measured 2026-12-05 on a Ryzen 7 7800X3D + RX 9070 XT (city walk, 4 runs
            // against 8) about 1.7 ms a frame faster without, long frames no more. Off there unless PASSES_HOT is given
            // in the further switches; bigger CPUs keep it.
            if (Extra.Get(store, "PASSES_HOT") == null && System.Environment.ProcessorCount <= 16) env["VICTORY_PASSES_HOT"] = "0";
            // Buffers of 64 KiB made ahead by a thread of low priority (VICTORY_BUFFERS_AHEAD; the layer's own 4,096, of
            // which 1,024 are kept in store later on): when a lot of new things come into view, the title asks for thousands
            // of new buffers within a few frames, and each one the store does not hold is made while a frame waits for it.
            // Measured 2026-12-05 on an RX 9070 XT + Ryzen 7 7800X3D (the same save, driving and shooting in a busy part of
            // the city, about 5 minutes a run, 3 runs against 2): frames over 0.1 s about 15 -> about 11 per 1,000, hangs
            // over 0.3 s 6 to 9 -> 1 to 2 a run.
            // 16,384 on PCs with 24 GB of RAM or more (about 1 GB more of it), unless BUFFERS_AHEAD is given in the
            // further switches.
            if (Extra.Get(store, "BUFFERS_AHEAD") == null && MemoryCheck.RamGb() >= 24) env["VICTORY_BUFFERS_AHEAD"] = "16384";
            // The flicker watch (System page, on unless switched off with POP_WATCH=off): a few frames a second are compared
            // on a thread of low priority; flicker and texture trouble go into the log as warnings, and into the report.
            if (Extra.Get(store, "POP_WATCH") == null) env["VICTORY_POP_WATCH"] = "on";
            // Textures picked by index looked at again 40 s and 2 min after their upload too (RECHECK_LONG=0 in the further
            // switches: not): measured 2026-12-02 on a 10-minute walk, 8 textures found changed 59 s after their upload
            // that kept their old bytes on the card before, no cost in frame rate seen (29.5 fps, 1.9 % of frames over 50 ms).
            if (Extra.Get(store, "RECHECK_LONG") == null) env["VICTORY_RECHECK_LONG"] = "1";
            env["VICTORY_GAME_DIR"] = Path.GetDirectoryName(exe);
            // The Quality page's levels into the game's own settings (settings.xml in the profile's data folder);
            // nothing while no preset or setting was ever picked there.
            string quality = TitleSettings.Apply(store, env);
            if (quality != null) Say(quality, Gl.Warn);
            string console = Settings.SeriesS(store) ? "series-s" : "series-x";
            cancelled = false;
            preparing = true;
            Go("start");
            Stage("Preparing", "", -1, 0);
            RefreshHome();
            Thread t = new Thread(delegate() { Prepare(exe, console, env, fetchD3d12); });
            t.IsBackground = true;
            t.Start();
        }

        void Ui(Action a)
        {
            try { if (IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        /// The hero's bar: `done` of `total` (-1: busy without a count).
        void Stage(string stage, string detail, int done, int total)
        {
            Ui(delegate
            {
                if (!preparing) return;
                hero.Head = "Preparing …";
                hero.ProgressHead = stage;
                hero.ProgressText = detail;
                hero.Progress = done >= 0 && total > 0 ? Math.Min(1.0, (double)done / total) : double.NaN;
                hero.Busy(double.IsNaN(hero.Progress));
                cancel.Visible = true;
                hero.Invalidate();
            });
        }

        void CanSkip(bool on) { Ui(delegate { skip.Visible = on && preparing; cancel.Left = on ? Gl.P(196) : Gl.P(36); }); }

        // (Worker thread.) Shaders, pipelines, then the title.
        void Prepare(string exe, string console, Dictionary<string, string> env, bool fetchD3d12)
        {
            try
            {
                Directory.CreateDirectory(Store.LogDir);
                if (fetchD3d12)
                {
                    Stage("Loading Microsoft's Direct3D 12 runtime", "Windows 10 needs it: about 20 MB from nuget.org, once.", -1, 0);
                    int got = RunTool("get-d3d12", env, Path.Combine(Store.LogDir, "get-d3d12.log"), delegate(string line) { });
                    if (cancelled) { Ui(delegate { BackToLauncher("Cancelled.", Gl.Sub); }); return; }
                    if (got != 0 || D3d12Check.Missing(here)) { Ui(delegate { BackToLauncher("The Direct3D 12 runtime could not be loaded (see get-d3d12.log under Logs).", Gl.Bad); }); return; }
                }
                Dictionary<string, string> toolEnv = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
                // The tools cannot ask the card as a run does: NVIDIA and Intel cards run waves of 32 lanes, AMD cards the console's 64.
                if (!card.Amd) toolEnv["VICTORY_HOST_WAVE"] = "32";
                FileInfo layer = new FileInfo(Victory);
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, string> p in toolEnv)
                    if (Array.IndexOf(Settings.NotOfShaders, p.Key.ToUpperInvariant()) < 0 && !NotOfShadersToo(p.Key)) parts.Add(p.Key + "=" + p.Value);
                parts.Sort(StringComparer.Ordinal);
                string stamp = layer.Length + " " + layer.LastWriteTimeUtc.Ticks + " " + Path.GetDirectoryName(exe) + " " + string.Join(" ", parts.ToArray());
                string stampFile = Path.Combine(Store.Dir, "prepared.txt");
                string before = File.Exists(stampFile) ? File.ReadAllText(stampFile) : "";
                string prepLog = Path.Combine(Store.LogDir, "prepare.log");
                File.WriteAllText(prepLog, "");
                DateTime began = DateTime.Now;
                if (before != stamp)
                {
                    int total = 0;
                    int.TryParse(store.Get("shader_total", "0"), out total);
                    if (total == 0) total = 25758;
                    int last = 0;
                    Stage("Translating shaders", "Once per version and set of switches: a few minutes.", -1, 0);
                    int code = RunTool("shaders \"" + Path.GetDirectoryName(exe) + "\"", toolEnv, prepLog, delegate(string line)
                    {
                        Match m = Regex.Match(line, @"^(\d+) shaders in the cache");
                        if (!m.Success) return;
                        last = int.Parse(m.Groups[1].Value);
                        Stage("Translating shaders", string.Format(FoxhoundMonitor.Util.De, "{0:N0} of about {1:N0} shaders, {2:0} s. Once per version and set of switches.", last, total, (DateTime.Now - began).TotalSeconds), last, total);
                    });
                    if (cancelled) { Ui(delegate { BackToLauncher("Cancelled.", Gl.Sub); }); return; }
                    if (code != 0) { Ui(delegate { BackToLauncher("The shaders could not be translated (see prepare.log under System → Logs). Is the game folder right?", Gl.Bad); }); return; }
                    File.WriteAllText(stampFile, stamp);
                    if (last > 0) { int t = last; Ui(delegate { store.Set("shader_total", t.ToString()); store.Save(); }); }
                }
                began = DateTime.Now;
                Stage("Building pipelines", "The ones earlier starts needed. Seconds – longer after an update of GL0KK or the graphics driver.", -1, 0);
                int known = -1;
                CanSkip(true);
                int warmed = RunTool("warm", toolEnv, prepLog, delegate(string line)
                {
                    Match k = Regex.Match(line, @"^(\d+) pipelines known");
                    if (k.Success) known = int.Parse(k.Groups[1].Value);
                    Match m = Regex.Match(line, @"^(\d+) of (\d+), ");
                    if (!m.Success) return;
                    int done = int.Parse(m.Groups[1].Value), all = int.Parse(m.Groups[2].Value);
                    double spent = (DateTime.Now - began).TotalSeconds;
                    double left = done > 0 ? spent * (all - done) / done : 0;
                    string rest = left >= 90 ? string.Format(FoxhoundMonitor.Util.De, "about {0:0} minutes left", left / 60) : string.Format(FoxhoundMonitor.Util.De, "about {0:0} s left", left);
                    string slow = left >= 600 ? " The graphics driver is rebuilding them (after an update). “Skip” starts at once; they are then made in the game." : "";
                    Stage("Building pipelines", string.Format(FoxhoundMonitor.Util.De, "{0:N0} of {1:N0}, {2}.", done, all, rest) + slow, done, all);
                });
                CanSkip(false);
                if (cancelled) { Ui(delegate { BackToLauncher("Cancelled.", Gl.Sub); }); return; }
                // Pipelines made ahead (earlier starts' pipelines known, the step ran to its end): a frame waits at most
                // 100 ms for one being built for something it draws for the first time (VICTORY_PIPELINE_WAIT_MS; the
                // layer's own 500 ms otherwise, and passes over the screen have a budget of their own); past that the
                // frame's draws with it go without it. Measured 2026-12-05 on an RX 9070 XT + 7800X3D: a player shooting
                // with the driver's cache warm, two sessions of ten minutes, with 500 ms frames stood still for half a
                // second, often twice running; with 100 ms none waited longer for one (frames over 100 ms for any reason
                // 8.7 -> 6.9 per 1,000, the longest 618 -> 481 ms). With the driver's cache cold (a city walk, everything
                // built in the game) 100 ms left 718 pipelines still to make after 3 minutes (355 with 500 ms) and the
                // frames at 14 to 17 fps (the frames' waits seem to leave the pipeline workers the processor). So a first start,
                // a skipped or failed step: 500 ms. Set after the shaders' stamp (not in it); unless PIPELINE_WAIT_MS is
                // given in the further switches.
                if (warmed == 0 && known > 0 && Extra.Get(store, "PIPELINE_WAIT_MS") == null) env["VICTORY_PIPELINE_WAIT_MS"] = "100";
                // On AMD cards at most 512 host lists in the air before the submitting thread settles them
                // (VICTORY_LATE_WAIT_LISTS; the layer's own 256): the title sends about 250 lists a frame, and when new
                // things came into view and copying back fell behind, the 256th made the frame wait for the card, up to
                // half a second while the card was 40 % busy. Measured 2026-12-05 on an RX 9070 XT + 7800X3D, a player
                // shooting with PIPELINE_WAIT_MS=100: with 256 the settles for lists in the air took 1 to 3 ms a frame
                // (seconds of 20 to 52 ms a frame) and frames over 100 ms were 6.9 per 1,000; with 512 none (0.0 ms) and
                // 4.5 per 1,000, no dynamic descriptor slot refused. NVIDIA's capped heap keeps fewer dynamic slots for
                // the lists that hold them: 256 there. Unless LATE_WAIT_LISTS is given in the further switches.
                if (card.Amd && Extra.Get(store, "LATE_WAIT_LISTS") == null) env["VICTORY_LATE_WAIT_LISTS"] = "512";
                if (prepareOnly)
                {
                    Ui(delegate { Application.Exit(); });
                    return;
                }
                Stage("Game starting", known == 0
                    ? "First start on this PC: each scene builds its pipelines the first time (the first loading screen can stay up to two minutes). This is remembered. F1 in the game: settings."
                    : "The window appears in about half a minute. F1 in the game: settings, restart, quit.", -1, 0);
                Ui(delegate { Start(exe, console, env); });
            }
            catch (Exception e)
            {
                string text = e.Message;
                Ui(delegate { BackToLauncher("Preparing failed: " + text, Gl.Bad); });
            }
        }

        /// GL0KK's own switches that change no shader's translation (left out of the stamp as foxhound's launcher leaves
        /// out its own: a new one then costs no pass over the shaders).
        static bool NotOfShadersToo(string key)
        {
            foreach (string k in new string[] { "VICTORY_FG_LESS_CPU", "VICTORY_INDIRECT_BATCH", "VICTORY_INDIRECT_WINDOW", "VICTORY_INDIRECT_REST", "VICTORY_PORT_CONSTANTS", "VICTORY_KEY_PROMPTS" })
                if (string.Equals(key, k, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// Too little RAM left for the game (free now minus what it takes, under 3 GB): the programs to close, asked at each
        /// start ("Don't ask again" ends it; the start page's RAM tile opens it any time). False: cancelled.
        bool FreeUpRam()
        {
            if (store.Get("gl0kk_ram_ask", "1") == "0") return true;
            double free = Ram.FreeGb(), need = Ram.GameNeedGb(Settings.SeriesS(store));
            if (double.IsNaN(free) || free - need >= Ram.Enough) return true;
            List<BigProgram> big = Ram.Big(300);
            if (big.Count == 0) return true;
            using (RamDialog d = new RamDialog(big, free, need, false))
            {
                DialogResult r = d.ShowDialog(this);
                if (!d.AskAgain) { store.Set("gl0kk_ram_ask", "0"); store.Save(); }
                if (r == DialogResult.Cancel) return false;
                if (r == DialogResult.OK && d.Chosen.Count > 0)
                {
                    Cursor = Cursors.WaitCursor;
                    List<string> open = Ram.Close(d.Chosen);
                    Cursor = Cursors.Default;
                    double now = Ram.FreeGb();
                    Say("RAM free: " + FoxhoundMonitor.Util.F(now, 1) + " GB (before " + FoxhoundMonitor.Util.F(free, 1) + ")" + (open.Count > 0 ? " · still open: " + string.Join(", ", open.ToArray()) : ""), open.Count > 0 ? Gl.Warn : Gl.Good);
                }
            }
            return true;
        }

        static ProcessStartInfo Info(string exe, string arguments, string folder, Dictionary<string, string> env)
        {
            ProcessStartInfo i = new ProcessStartInfo(exe, arguments);
            i.UseShellExecute = false; i.CreateNoWindow = true;
            i.RedirectStandardOutput = true; i.RedirectStandardError = true;
            i.StandardOutputEncoding = Encoding.UTF8; i.StandardErrorEncoding = Encoding.UTF8;
            i.WorkingDirectory = folder;
            // Switches left over in this session do not reach the run.
            List<string> old = new List<string>();
            foreach (System.Collections.DictionaryEntry e in i.EnvironmentVariables)
                if (e.Key.ToString().StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase) || e.Key.ToString().StartsWith("GL0KK_", StringComparison.OrdinalIgnoreCase)) old.Add(e.Key.ToString());
            foreach (string k in old) i.EnvironmentVariables.Remove(k);
            foreach (KeyValuePair<string, string> p in env) i.EnvironmentVariables[p.Key] = p.Value;
            return i;
        }

        int RunTool(string arguments, Dictionary<string, string> env, string logFile, Action<string> line)
        {
            object gate = new object();
            using (StreamWriter w = new StreamWriter(logFile, true, new UTF8Encoding(false)))
            using (Process p = new Process())
            {
                w.AutoFlush = true;
                p.StartInfo = Info(Victory, arguments, here, env);
                DataReceivedEventHandler on = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (gate) { w.WriteLine(e.Data); }
                    line(e.Data);
                };
                p.OutputDataReceived += on;
                p.ErrorDataReceived += on;
                lock (gate) { w.WriteLine("> victory.exe " + arguments); }
                p.Start();
                tool = p;
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                p.WaitForExit();
                tool = null;
                return p.ExitCode;
            }
        }

        static void EndProcess(Process p)
        {
            if (p == null) return;
            try
            {
                if (p.HasExited) return;
                p.Kill();
                p.WaitForExit(5000);
            }
            catch (Exception) { }
        }

        void Start(string exe, string console, Dictionary<string, string> env)
        {
            if (cancelled) { BackToLauncher("Cancelled.", Gl.Sub); return; }
            try
            {
                // The last 8 logs are kept.
                string[] old = Directory.GetFiles(Store.LogDir, "foxhound-*.log");
                Array.Sort(old, StringComparer.Ordinal);
                for (int n = 0; n < old.Length - 7; n++) { try { File.Delete(old[n]); } catch (IOException) { } }
                try { File.Delete(Path.Combine(Settings.CaptureDir, "go")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                logPath = Path.Combine(Store.LogDir, "foxhound-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                log = new StreamWriter(logPath, false, new UTF8Encoding(false));
                log.AutoFlush = true;
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, string> p in env) if (p.Key != "VICTORY_GAME_DIR") parts.Add(p.Key + "=" + p.Value);
                parts.Sort(StringComparer.Ordinal);
                log.WriteLine("# launcher GL0KK " + Program.Version + "; card: " + card.Name + string.Format(" {0:0.#} GB", card.Gb) + "; console=" + console + "; display=" + store.Get("display", "fullscreen") + "; switches: " + string.Join(" ", parts.ToArray()));
                Process p2 = new Process();
                p2.StartInfo = Info(Victory, "run \"" + exe + "\" --console " + console + " --execute", here, env);
                StreamWriter w = log;
                DataReceivedEventHandler on = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    if (e.Data.StartsWith("victory-key ", StringComparison.Ordinal))
                    {
                        string key = e.Data.Substring(12).Trim();
                        Ui(delegate { GameKey(key); });
                    }
                    lock (w) { try { w.WriteLine(e.Data); } catch (ObjectDisposedException) { } }
                };
                p2.OutputDataReceived += on;
                p2.ErrorDataReceived += on;
                p2.Start();
                p2.BeginOutputReadLine(); p2.BeginErrorReadLine();
                game = p2;
                StartDiscordStatus(true);
                SetPriority();
                window = IntPtr.Zero;
                watch.Start();
                RefreshHome();
            }
            catch (Exception e)
            {
                BackToLauncher("The game could not be started: " + e.Message, Gl.Bad);
            }
        }

        /// GL0KK 1.4: the engine started with the player's settings (Engine.cs). As 1.3 did with Classic, the shaders and
        /// pipelines are made before the game shows (the owner, 6 December 2026): the engine makes them with its window
        /// hidden and says their count (ui_fix.py in its build), the launcher shows it in its bar, then the window; at
        /// the first start it says first what the first load of the game world brings (FirstStartDialog).
        void PlayEngine(string engineDir)
        {
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe))
            {
                PickGame();
                exe = store.Get("game_exe", "");
                if (exe.Length == 0 || !File.Exists(exe)) return;
            }
            List<string> lacking = GameFiles.Missing(exe, true);
            if (lacking.Count > 0)
            {
                Say("Game files missing: " + string.Join(", ", lacking.ToArray()) + ".", Gl.Bad);
                if (MessageBox.Show(this, GameFiles.Text(lacking) + "\n\nPick the game's folder again?", "GL0KK", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    PickGame();
                    RefreshAll();
                }
                return;
            }
            string memory = MemoryCheck.Warning();
            if (memory != null && MessageBox.Show(this, memory, "GL0KK", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!FreeUpRam()) return;
            if (!OfferDlss()) return;
            // NVIDIA: the driver's shader heap for the engine, asked for once while it is at the driver's 512 MB.
            if (card.Nvidia && store.Get("nv_heap_asked", "0") != "1")
            {
                string engineExe = Path.Combine(engineDir, Engine.ExeName);
                bool? set = Engine.NvHeapSet(engineExe);
                if (set == false)
                {
                    store.Set("nv_heap_asked", "1");
                    store.Save();
                    int mb = card.Gb > 0 && card.Gb < 11 ? 1024 : 2048;
                    if (MessageBox.Show(this, "NVIDIA's driver keeps the game's compiled shaders in 512 MB by default. This game needs more: with 512 MB it can end right after the loading screen.\n\nGL0KK can set " + mb + " MB for its engine in NVIDIA's driver settings (once; Windows asks for administrator rights).\n\nSet it now?", "GL0KK", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        if (Engine.SetNvHeap(engineExe, mb)) Say("NVIDIA shader memory set to " + mb + " MB.", Gl.Good);
                        else Say("NVIDIA shader memory not set (declined or failed).", Gl.Warn);
                    }
                }
            }
            try
            {
                string copied = Engine.CopySaves(store);
                if (copied != null) Say(copied, Gl.Good);
            }
            catch (Exception e)
            {
                Say("Your saves could not be copied for the new engine: " + e.Message, Gl.Bad);
                return;
            }
            // GL0KK 1.4.6: a backup before the game starts as well, when the save changed since its newest backup (the
            // first start with this version, say; after that the one made when the last session ended has it).
            playedProfile = store.Get("profile", "1");
            string keptBefore = AutoBackup ? Backups.Keep(store) : null;
            if (keptBefore != null && keptBefore.StartsWith(Backups.Failed, StringComparison.Ordinal)) Say(keptBefore, Gl.Warn);
            Dictionary<string, string> env = Engine.Environment_(store, card, exe, engineDir);
            string iniUsed;
            engineKeysFromPage = env.TryGetValue("GL0KK_CONTROLS_INI", out iniUsed) && iniUsed == Engine.ControlsIni(store);
            // (the choice beside PLAY or a line of the further switches; the names the engine takes for them)
            string promptsUsed;
            enginePlayStation = env.TryGetValue("GL0KK_PROMPTS", out promptsUsed)
                && Array.IndexOf(new string[] { "playstation", "ps", "dualsense" }, promptsUsed.Trim().ToLowerInvariant()) >= 0;
            string quality = TitleSettings.Apply(store, env);
            if (quality != null) Say(quality, Gl.Warn);
            // GL0KK 1.4.6: Ray tracing Reduced into the engine's settings.ini (Quality page; Off is a switch in env).
            string rtLine = TitleSettings.ApplyRt(store, env);
            if (rtLine != null) Say(rtLine, Gl.Warn);
            string console = Settings.SeriesS(store) ? "series-s" : "series-x";
            bool first = !Engine.CacheReady(here, card);
            // GL0KK 1.4.6: a cache filled by another engine (GL0KK's update brought a new one) is made again, once.
            engineStale = !first && Engine.CacheStale(here, card);
            cancelled = false;
            preparing = true;
            Go("start");
            Stage("Starting the game", first
                ? "First start with the new engine: the shaders and pipelines are prepared here once (on a fast PC about 5 minutes). Later starts take seconds."
                : engineStale
                ? "New engine: the shaders and pipelines are prepared again, once (on a fast PC about 5 minutes). Later starts take seconds."
                : "The shaders and pipelines are loaded from the cache; the game opens when they are ready.", -1, 0);
            CanSkip(false);
            RefreshHome();
            StartEngine(exe, console, env, engineDir);
        }

        void StartEngine(string exe, string console, Dictionary<string, string> env, string engineDir)
        {
            if (cancelled) { BackToLauncher("Cancelled.", Gl.Sub); return; }
            try
            {
                Directory.CreateDirectory(Store.LogDir);
                // The last 8 logs are kept.
                string[] old = Directory.GetFiles(Store.LogDir, "gl0kk-*.log");
                Array.Sort(old, StringComparer.Ordinal);
                for (int n = 0; n < old.Length - 7; n++) { try { File.Delete(old[n]); } catch (IOException) { } }
                logPath = Path.Combine(Store.LogDir, "gl0kk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                log = new StreamWriter(logPath, false, new UTF8Encoding(false));
                log.AutoFlush = true;
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, string> p in env) if (p.Key != "GL0KK_GAME_DIR") parts.Add(p.Key + "=" + p.Value);
                parts.Sort(StringComparer.Ordinal);
                log.WriteLine("# launcher GL0KK " + Program.Version + " (engine " + Path.GetFileName(engineDir) + "); card: " + card.Name + string.Format(" {0:0.#} GB", card.Gb) + "; console=" + console + "; switches: " + string.Join(" ", parts.ToArray()));
                Process p2 = new Process();
                p2.StartInfo = Info(Path.Combine(engineDir, Engine.ExeName), "run \"" + exe + "\" --console " + console + " --execute", engineDir, env);
                StreamWriter w = log;
                DataReceivedEventHandler on = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    string line = e.Data;
                    // The engine's lines for GL0KK (ui_fix.py in its build): its hidden window, the count of the pipelines
                    // being made, ready, F1. The counts (a few a second) do not go into the log.
                    if (line.StartsWith("gl0kk-", StringComparison.Ordinal))
                    {
                        EngineLine(line);
                        if (line.StartsWith("gl0kk-progress", StringComparison.Ordinal)) return;
                    }
                    else if (line.IndexOf("pipelines: ", StringComparison.Ordinal) >= 0) EngineNote(line);
                    lock (w) { try { w.WriteLine(line); } catch (ObjectDisposedException) { } }
                };
                p2.OutputDataReceived += on;
                p2.ErrorDataReceived += on;
                engineWindow = IntPtr.Zero;
                engineReady = engineShown = engineListedWorld = batchOn = false;
                engineCache = env["GL0KK_CACHE_DIR"];
                engineDirUsed = engineDir;
                engineStarted = DateTime.Now;
                string fg;
                engineShownPerFrame = env.TryGetValue("GL0KK_FRAME_GENERATION", out fg) && fg.EndsWith("x") ? Math.Max(1, (int)char.GetNumericValue(fg[0])) : 1;
                p2.Start();
                p2.BeginOutputReadLine(); p2.BeginErrorReadLine();
                game = p2;
                engineGame = true;
                StartDiscordStatus(true);
                SetPriority();
                window = IntPtr.Zero;
                watch.Start();
                RefreshHome();
            }
            catch (Exception e)
            {
                BackToLauncher("The game could not be started: " + e.Message, Gl.Bad);
            }
        }

        /// (Reader thread.) A line of the engine's for GL0KK (ui_fix.py in the engine's build): "gl0kk-window <handle>"
        /// (its hidden window), "gl0kk-activated" (that window was made the active one: the launcher takes the keyboard
        /// back), "gl0kk-progress <made> <of> <1: from the cache>" and "gl0kk-progress-done" (a batch of pipelines),
        /// "gl0kk-ready <made>" (the title gets its input), "gl0kk-key F1".
        void EngineLine(string line)
        {
            string[] p = line.Split(' ');
            if (p[0] == "gl0kk-progress" && p.Length >= 3)
            {
                int made, of;
                if (!int.TryParse(p[1], out made) || !int.TryParse(p[2], out of)) return;
                bool fromCache = p.Length > 3 && p[3] == "1";
                Ui(delegate { EngineProgress(made, of, fromCache); });
            }
            else if (p[0] == "gl0kk-progress-done") Ui(delegate { EngineBatchDone(); });
            else if (p[0] == "gl0kk-window" && p.Length > 1)
            {
                long h;
                if (long.TryParse(p[1], out h)) { IntPtr hw = new IntPtr(h); Ui(delegate { engineWindow = hw; }); }
            }
            else if (p[0] == "gl0kk-activated")
                Ui(delegate { if (game != null && !engineShown && Visible && WindowState != FormWindowState.Minimized) Win.SetForegroundWindow(Handle); });
            else if (p[0] == "gl0kk-ready") Ui(delegate { EngineReady(); });
            else if (p[0] == "gl0kk-key" && p.Length > 1) { string key = p[1]; Ui(delegate { GameKey(key); }); }
        }

        /// (Reader thread.) The engine's lines on its pipelines: how many its list names at the start (a list that names
        /// the game world's: no first-start question), and the title's render phases built (the world loaded once).
        void EngineNote(string line)
        {
            string plain = Regex.Replace(line, @"\x1b\[[0-9;]*m", "");
            if (plain.IndexOf("render phases are built", StringComparison.Ordinal) >= 0) { Ui(delegate { WorldLoaded(); }); return; }
            if (plain.IndexOf("in earlier runs are queued", StringComparison.Ordinal) < 0) return;
            Match m = Regex.Match(plain, @"\blisted=(\d+)");
            int listed;
            if (m.Success && int.TryParse(m.Groups[1].Value, out listed) && listed >= Engine.WorldListed)
                Ui(delegate { engineListedWorld = true; WorldLoaded(); });
        }

        /// A count of the engine's pipelines being made: the launcher's bar while the game's window is hidden, GL0KK's
        /// panel over the game after.
        void EngineProgress(int made, int of, bool fromCache)
        {
            if (game == null || !engineGame) return;
            if (!engineShown)
            {
                string detail;
                // GL0KK 1.4.2: a list from the cache whose pipelines the graphics driver must make again (after an update of
                // GL0KK's engine or of the driver) takes minutes, not seconds: after 20 s the words of a first start.
                // GL0KK 1.4.6: at once when the cache is known to be another engine's (engineStale).
                bool slow = fromCache && (engineStale || (DateTime.Now - engineStarted).TotalSeconds > 20);
                if (fromCache && !slow) detail = string.Format(FoxhoundMonitor.Util.De, "{0:N0} of {1:N0} from the cache – a few seconds.", made, of);
                // (no time left is said: the count comes in bursts – measured 6 December 2026 at a first start, 50,000
                // of 60,621 in 6 s from the graphics driver's own cache, then 2 to 20 a second for a minute and a half,
                // then the rest in 15 s; an estimate said 53 minutes a minute before the end)
                else detail = string.Format(FoxhoundMonitor.Util.De, "{0:N0} of {1:N0} – a few minutes, once on this PC (again after an update of GL0KK or of the graphics driver); later starts take seconds.", made, of);
                Stage(fromCache && !slow ? "Loading shaders and pipelines" : "Preparing shaders and pipelines", detail, made, of);
                CanSkip(true);
                return;
            }
            if (!batchOn)
            {
                batchOn = true;
                batchFrom = DateTime.Now;
                // (a batch after the hold, while the world was never loaded with this cache: its first load)
                batchFirstWorld = engineReady && !engineListedWorld && !Engine.WorldKnown(store, engineCache);
            }
            batchMade = made;
            batchOf = of;
            batchCache = fromCache;
            if (pipes != null && pipes.Visible) ShowPipes();
        }

        void EngineBatchDone()
        {
            batchOn = false;
            if (pipes != null && pipes.Visible) pipes.Hide();
        }

        /// The engine's pipelines are made ("gl0kk-ready"): the game's window shown, at the first start (the game world
        /// not loaded yet with this cache) after the question what its first load brings.
        void EngineReady()
        {
            if (game == null || !engineGame || engineReady) return;
            engineReady = true;
            // GL0KK 1.4.6: the cache is this engine's now (its stamp; Engine.CacheStale)
            Engine.StampCache(engineCache, engineDirUsed);
            engineStale = false;
            if (engineShown) return;
            if (!engineListedWorld && !Engine.WorldKnown(store, engineCache))
            {
                Stage("Ready", "The shaders and pipelines are prepared.", 1, 1);
                CanSkip(false);
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                DialogResult answer;
                using (FirstStartDialog d = new FirstStartDialog()) answer = d.ShowDialog(this);
                if (game == null || !engineGame || engineShown) return;   // ended or shown meanwhile
                if (answer != DialogResult.OK)
                {
                    cancelled = true;
                    EndGame();
                    return;
                }
            }
            ShowEngine();
        }

        /// The engine's hidden window shown: the engine shows it when asked (WM_APP+0x4E, ui_fix.py) and may take the
        /// front; Watch then takes it as the game's window.
        void ShowEngine()
        {
            if (game == null || !engineGame || engineShown) return;
            engineShown = true;
            CanSkip(false);
            Stage("Game starting", "The game opens now. F1 in the game: GL0KK's menu.", -1, 0);
            try { Win.AllowSetForegroundWindow(game.Id); }
            catch (Exception) { }
            if (engineWindow != IntPtr.Zero) Win.PostMessage(engineWindow, 0x8000 + 0x4E, IntPtr.Zero, IntPtr.Zero);
        }

        /// The game world was loaded with this engine's cache (or its list names the world's pipelines): from now on a
        /// start makes all of them before the game opens.
        void WorldLoaded()
        {
            if (!engineGame || engineCache.Length == 0) return;
            batchFirstWorld = false;
            if (Engine.WorldKnown(store, engineCache)) return;
            Engine.NoteWorld(store, engineCache);
            if (!Program.Snapshot) store.Save();
        }

        /// GL0KK's panel over the game with the batch's count.
        void ShowPipes()
        {
            if (Program.Snapshot || window == IntPtr.Zero) return;
            if (pipes == null) pipes = new InGamePanel();
            pipes.Set(batchMade, batchOf, batchCache, batchFirstWorld, Screen.FromHandle(window).Bounds);
        }

        /// (Each tick of the watch.) The panel shows while a batch runs for 0.8 s or longer and the game is in front.
        void KeepPipes()
        {
            bool front = window != IntPtr.Zero && Win.GetForegroundWindow() == window;
            if (batchOn && front && (DateTime.Now - batchFrom).TotalSeconds >= 0.8)
            {
                if (pipes == null || !pipes.Visible) ShowPipes();
            }
            else if (pipes != null && pipes.Visible) pipes.Hide();
        }

        /// GL0KK 1.4.6 (the owner, 7 December 2026): while the game runs, Discord shows "Playing GL0KK Port", the frame
        /// rate, the time played and a button to GL0KK's Discord (DiscordStatus.cs; System page, "Discord status"). The
        /// frame rate: the start page's estimate first, then what GL0KK measures (DiscordFps, Live.cs). `fresh`: the game
        /// has just started (the time counts from now); else the switch went on while it runs.
        void StartDiscordStatus(bool fresh)
        {
            if (fresh) { discordSince = DateTime.UtcNow; discordFpsFrom = DateTime.MaxValue; }
            if (Program.Snapshot || !DiscordStatus.Usable || !DiscordStatus.On(store)) return;
            string first = "";
            try
            {
                Estimate e = Estimate.For(store, card, engineGame);
                if (e.Known) first = DiscordStatus.FpsLine(e.Screen, e.Mult, true);
            }
            catch (Exception) { }
            DiscordStatus.Start("GL0KK " + Program.Version, discordSince, first);
            discordShown = true;
        }

        /// The game ended (or the switch went off): Discord takes the activity away; the game's log says how it went.
        void StopDiscordStatus()
        {
            if (!discordShown) return;
            discordShown = false;
            string last = DiscordStatus.Last;
            DiscordStatus.Stop();
            if (log != null) lock (log) { try { log.WriteLine("# discord status: " + last); } catch (Exception) { } }
        }

        DateTime discordSince;
        /// When the game's window showed (the frame rate for Discord counts from then: not the engine's hidden preparation).
        DateTime discordFpsFrom = DateTime.MaxValue;
        bool discordShown;

        /// Back to the window: the bar goes, the text says what happened.
        void BackToLauncher(string text, Color color)
        {
            watch.Stop();
            StopDiscordStatus();
            engineGame = false;
            preparing = false;
            hero.Progress = -1;
            hero.Busy(false);
            skip.Visible = false;
            cancel.Visible = false;
            if (menu != null) { menu.Close(); menu = null; }
            if (game != null) { try { game.Dispose(); } catch (Exception) { } game = null; }
            if (log != null) { lock (log) { log.Dispose(); } log = null; }
            window = IntPtr.Zero;
            engineWindow = IntPtr.Zero;
            engineReady = engineShown = engineListedWorld = batchOn = false;
            if (pipes != null) { pipes.Close(); pipes = null; }
            Say(text, color);
            RefreshAll();
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        /// What ended the game, in words a player understands (the owner, 6 December 2026: "The game ended with code
        /// -2005270523" said nothing), from its exit code.
        static string EndText(int code)
        {
            uint c = unchecked((uint)code);
            string hex = "0x" + c.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
            if (c == 0x887A0005 || c == 0x887A0006 || c == 0x887A0007)
                return "The graphics card stopped responding and Windows reset its driver (" + hex + "). Just start again: what was prepared is kept.";
            if (c == 0xC0000017) return "The game ran out of memory (" + hex + "). Close other programs, then start again.";
            if (c == 0xC0000005 || c == 0xC0000409 || c == 0xC00000FD || c == 0xC0000374 || c == 0xC000001D)
                return "The game crashed (" + hex + "). Just start again.";
            return "The game ended with an error (" + hex + ").";
        }

        /// GL0KK 1.4.6: the save the engine was started with (its profile), for its backup when the session ends.
        string playedProfile;

        /// GL0KK 1.4.6: the settings Backups needs for the save the game was started with: the player may pick another
        /// save on the Saves page while the game runs (that one is for the next start).
        Store PlayedSave()
        {
            Store s = new Store();
            s.Set("profile", playedProfile ?? store.Get("profile", "1"));
            s.Set("save_backup_dir", store.Get("save_backup_dir", ""));
            return s;
        }

        /// GL0KK 1.4.6: whether the engine's last error is its ultrawide picture refused (the checks of its hooks.rs
        /// ultrawide_output and of run.rs before it).
        static bool UltrawideRefused(string err)
        {
            foreach (string s in new string[] { "native ultrawide output", "unexpected SDR mode", "unexpected temporal scale", "unexpected UI pool",
                "unexpected settings copy", "unexpected settings padding", "virtual HUD", "HUD dimensions" })
                if (err.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // The last "Error: ..." line the game wrote; "" if none.
        string LastError()
        {
            try
            {
                if (game != null) game.WaitForExit();
                string found = "";
                using (FileStream f = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(f))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                        if (line.StartsWith("Error: ", StringComparison.Ordinal)) found = line.Substring(7);
                }
                return found.Length > 0 ? " " + found : "";
            }
            catch (Exception) { return ""; }
        }

        // ---- while the title runs (every 40 ms) ----

        void Watch()
        {
            if (game == null) return;
            if (game.HasExited)
            {
                int code = 0;
                try { code = game.ExitCode; } catch (InvalidOperationException) { }
                if (engineGame && log != null)
                    lock (log) { try { log.WriteLine("# exit " + code); } catch (Exception) { } }
                // GL0KK 1.4.6: the save backed up after a session in which the game was shown (only when it changed;
                // Backups.cs); a line for the status only when that failed.
                string kept = engineGame && window != IntPtr.Zero && AutoBackup ? Backups.Keep(PlayedSave()) : null;
                if (kept != null && log != null)
                    lock (log) { try { log.WriteLine("# backup: " + kept); } catch (Exception) { } }
                if (quitting) { StopDiscordStatus(); Application.Exit(); return; }
                if (cancelled) { BackToLauncher("Cancelled.", Gl.Sub); return; }
                if (window == IntPtr.Zero)
                {
                    string err = LastError();
                    // GL0KK 1.4.6: the engine's native ultrawide picture refuses a copy of the game it does not know (its
                    // hooks.rs ultrawide_output checks the title's build and code first): back to 1440p, so that the next
                    // PLAY starts.
                    if (engineGame && Setup.Ultrawide(store.Get("resolution", "1440")) && UltrawideRefused(err))
                    {
                        store.Set("resolution", "1440");
                        Saved();
                        BackToLauncher("This copy of the game has no ultrawide picture (the engine knows it for one version of the game only):" +
                            err.TrimEnd('.') + ". Resolution is 1440p again: press PLAY.", Gl.Warn);
                    }
                    else BackToLauncher("The game ended before its window came (code " + code + ")." + err + " More at the end of the newest log (System → Logs).", Gl.Bad);
                }
                else BackToLauncher(code == 0 ? "The game was closed. Its report and FPS show up in a moment under “Recent sessions”." : EndText(code) + LastError() + " Log: " + Path.GetFileName(logPath), code == 0 ? Gl.Good : Gl.Bad);
                if (kept != null && kept.StartsWith(Backups.Failed, StringComparison.Ordinal)) Say(kept, Gl.Warn);
                return;
            }
            if (window == IntPtr.Zero)
            {
                game.Refresh();
                IntPtr h = game.MainWindowHandle;
                if (h == IntPtr.Zero) return;
                window = h;
                discordFpsFrom = DateTime.Now;
                engineShown = true;
                preparing = false;
                hero.Progress = -1;
                hero.Busy(false);
                skip.Visible = false;
                cancel.Visible = false;
                Say("Have fun! F1 in the game: settings, restart, quit. Ctrl+Alt+M: marker.", Gl.Good);
                RefreshHome();
                WindowState = FormWindowState.Minimized;
            }
            if (engineGame) KeepPipes();
        }

        void ToGame()
        {
            if (window == IntPtr.Zero) return;
            if (Win.IsIconic(window)) Win.ShowWindow(window, 9);
            Win.SetForegroundWindow(window);
        }

        // A key the game's window was given (its line "victory-key F1" on standard output; the engine's "gl0kk-key F1").
        // None while the window is not shown yet (the engine's, hidden while its pipelines are made).
        void GameKey(string key)
        {
            if (game == null || window == IntPtr.Zero) return;
            if (key == "F1")
            {
                if (menu != null && menu.Visible) CloseMenu();
                else OpenMenu();
            }
            else if (key == "F2" && Settings.Diag(store))
            {
                try
                {
                    Directory.CreateDirectory(Settings.CaptureDir);
                    File.WriteAllText(Path.Combine(Settings.CaptureDir, "go"), "go");
                    File.AppendAllText(Path.Combine(Settings.CaptureDir, "notes.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " F2, log " + Path.GetFileName(logPath) + "\r\n");
                }
                catch (IOException) { }
            }
        }

        void SetPriority()
        {
            if (game == null) return;
            try
            {
                string p = store.Get("priority", "normal");
                game.PriorityClass = p == "high" ? ProcessPriorityClass.High : p == "above" ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal;
            }
            catch (Exception) { }
        }

        /// The engine's keys for the controller's buttons the game shows (its defaults: the engine's mouse.rs CONTROLS,
        /// and Enter and Backspace as A and B), in the order of KeyNames.Functions, two per function, for the menu.
        static readonly int[] EngineKeys = {
            0x1B, 0, 0x56, 0, 0x10, 0x0D, 0x52, 0x08, 0x20, 0, 0x46, 0,          // Menu, View, A, B, X, Y
            0x26, 0, 0x28, 0, 0x25, 0, 0x27, 0,                                  // the D-pad
            0x09, 0, 0x51, 0, 0x11, 0, 0x43, 0x04, 0x02, 0x5A, 0x01, 0x58,       // LB, RB, LS, RS, LT, RT
            0x57, 0, 0x53, 0, 0x41, 0, 0x44, 0, 0, 0, 0, 0, 0, 0, 0, 0 };       // moving; the camera: the mouse

        void OpenMenu()
        {
            if (menu == null)
            {
                menu = new GameMenu();
                menu.Back += CloseMenu;
                menu.Restart += delegate { RestartGame(); };
                menu.Quit += delegate { quitting = false; EndGame(); };
                menu.Launcher += delegate
                {
                    menu.Hide();
                    if (!Visible) Show();
                    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                    Go("grafik");
                    Activate();
                };
                menu.OverlayChanged += delegate(bool on)
                {
                    overlayOn = on;
                    overlaySwitch.On = on;
                    if (!on && overlay != null) overlay.Hide();
                    SaveMonitorIni();
                };
                menu.SensitivityChanged += delegate(double v)
                {
                    controlSet.Sensitivity = v;
                    SaveControls();
                    if (sensSlider != null) sensSlider.Set(v, false);
                };
                menu.PriorityChanged += delegate(int i)
                {
                    store.Set("priority", new string[] { "normal", "above", "high" }[i]);
                    Saved();
                    SetPriority();
                };
            }
            controlSet = ControlSet.Load();
            menu.SetKeys(engineGame && !engineKeysFromPage ? EngineKeys : controlSet.Keys);
            menu.EngineMode(engineGame);
            menu.PlayStation(engineGame && enginePlayStation);
            menu.Fill(overlayOn, Array.IndexOf(new string[] { "normal", "above", "high" }, store.Get("priority", "normal")), controlSet.Sensitivity);
            if (session != null && session.Samples.Count > 0)
            {
                FoxhoundMonitor.Sample s = session.Samples[session.Samples.Count - 1];
                menu.ShowLive(s.Fps, s.MsFrame, s.Limit, (DateTime.Now - session.Start).TotalSeconds, s.Shown);
            }
            Rectangle m = window != IntPtr.Zero ? Screen.FromHandle(window).Bounds : Screen.PrimaryScreen.Bounds;
            menu.Location = new Point(m.Left + (m.Width - menu.Width) / 2, m.Top + (m.Height - menu.Height) / 2);
            menu.Show();
            menu.Activate();
        }

        void CloseMenu()
        {
            if (menu != null) menu.Hide();
            if (window != IntPtr.Zero) Win.SetForegroundWindow(window);
        }

        // Asks the window to close, then ends the process (the title has no way out of its own). The engine is closed as
        // its window's close button does (also while the window is hidden): the title suspends, the engine keeps the
        // pipelines it made for the next start and ends itself, in a few seconds.
        void EndGame()
        {
            if (menu != null) menu.Hide();
            if (pipes != null && pipes.Visible) pipes.Hide();
            Process p = game;
            if (p == null) return;
            try
            {
                if (p.HasExited) return;
                IntPtr h = window != IntPtr.Zero ? window : engineWindow;
                if (engineGame && h != IntPtr.Zero)
                {
                    Win.PostMessage(h, 0x0112, new IntPtr(0xF060), IntPtr.Zero);   // WM_SYSCOMMAND, SC_CLOSE
                    if (!p.WaitForExit(15000)) EndProcess(p);
                }
                else { p.CloseMainWindow(); if (!p.WaitForExit(2500)) EndProcess(p); }
                p.WaitForExit(5000);
            }
            catch (Exception) { }
        }

        void RestartGame()
        {
            EndGame();
            BackToLauncher("", Gl.Sub);
            Play();
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            SaveExtraBox();
            if (!Program.Snapshot) store.Save();
            if ((game != null || preparing) && !quitting && e.CloseReason == CloseReason.UserClosing)
            {
                // The game runs on: F1 in it still opens the settings; the window comes back when it ends.
                e.Cancel = true;
                Hide();
                return;
            }
            StopLive();
        }
    }
}
