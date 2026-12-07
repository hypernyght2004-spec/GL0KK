// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// The pages' contents, and how they show the settings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Foxhound;

namespace GL0KK
{
    partial class MainWindow
    {
        // start
        Hero hero;
        GlButton play, stop, restart, skip, cancel, tune;
        StatTile tUp, tFps, tRam;
        SessionList sessions;
        readonly Dictionary<string, PresetButton> presetButtons = new Dictionary<string, PresetButton>();
        // design B's cards
        PerfCard perf;
        Plate pcCard, presetCard, sessionCard, newsCard;
        KeyValues pcRows;
        SessionBars bars;
        NewsBody newsBody;
        LinkButton newsLink, discordLink, logsLink, helpLink;
        Panel foot;
        bool engineGame;   // the running game is the engine (its log gets "# exit <code>" at the end)
        // live
        StatTile lFps, lTime, lStutter, lLimit, lCpu, lGpu, lVram, lRam;
        FpsGraph graph;
        MessageList messages;
        Words why, gfx, liveState;
        Switch overlaySwitch;
        Choice cornerChoice;
        // grafik
        Seg fpsSeg, waterSeg, treeSeg, hdrSeg, hudSeg;
        Choice resChoice, upChoice, fgChoice, displayChoice, ambientChoice, texChoice, vramChoice;
        string[] upValues, fgValues;
        // saves
        readonly SaveTile[] saveTiles = new SaveTile[5];
        Words savesNote, backupNote;
        GlButton backupNow, backupRestore, backupFolder;
        // system
        Seg prioSeg, logSeg, buildSeg;
        Switch keepSwitch, portSwitch, lessCpuSwitch, watchSwitch, discordSwitch;
        Choice roomChoice;
        TextBox extraBox;
        Words gameState, ffxState, cacheState, slState;

        // ---------- Start ----------

        // Design B (6 December 2026): the play card and the expected performance side by side, four cards below them
        // (the PC, the presets, the last sessions, what is new), a line at the bottom; laid out again on every resize.
        void BuildStart()
        {
            Panel page = NewPage("start");
            page.AutoScroll = true;
            hero = new Hero();
            page.Controls.Add(hero);
            play = new GlButton("PLAY", Gl.GPlay, Look.Primary);
            play.Big = true;
            play.Radius = 14;
            play.Bounds = Gl.R(40, 164, 236, 60);
            play.Click += delegate { if (game != null) ToGame(); else Play(); };
            hero.Controls.Add(play);
            hero.Glowing = play;
            tune = new GlButton("Graphics", Gl.GSettings, Look.Secondary);
            tune.Bounds = Gl.R(290, 170, 150, 48);
            tune.Click += delegate { Go("grafik"); };
            hero.Controls.Add(tune);
            stop = new GlButton("Quit game", Gl.GStop, Look.Danger);
            stop.Bounds = Gl.R(290, 170, 170, 48);
            stop.Visible = false;
            stop.Click += delegate { quitting = false; EndGame(); };
            hero.Controls.Add(stop);
            restart = new GlButton("Restart", Gl.GRefresh, Look.Secondary);
            restart.Bounds = Gl.R(472, 170, 150, 48);
            restart.Visible = false;
            restart.Click += delegate { RestartGame(); };
            tips.SetToolTip(restart, "Quits the game and starts it again with the current settings.");
            hero.Controls.Add(restart);
            skip = new GlButton("Skip", "", Look.Secondary);
            skip.Bounds = Gl.R(40, 262, 150, 38);
            skip.Visible = false;
            // (the engine: its window shown now, the rest of its pipelines made with GL0KK's panel over the game)
            skip.Click += delegate { if (engineGame && game != null) ShowEngine(); else EndProcess(tool); };
            tips.SetToolTip(skip, "Starts the game now; missing pipelines are then made in the game.");
            hero.Controls.Add(skip);
            cancel = new GlButton("Cancel", "", Look.Ghost);
            cancel.Bounds = Gl.R(200, 262, 130, 38);
            cancel.Visible = false;
            // (the engine closed as its window's close button does: what it made is kept for the next start)
            cancel.Click += delegate { cancelled = true; EndProcess(tool); if (engineGame) EndGame(); else EndProcess(game); };
            hero.Controls.Add(cancel);
            BuildUpdateButton();
            BuildHintChoice();

            perf = new PerfCard();
            perf.Click += delegate { Go("grafik"); };
            tips.SetToolTip(perf, "An estimate before the start, from the graphics card, the processor and the settings. Click: Graphics.");
            page.Controls.Add(perf);

            pcCard = DashCard(page, "Your PC");
            pcRows = new KeyValues();
            pcCard.Controls.Add(pcRows);

            presetCard = DashCard(page, "Presets");
            string[,] presets = {
                { "speed", "Max FPS", "Performance upscaling, frame generation", "Upscaling Performance, frame generation on, the game's 30 fps, priority high." },
                { "stream", "Balanced", "Balanced upscaling, frame generation", "Upscaling Balanced, frame generation on, the game's 30 fps, priority high. Good for a Discord stream too." },
                { "quality", "Best looks", "Quality upscaling, no frame generation", "Upscaling Quality, no frame generation, the game's 30 fps." } };
            for (int i = 0; i < presets.GetLength(0); i++)
            {
                string key = presets[i, 0];
                PresetButton b = new PresetButton(presets[i, 1], presets[i, 2]);
                b.Click += delegate { ApplyPreset(key); };
                tips.SetToolTip(b, presets[i, 3]);
                presetCard.Controls.Add(b);
                presetButtons[key] = b;
            }

            sessionCard = DashCard(page, "Recent sessions · avg fps");
            bars = new SessionBars();
            bars.Opened += OpenSession;
            sessionCard.Controls.Add(bars);

            newsCard = DashCard(page, "New in " + Program.Version);
            newsBody = new NewsBody();
            newsCard.Controls.Add(newsBody);
            newsLink = new LinkButton("Patch notes →");
            newsLink.Click += delegate { ShowNews(); };
            newsCard.Controls.Add(newsLink);
            discordLink = new LinkButton("Discord →");
            discordLink.Click += delegate { Dash.Open(Dash.Discord); };
            tips.SetToolTip(discordLink, Dash.Discord);
            newsCard.Controls.Add(discordLink);

            foot = new DoubleBufferedPanel();
            foot.BackColor = Gl.Bg;
            foot.Paint += PaintFoot;
            page.Controls.Add(foot);
            logsLink = new LinkButton("Open logs");
            logsLink.Click += delegate { OpenFolder(Store.LogDir); };
            foot.Controls.Add(logsLink);
            helpLink = new LinkButton("Help");
            helpLink.Click += delegate { OpenHelp(); };
            foot.Controls.Add(helpLink);
            page.Resize += delegate { LayoutHome(); };
        }

        static Plate DashCard(Control parent, string title)
        {
            Plate c = new Plate();
            c.Title = title;
            c.CapsTitle = true;
            parent.Controls.Add(c);
            return c;
        }

        /// Design B's grid: the play card and the expected performance (2 : 1) above, four cards below, the line at the
        /// bottom; on a wide screen the grid keeps its width in the middle.
        void LayoutHome()
        {
            Panel page;
            if (hero == null || foot == null || !pages.TryGetValue("start", out page)) return;
            int W = page.ClientSize.Width, H = page.ClientSize.Height;
            if (W <= 0 || H <= 0) return;
            Point o = page.AutoScrollPosition;
            int pad = Gl.P(40), gap = Gl.P(24), footH = Gl.P(52);
            int inner = Math.Max(Gl.P(900), Math.Min(W - 2 * pad, Gl.P(1480)));
            int x0 = Math.Max(pad, (W - inner) / 2) + o.X, y = Gl.P(24) + o.Y;
            int r1 = Gl.P(420);
            int r2 = Math.Max(Gl.P(276), Math.Min(Gl.P(330), H - footH - Gl.P(24) - r1 - gap - Gl.P(24)));
            int left = Gl.P(600) + Math.Max(0, inner - gap - Gl.P(940)) * 2 / 3;
            hero.Bounds = new Rectangle(x0, y, left, r1);
            perf.Bounds = new Rectangle(x0 + left + gap, y, inner - left - gap, r1);
            int y2 = y + r1 + gap, cw = (inner - 3 * gap) / 4;
            Plate[] row = { pcCard, presetCard, sessionCard, newsCard };
            for (int i = 0; i < row.Length; i++)
                row[i].Bounds = new Rectangle(x0 + i * (cw + gap), y2, i == row.Length - 1 ? inner - (row.Length - 1) * (cw + gap) : cw, r2);
            int ip = Gl.P(24), it = Gl.P(58);
            pcRows.Bounds = new Rectangle(ip, it, pcCard.Width - 2 * ip, r2 - it - Gl.P(12));
            int bh = Gl.P(54), bg = Gl.P(8), k = 0;
            foreach (string key in new string[] { "speed", "stream", "quality" })
            {
                presetButtons[key].Bounds = new Rectangle(ip, it + k * (bh + bg), presetCard.Width - 2 * ip, bh);
                k++;
            }
            bars.Bounds = new Rectangle(ip, it, sessionCard.Width - 2 * ip, r2 - it - Gl.P(16));
            newsBody.Bounds = new Rectangle(ip, it, newsCard.Width - 2 * ip, r2 - it - Gl.P(56));
            newsLink.Bounds = new Rectangle(ip, r2 - Gl.P(46), Gl.P(124), Gl.P(26));
            discordLink.Bounds = new Rectangle(ip + Gl.P(136), r2 - Gl.P(46), Gl.P(110), Gl.P(26));
            int fy = Math.Max(y2 + r2 + Gl.P(24), H - footH + o.Y);
            foot.Bounds = new Rectangle(o.X, fy, Math.Max(W, x0 - o.X + inner + pad), footH);
            int ly = (footH - Gl.P(26)) / 2;
            helpLink.Bounds = new Rectangle(foot.Width - pad - Gl.P(48), ly, Gl.P(48), Gl.P(26));
            logsLink.Bounds = new Rectangle(helpLink.Left - Gl.P(24) - Gl.P(84), ly, Gl.P(84), Gl.P(26));
        }

        void PaintFoot(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (Pen line = new Pen(Gl.Line, Gl.K)) g.DrawLine(line, 0, 0, foot.Width, 0);
            string words = "GL0KK " + Program.Version + "   ·   Renderer: " + (Engine.On ? "GL0KK engine" : "Classic") + "   ·   " +
                "In the game, F1 opens the menu";
            Gl.Write(g, words, Gl.Small, Gl.Mute, new Rectangle(Gl.P(40), 0, Math.Max(Gl.P(40), logsLink.Left - Gl.P(80)), foot.Height), Gl.LeftMid);
        }

        /// The READ ME beside GL0KK.exe; without it, what is new.
        void OpenHelp()
        {
            string readMe = Path.Combine(Setup.Here, "READ ME.txt");
            if (File.Exists(readMe)) Dash.Open(readMe);
            else ShowNews();
        }

        static StatTile Tile(Control parent, string caption, string glyph, Color accent, int x, int y, int w)
        {
            StatTile t = new StatTile(caption, glyph, accent);
            t.Bounds = Gl.R(x, y, w, 100);
            parent.Controls.Add(t);
            return t;
        }

        void ApplyPreset(string key)
        {
            if (game != null || preparing) { Say("The game is running: profiles apply at the next start. In the game: F1.", Gl.Warn); }
            Setup.Preset(store, card, key);
            Saved();
            string name = key == "stream" ? "Balanced" : key == "quality" ? "Best looks" : "Max FPS";
            Say("Profile “" + name + "” set: " + Summary(), Gl.Good);
        }

        string Summary()
        {
            string u = Setup.Upscale(store, card);
            string up = u == "off" ? "no upscaling" : (Setup.Dlss(store, card) ? "DLSS " : "AMD " + Setup.FsrName(card) + " ") + Setup.Mode(u);
            return up + " · " + Setup.ScreenFps(store, card) + " fps · Save " + store.Get("profile", "1");
        }

        void RefreshHome()
        {
            if (hero == null) return;
            bool running = game != null;
            List<SessionRow> recent = Recent(8);
            if (!preparing)
            {
                hero.Head = running ? "Game running" : "Ready to play";
                hero.Line = SaveLine(recent);
                hero.Kicker = running ? "Now playing" : recent.Count > 0 ? "Continue" : "Welcome";
            }
            else hero.Kicker = "Starting";
            play.Text = running ? "TO GAME" : "PLAY";
            play.Glyph = running ? Gl.GEye : Gl.GPlay;
            play.Visible = !preparing;
            tune.Visible = !preparing && !running;
            stop.Visible = running && !preparing;
            restart.Visible = running && !preparing;
            hero.Invalidate();
            string now = Setup.PresetNow(store, card);
            foreach (KeyValuePair<string, PresetButton> p in presetButtons) { p.Value.Selected = p.Key == now; p.Value.Invalidate(); }
            if (perf != null)
            {
                perf.Est = Estimate.For(store, card, Engine.On);
                perf.Measured = MeasuredLine(recent);
                perf.Invalidate();
                pcRows.Rows = PcRows();
                pcRows.Invalidate();
                List<SessionRow> few = new List<SessionRow>(recent);
                if (few.Count > 3) few.RemoveRange(3, few.Count - 3);
                bars.Rows = few;
                bars.Invalidate();
                foot.Invalidate();
            }
            // Before the first start with the engine: what it brings, under the button (the owner, 6 December 2026).
            string hint = !preparing && !running ? FirstStartHint() : "";
            if (hint != firstHint)
            {
                if (hero.Status.Length == 0 || hero.Status == firstHint) Say(hint, Gl.Warn);
                firstHint = hint;
            }
            FillRamTile();
            RefreshChips();
            ShowUpdateButton();
            FillHintChoice();
        }

        string firstHint = "";

        /// Under the button before the first start with the engine: the preparation that takes a while once, and the
        /// first load of the game world; "" once both are behind (or with Classic).
        string FirstStartHint()
        {
            if (!Engine.On) return "";
            string dir = Engine.Folder(here, card);
            if (dir == null) return "";
            if (!Engine.CacheReady(here, card))
                // (GL0KK 1.4.5: about 5 minutes, measured 7 December 2026 with the engine for AMD, RX 9070 XT and Ryzen 7
                // 7800X3D: 4.4 minutes from 1.4.4's cache, 4.8 from the unreleased 1.4.5 build's; it was 14 with that build)
                return "First start: GL0KK prepares the shaders and pipelines once (about 5 minutes on a fast PC); the first load of the game world takes a few minutes more, once.";
            // GL0KK 1.4.6: the cache another engine filled (this update of GL0KK brought a new one)
            if (Engine.CacheStale(here, card))
                return "New engine: at the next start GL0KK prepares the shaders and pipelines again, once (about 5 minutes on a fast PC). Your saves and settings stay as they are.";
            if (!Engine.WorldKnown(store, Engine.CacheDir(dir)))
                return "The first load of the game world makes about 23,000 more pipelines, once (a few minutes on its loading screen).";
            return "";
        }

        /// The last sessions, the engine's (from its logs) and Classic's (Foxhound Monitor's history), the newest first.
        List<SessionRow> Recent(int count)
        {
            List<SessionRow> all = new List<SessionRow>();
            all.AddRange(EngineHistory.Last(count));
            all.AddRange(History.Last(count));
            all.Sort(delegate(SessionRow a, SessionRow b) { return b.Start.CompareTo(a.Start); });
            if (all.Count > count) all.RemoveRange(count, all.Count - count);
            return all;
        }

        /// "Save 2 · last played yesterday 23:28 · 4 min" (the settings when this save has no session yet).
        string SaveLine(List<SessionRow> recent)
        {
            string save = store.Get("profile", "1");
            foreach (SessionRow r in recent)
                if (r.Profile.ToString(System.Globalization.CultureInfo.InvariantCulture) == save)
                    return "Save " + save + " · last played " + FoxhoundMonitor.Saves.When(r.Start) + " · " + Dash.Span(r.Seconds);
            return "Save " + save + " · " + Summary();
        }

        /// What the last session with this renderer measured.
        string MeasuredLine(List<SessionRow> recent)
        {
            foreach (SessionRow r in recent)
            {
                if ((r.Log.Length > 0) != Engine.On || double.IsNaN(r.Fps)) continue;
                return "Last session here: avg " + Dash.Fps(r.Fps, false) + " fps on screen.";
            }
            return "";
        }

        List<KeyValuePair<string, string>> PcRows()
        {
            List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
            rows.Add(new KeyValuePair<string, string>("Graphics", Setup.CardShort(card) + (card.Gb > 0 ? " · " + FoxhoundMonitor.Util.F(card.Gb, 0) + " GB" : "")));
            string cpu = PcInfo.Cpu();
            rows.Add(new KeyValuePair<string, string>("Processor", cpu.Length > 0 ? cpu : Environment.ProcessorCount + " threads"));
            double ram = MemoryCheck.RamGb();
            rows.Add(new KeyValuePair<string, string>("Memory", double.IsNaN(ram) ? "–" : FoxhoundMonitor.Util.F(ram, 0) + " GB"));
            rows.Add(new KeyValuePair<string, string>("Windows", PcInfo.Windows()));
            return rows;
        }

        void OpenSession(SessionRow r)
        {
            if (r.Log.Length > 0)
            {
                // the engine's session: its log, chosen in Explorer
                try { Process.Start("explorer.exe", "/select,\"" + r.Log + "\""); }
                catch (Exception) { }
                return;
            }
            string file = r.File.Length > 0 ? Path.Combine(FoxhoundMonitor.Program.OutDir, r.File) : null;
            if (file == null || !File.Exists(file)) { Say("This session's report is gone.", Gl.Warn); return; }
            string text;
            try { text = File.ReadAllText(file); }
            catch (Exception e) { Say("The report could not be read: " + e.Message, Gl.Warn); return; }
            using (FoxhoundMonitor.ShareDialog d = new FoxhoundMonitor.ShareDialog("GL0KK – report", text, file)) d.ShowDialog(this);
        }

        static void OpenFolder(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception) { }
        }

        // ---------- Live ----------

        void BuildLive()
        {
            Panel page = NewPage("live");
            Title(page, "Live performance");
            liveState = new Words("Waiting for the game.", Gl.SmallBold, Gl.Sub);
            liveState.Flags = Gl.RightMid;
            liveState.Bounds = Gl.R(440, 14, 492, 24);
            page.Controls.Add(liveState);
            int w = 214, gap = 16, x = 28;
            lFps = Tile(page, "FPS", Gl.GSpeed, Gl.A2, x, 52, w);
            lTime = Tile(page, "Frame time p99", Gl.GLive, Gl.A1, x + (w + gap), 52, w);
            lStutter = Tile(page, "Stutter (60 s)", Gl.GWarn, Gl.Warn, x + 2 * (w + gap), 52, w);
            lLimit = Tile(page, "Bottleneck", Gl.GInfo, Gl.A3, x + 3 * (w + gap), 52, w);
            lCpu = Tile(page, "CPU thread", Gl.GChip, Gl.A2, x, 162, w);
            lGpu = Tile(page, "GPU", Gl.GDisplay, Gl.A1, x + (w + gap), 162, w);
            lVram = Tile(page, "VRAM", Gl.GSave, Gl.A3, x + 2 * (w + gap), 162, w);
            lRam = Tile(page, "RAM", Gl.GChip, Gl.Good, x + 3 * (w + gap), 162, w);
            foreach (StatTile t in new StatTile[] { lFps, lTime, lStutter, lLimit, lCpu, lGpu, lVram, lRam })
            {
                t.Height = Gl.P(96);
                t.Set("–", "waiting for the game", Gl.Sub);
            }
            Plate gc = NewCard(page, "FPS history", Gl.GLive, Gl.R(28, 274, 580, 214));
            gc.Note = "last 3 minutes";
            graph = new FpsGraph();
            graph.Bounds = Gl.R(10, 46, 560, 160);
            gc.Controls.Add(graph);
            Plate mc = NewCard(page, "Messages", Gl.GWarn, Gl.R(624, 274, 308, 214));
            messages = new MessageList();
            messages.Bounds = Gl.R(18, 50, 274, 152);
            mc.Controls.Add(messages);
            why = new Words("", Gl.Body, Gl.Sub);
            why.Bounds = Gl.R(30, 498, 902, 22);
            page.Controls.Add(why);
            gfx = new Words("", Gl.Small, Gl.Sub);
            gfx.Bounds = Gl.R(30, 522, 902, 20);
            page.Controls.Add(gfx);
            Plate oc = NewCard(page, "", "", Gl.R(28, 552, 904, 108));
            Words ol = new Words("In-game overlay", Gl.BodyBold, Gl.Text);
            ol.Bounds = Gl.R(20, 18, 160, 22);
            oc.Controls.Add(ol);
            Words os = new Words("FPS, CPU, GPU and memory in a corner", Gl.Small, Gl.Sub);
            os.Bounds = Gl.R(20, 40, 260, 18);
            oc.Controls.Add(os);
            overlaySwitch = new Switch();
            overlaySwitch.Bounds = Gl.R(280, 20, 54, 34);
            overlaySwitch.Toggled += delegate(bool on) { overlayOn = on; if (!on && overlay != null) overlay.Hide(); SaveMonitorIni(); };
            oc.Controls.Add(overlaySwitch);
            cornerChoice = new Choice("top left", "top right", "bottom left", "bottom right");
            cornerChoice.Bounds = Gl.R(350, 20, 150, 34);
            cornerChoice.Picked += delegate(int i) { if (overlay != null) overlay.Corner = Corners[i]; overlayCorner = Corners[i]; SaveMonitorIni(); };
            oc.Controls.Add(cornerChoice);
            GlButton mark = new GlButton("Mark", Gl.GFlag, Look.Secondary);
            mark.Bounds = Gl.R(524, 20, 120, 36);
            mark.Click += delegate { AddMark(); };
            tips.SetToolTip(mark, "Sets a marker in the recording (in the game: Ctrl+Alt+M). It shows up in the report later.");
            oc.Controls.Add(mark);
            GlButton report = new GlButton("Report", Gl.GDoc, Look.Secondary);
            report.Bounds = Gl.R(654, 20, 110, 36);
            report.Click += delegate { ShowReport(); };
            oc.Controls.Add(report);
            GlButton folder = new GlButton("Folder", Gl.GFolder, Look.Secondary);
            folder.Bounds = Gl.R(774, 20, 110, 36);
            folder.Click += delegate { OpenFolder(FoxhoundMonitor.Program.OutDir); };
            tips.SetToolTip(folder, "The folder with all reports and recordings.");
            oc.Controls.Add(folder);
            Words hint = new Words("Ctrl+Alt+M in the game sets a marker. Every session is recorded and ends in a report without paths and names – for sharing.", Gl.Small, Gl.Mute);
            hint.Bounds = Gl.R(20, 70, 864, 20);
            oc.Controls.Add(hint);
        }

        static readonly string[] Corners = { "tl", "tr", "bl", "br" };

        // ---------- Grafik ----------

        void BuildGraphics()
        {
            Panel page = NewPage("grafik");
            Title(page, "Graphics");
            Words note = new Words("Applies at the next start · in the game: F1", Gl.Small, Gl.Mute);
            note.Flags = Gl.RightMid;
            note.Bounds = Gl.R(540, 14, 392, 24);
            page.Controls.Add(note);
            // (GL0KK 1.4.6: the two cards a row higher, for HDR and the radar on ultrawide; the two below them lower and
            // slimmer, so that the page keeps its 672)
            Plate pic = NewCard(page, "Picture", Gl.GDisplay, Gl.R(28, 52, 444, 390));
            int y = 54;
            // GL0KK 1.4.6: a list (it was 1080p, 1440p and 4K side by side), with the engine's two ultrawide sizes.
            resChoice = new Choice((string[])Setup.ResNames.Clone());
            resChoice.Picked += delegate(int i) { if (filling) return; store.Set("resolution", Setup.ResValues[i]); Saved(); };
            y = Row(pic, y, "Resolution", "output size and console profile", resChoice, 196,
                "1080p: Series S profile (lightest). 1440p: Series X profile (tested). 4K: Series X with full output. 3440×1440 (21:9) and 5120×1440 (32:9): a native ultrawide picture for ultrawide monitors, with the GL0KK engine (new; both tested by us up to the game's title screen; the Classic renderer shows 1440p).");
            upChoice = new Choice();
            upChoice.Picked += delegate(int i)
            {
                if (filling) return;
                string v = upValues[i];
                // A DLSS entry on a GeForce RTX without Streamline: fetched first (asked), then that mode.
                if (v.StartsWith("get:", StringComparison.Ordinal))
                {
                    if (AskStreamline()) Setup.SetUpscale(store, card, v.Substring(4));
                    Saved();
                    return;
                }
                Setup.SetUpscale(store, card, v);
                Saved();
            };
            y = Row(pic, y, "Upscaling", "less load, sharply upscaled", upChoice, 196,
                "AMD FSR 4 upscales the scene with AI on a Radeon RX 9000 (FSR 3.1 on other cards: on a Radeon RX 7000, FSR 4 would cost about 11 % of the frame rate). On a GeForce RTX: NVIDIA DLSS, fetched once from NVIDIA when you pick it. Quality 67 %, Balanced 58 %, Performance 50 % of the pixels. Less work for the graphics card; where the CPU is the limit, it changes little.");
            fgChoice = new Choice();
            fgChoice.Picked += delegate(int i)
            {
                if (filling) return;
                string v = fgValues[i];
                // DLSS Frame Generation on a GeForce RTX without Streamline: fetched first (asked).
                if ((v == "1" || v == "3" || v == "4") && StreamlineGet.Missing(store, card) && !AskStreamline()) { Saved(); return; }
                string n = Setup.SetFramegen(store, card, v);
                Saved();
                if (n.Length > 0) Say(n, Gl.Warn);
            };
            y = Row(pic, y, "Frame generation", "one in-between frame per real frame", fgChoice, 196,
                "AMD FSR 3 makes a third frame between two of the game's frames: twice as many frames on screen (smoother, but not more responsive). Edges and rain can smear a little. Needs upscaling.");
            fpsSeg = new Seg("30", "40", "60");
            fpsSeg.Picked += delegate(int i) { if (filling) return; store.Set("fps", new string[] { "title", "40", "60" }[i]); Saved(); };
            y = Row(pic, y, "Frame rate", "the game's target (30 = original)", fpsSeg, 196,
                "The rate the game is told. 30 is its own value. 40 and 60 are experimental and uneven in busy scenes.");
            displayChoice = new Choice("Fullscreen (borderless)", "Borderless window", "Window with title bar");
            displayChoice.Picked += delegate(int i) { if (filling) return; store.Set("display", new string[] { "fullscreen", "borderless", "windowed" }[i]); Saved(); };
            y = Row(pic, y, "Display", "how the game window appears", displayChoice, 196, "There is no exclusive fullscreen. In a window with title bar, the FPS show at the top.");
            // GL0KK 1.4.6: HDR10 from the engine (GL0KK_HDR=1: only while HDR is on in Windows, else as before).
            // GL0KK 1.4.5 (7 December 2026): with AMD's frame generation, HDR lets the HUD be interpolated (the engine's
            // developers' issue 1948, open: in HDR the engine does not find the picture without the interface), so the
            // tip says so.
            hdrSeg = new Seg("Off", "On");
            hdrSeg.Picked += delegate(int i) { if (filling) return; store.Set("hdr", i == 1 ? "on" : "off"); Saved(); };
            Row(pic, y, "HDR", "when HDR is on in Windows", hdrSeg, 196,
                "On: the GL0KK engine shows the game in HDR10 while HDR is on in Windows (Settings, Display); with it off in Windows, the picture stays as before. Menus and the HUD show at 150 nits (a line GL0KK_HDR_PAPER_WHITE=200 under System, More switches, makes them brighter). With AMD FSR frame generation, HDR can make the HUD smear when the camera turns (a known issue of the engine): if you see it, turn frame generation or HDR off. New, not tested by us yet. The Classic renderer has no HDR.");

            Plate more = NewCard(page, "Details", Gl.GStar, Gl.R(488, 52, 444, 390));
            y = 54;
            ambientChoice = new Choice("Darker (0.6)", "Tested (0.8)", "Brighter (1.0)", "Bright (1.3)", "Brightest (1.6)");
            ambientChoice.Picked += delegate(int i) { if (filling) return; store.Set("ambient", new string[] { "0.6", "0.8", "1.0", "1.3", "1.6" }[i]); Saved(); };
            y = Row(more, y, "Dark areas", "light in rooms and shadows", ambientChoice, 196,
                "Ray tracing is off: an estimate replaces indirect light. Higher brightens rooms and shadows.");
            waterSeg = new Seg("With light", "No patches");
            waterSeg.Picked += delegate(int i) { if (filling) return; Setup.SetWater(store, i == 0); Saved(); };
            y = Row(more, y, "Water", "with light or without patches", waterSeg, 196,
                "No patches: two of the water's programs are left out. No black tiles, a bit faster, the water looks darker.");
            texChoice = new Choice("Auto (all sharp)", "Load all (sharp)", "On demand (less VRAM)");
            texChoice.Picked += delegate(int i) { if (filling) return; store.Set("textures", new string[] { "auto", "sharp", "ondemand" }[i]); Saved(); };
            y = Row(more, y, "Textures", "how much detail is loaded", texChoice, 196,
                "Load all: every level is on the card. On demand: less memory, but on a full card textures stay blurry.");
            vramChoice = new Choice("Auto (Windows)", "6 GB", "8 GB", "10 GB", "12 GB", "16 GB", "20 GB", "24 GB");
            vramChoice.Picked += delegate(int i) { if (filling) return; store.Set("vram", new string[] { "auto", "6", "8", "10", "12", "16", "20", "24" }[i]); Saved(); };
            y = Row(more, y, "VRAM limit", "video memory planned with", vramChoice, 196,
                "Auto: what Windows gives the game. Less leaves room for other programs (Discord, browser).");

            treeSeg = new Seg("Off", "On", "Strong");
            treeSeg.Picked += delegate(int i) { if (filling) return; Setup.SetTreeFix(store, i); Saved(); };
            y = Row(more, y, "Tree fix", "against trees and objects that flicker", treeSeg, 196,
                "On (default): the draw lists the game computes on the graphics card (which trees, bushes and objects it draws) are read again after each computation, so no draw reads an unfinished list. Off: read again only where the game waits (as before 2 December); trees and objects can miss a frame. Strong: each draw on its own, slower. Same save, same walk: On 15 % less flicker, no fps lost. Takes effect after “Restart”, without translating shaders again.");
            // GL0KK 1.4.6: the radar on the engine's native ultrawide picture (GL0KK_HUD_PLACEMENT, experimental there).
            hudSeg = new Seg("Centered", "At the edge");
            hudSeg.Picked += delegate(int i) { if (filling) return; store.Set("hud_edges", i == 1 ? "1" : "0"); Saved(); };
            Row(more, y, "Radar on ultrawide", "in the 16:9 middle or at the edge", hudSeg, 196,
                "With 3440×1440 or 5120×1440 (Resolution): the radar at the bottom left of the 16:9 middle, as the game made it, or at the left edge of the wide picture. An experiment of the engine's developers, new and not tested by us yet.");
            Plate info = NewCard(page, "What does it do?", Gl.GInfo, Gl.R(28, 456, 904, 112));
            explain = new Words("Hover over a setting: this shows what it does.", Gl.Body, Gl.Sub);
            explain.Flags = Gl.Wrap;
            explain.Bounds = Gl.R(20, 46, 864, 60);
            info.Controls.Add(explain);
            Plate tip = NewCard(page, "", "", Gl.R(28, 582, 904, 82));
            tip.Fill = Gl.Mix(Gl.Card, Gl.A1, 0.10f);
            tip.Edge = Gl.Alpha(Gl.A1, 120);
            Words tl = new Words("For a smooth Discord stream", Gl.H3, Gl.Text);
            tl.Bounds = Gl.R(20, 12, 600, 24);
            tip.Controls.Add(tl);
            Words tt = new Words("Frame generation brings more frames to the screen and to the stream: between every two of the game's frames it puts one more. The preset “Balanced” (also on the home page) sets everything up for that.", Gl.Small, Gl.Sub);
            tt.Flags = Gl.Wrap;
            tt.Bounds = Gl.R(20, 38, 700, 38);
            tip.Controls.Add(tt);
            GlButton go = new GlButton("Balanced", Gl.GVideo, Look.Primary);
            go.Bounds = Gl.R(740, 19, 144, 44);
            go.Click += delegate { ApplyPreset("stream"); };
            tip.Controls.Add(go);
        }

        void FillGraphics()
        {
            resChoice.Index = Math.Max(0, Array.IndexOf(Setup.ResValues, store.Get("resolution", "1440")));
            bool dlss = Setup.Dlss(store, card);
            // A GeForce RTX without Streamline: DLSS's entries are there too, and fetch it when picked.
            bool get = StreamlineGet.Missing(store, card);
            string fsr = "AMD " + Setup.FsrName(card);
            if (dlss)
            {
                upValues = new string[] { "off", "dlaa", "quality", "balanced", "performance" };
                upChoice.Names = new string[] { "Off (the game's own)", "DLSS · Native (DLAA)", "DLSS · Quality", "DLSS · Balanced", "DLSS · Performance" };
            }
            else if (get)
            {
                upValues = new string[] { "off", "quality", "balanced", "performance", "get:dlaa", "get:quality", "get:balanced", "get:performance" };
                upChoice.Names = new string[] { "Off (the game's own)", fsr + " · Quality", fsr + " · Balanced", fsr + " · Performance",
                    "DLSS · Native (DLAA) – download", "DLSS · Quality – download", "DLSS · Balanced – download", "DLSS · Performance – download" };
            }
            else
            {
                upValues = new string[] { "off", "quality", "balanced", "performance" };
                upChoice.Names = new string[] { "Off (the game's own)", fsr + " · Quality", fsr + " · Balanced", fsr + " · Performance" };
            }
            upChoice.Index = Math.Max(0, Array.IndexOf(upValues, Setup.Upscale(store, card)));
            List<string> fv = new List<string>(), fn = new List<string>();
            fv.Add("0"); fn.Add("Off");
            if (card.Nvidia)
            {
                string dl = get ? " – download" : "";
                fv.Add("1"); fn.Add("DLSS · 2x" + dl);
                if (card.Rtx50) { fv.Add("3"); fn.Add("DLSS · 3x" + dl); fv.Add("4"); fn.Add("DLSS · 4x" + dl); }
            }
            fv.Add("fsr"); fn.Add("AMD FSR 3 · 2x");
            fv.Add("lossless"); fn.Add("Lossless Scaling");
            fgValues = fv.ToArray();
            fgChoice.Names = fn.ToArray();
            fgChoice.Index = Math.Max(0, Array.IndexOf(fgValues, Setup.Framegen(store)));
            fpsSeg.Index = Math.Max(0, Array.IndexOf(new string[] { "title", "40", "60" }, store.Get("fps", "title")));
            displayChoice.Index = Math.Max(0, Array.IndexOf(new string[] { "fullscreen", "borderless", "windowed" }, store.Get("display", "fullscreen")));
            ambientChoice.Index = Math.Max(0, Array.IndexOf(new string[] { "0.6", "0.8", "1.0", "1.3", "1.6" }, store.Get("ambient", "0.8")));
            waterSeg.Index = Setup.WaterLight(store) ? 0 : 1;
            treeSeg.Index = Setup.TreeFix(store);
            texChoice.Index = Math.Max(0, Array.IndexOf(new string[] { "auto", "sharp", "ondemand" }, store.Get("textures", "auto")));
            string vram = store.Get("vram", "auto");
            vramChoice.Names[0] = "Auto (" + (card.Gb > 0 ? card.Gb.ToString("0") + " GB card" : "Windows") + ")";
            vramChoice.Index = Math.Max(0, Array.IndexOf(new string[] { "auto", "6", "8", "10", "12", "16", "20", "24" }, vram));
            // GL0KK 1.4: what only the Classic renderer reads is greyed out while the engine runs the game.
            foreach (Control c in new Control[] { ambientChoice, waterSeg, treeSeg, vramChoice }) c.Enabled = !Engine.On;
            // GL0KK 1.4.6: HDR is the engine's only; the radar's place only for its ultrawide picture.
            hdrSeg.Index = store.Get("hdr", "off") == "on" ? 1 : 0;
            hdrSeg.Enabled = Engine.On;
            hudSeg.Index = store.Get("hud_edges", "0") == "1" ? 1 : 0;
            hudSeg.Enabled = Engine.On && Setup.Ultrawide(store.Get("resolution", "1440"));
            foreach (Control c in new Control[] { resChoice, upChoice, fgChoice, fpsSeg, displayChoice, hdrSeg, ambientChoice, waterSeg, treeSeg, texChoice, vramChoice, hudSeg }) c.Invalidate();
        }

        // ---------- Spielstände ----------

        void BuildSaves()
        {
            Panel page = NewPage("saves");
            Title(page, "Saves");
            savesNote = new Words("Click a save: the next start plays it.", Gl.Small, Gl.Mute);
            savesNote.Flags = Gl.RightMid;
            savesNote.Bounds = Gl.R(440, 14, 492, 24);
            page.Controls.Add(savesNote);
            for (int n = 1; n <= 4; n++)
            {
                int i = n - 1, num = n;
                SaveTile t = new SaveTile();
                t.Number = n;
                t.Bounds = Gl.R(28 + (i % 2) * 460, 52 + (i / 2) * 196, 444, 180);
                t.Click += delegate { ChooseSave(num); };
                tips.SetToolTip(t, "Click: the next start plays this save. Play time and FPS per save are counted by the live recording.");
                page.Controls.Add(t);
                saveTiles[n] = t;
            }
            // GL0KK 1.4.6: "Start over" lower (its note about play time is the tiles' tip now), the backups below it.
            Plate fresh = NewCard(page, "Start over", Gl.GAdd, Gl.R(28, 448, 904, 116));
            Words ft = new Words("Starts the game with an empty save: a free slot, otherwise the selected one goes to the archive (nothing is deleted, everything can be brought back).", Gl.Small, Gl.Sub);
            ft.Flags = Gl.Wrap;
            ft.Bounds = Gl.R(20, 46, 560, 56);
            fresh.Controls.Add(ft);
            GlButton nb = new GlButton("New save", Gl.GAdd, Look.Primary);
            nb.Bounds = Gl.R(604, 50, 160, 44);
            nb.Click += delegate { NewSave(); };
            fresh.Controls.Add(nb);
            GlButton fb = new GlButton("Folder", Gl.GFolder, Look.Secondary);
            fb.Bounds = Gl.R(776, 50, 108, 44);
            // (GL0KK 1.4.6: the engine's saves are in %LOCALAPPDATA%\GL0KK; 1.4 to 1.4.5 opened the Classic renderer's)
            fb.Click += delegate { OpenFolder(Engine.On ? Engine.DataRoot : FoxhoundMonitor.Program.DataRoot); };
            tips.SetToolTip(fb, "The folder with the saves (with the engine AppData\\Local\\GL0KK, with Classic AppData\\Local\\victory).");
            fresh.Controls.Add(fb);
            Plate keep = NewCard(page, "Backups", Gl.GSave, Gl.R(28, 576, 904, 88));
            backupNote = new Words("", Gl.Small, Gl.Sub);
            backupNote.Flags = Gl.LeftMid | TextFormatFlags.EndEllipsis;
            backupNote.Bounds = Gl.R(20, 46, 424, 28);
            tips.SetToolTip(backupNote, "After each session with the engine, GL0KK copies the selected save (with the game's stored settings) into its backup folder when something changed. The newest " + Backups.KeepCount + " of each save are kept.");
            keep.Controls.Add(backupNote);
            backupNow = new GlButton("Back up now", Gl.GSave, Look.Secondary);
            backupNow.Bounds = Gl.R(454, 24, 156, 40);
            backupNow.Click += delegate { BackupNow(); };
            keep.Controls.Add(backupNow);
            backupRestore = new GlButton("Restore…", Gl.GRefresh, Look.Secondary);
            backupRestore.Bounds = Gl.R(620, 24, 132, 40);
            backupRestore.Click += delegate { RestoreMenu(); };
            tips.SetToolTip(backupRestore, "Brings back an earlier state of the selected save. The save as it is now is backed up first.");
            keep.Controls.Add(backupRestore);
            // (a list: automatic on or off, open the backups, another folder; the card above has the saves' own folder)
            backupFolder = new GlButton("Options", Gl.GSettings, Look.Secondary);
            backupFolder.Bounds = Gl.R(762, 24, 122, 40);
            backupFolder.Click += delegate { BackupFolderMenu(); };
            tips.SetToolTip(backupFolder, "Automatic backups on or off, open the backups, choose where they go (a OneDrive folder, say).");
            keep.Controls.Add(backupFolder);
        }

        void RefreshSaves()
        {
            FoxhoundMonitor.SaveStats[] stats = Program.Snapshot && !File.Exists(FoxhoundMonitor.Saves.HistoryPath) ? null : FoxhoundMonitor.Saves.Stats();
            int chosen = ChosenSave();
            int live = session != null && !session.Ended ? FoxhoundMonitor.Saves.Of(session) : 0;
            for (int n = 1; n <= 4; n++)
            {
                SaveTile t = saveTiles[n];
                if (stats != null) t.Stats = stats[n];
                t.Used = SaveUsed(n);
                t.Chosen = n == chosen;
                t.RunningSeconds = n == live ? (DateTime.Now - session.Start).TotalSeconds : 0;
                t.Invalidate();
            }
            RefreshBackups();
        }

        // ---------- GL0KK 1.4.6: backups of the engine's saves (Backups.cs) ----------

        bool AutoBackup { get { return store.Get("save_backup", "on") != "off"; } }

        void RefreshBackups()
        {
            if (backupNote == null) return;
            string text;
            if (!Engine.On) text = "Backups are made of the engine's saves (System → Renderer: Engine).";
            else
            {
                List<string> copies = Backups.List(store);
                string save = "Save " + ChosenSave() + " · ";
                if (copies.Count == 0) text = save + (AutoBackup ? "no backup yet: one is made after each session" : "no backup yet · automatic is off");
                else text = save + "newest " + Backups.When(copies[0]) + " · " + (AutoBackup ? copies.Count + " kept" : "automatic is off");
            }
            backupNote.Show(text, Engine.On ? Gl.Sub : Gl.Mute);
            foreach (GlButton b in new GlButton[] { backupNow, backupRestore, backupFolder }) if (b.Enabled != Engine.On) { b.Enabled = Engine.On; b.Invalidate(); }
        }

        /// A backup of the selected save now (only when it changed since its newest backup).
        void BackupNow()
        {
            if (game != null || preparing) { savesNote.Show("Quit the game first: then the backup has the newest state.", Gl.Warn); return; }
            string done = Backups.Keep(store);
            if (done == null) done = Backups.List(store).Count > 0 ? "Nothing new: the newest backup has the same save." : "Save " + ChosenSave() + " is empty: nothing to back up.";
            bool failed = done.StartsWith(Backups.Failed, StringComparison.Ordinal);
            if (failed) MessageBox.Show(this, done, "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            savesNote.Show(failed ? "Not backed up." : done, failed ? Gl.Bad : Gl.Good);
            RefreshBackups();
        }

        /// The selected save's backups as a list below the button; the one clicked goes back in place of the save.
        void RestoreMenu()
        {
            if (game != null || preparing) { MessageBox.Show(this, "Quit the game first: then a backup can be brought back.", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            List<string> copies = Backups.List(store);
            if (copies.Count == 0) { savesNote.Show("Save " + ChosenSave() + " has no backup yet.", Gl.Warn); return; }
            ContextMenuStrip menu = DarkList();
            foreach (string c in copies)
            {
                string backup = c;
                DarkItem(menu, "     " + Backups.When(backup), delegate { RestoreBackup(backup); });
            }
            ShowBelow(menu, backupRestore);
        }

        void RestoreBackup(string backup)
        {
            if (game != null || preparing) return;
            int save = ChosenSave();
            if (MessageBox.Show(this, "Bring back save " + save + " as it was on " + Backups.When(backup) + "?\n\nThe save as it is now is backed up first (it shows up in the list as “before a restore”), so nothing is lost.",
                "GL0KK – restore a backup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            string done = Backups.Restore(store, backup);
            bool ok = done.StartsWith(Backups.Restored, StringComparison.Ordinal);
            if (!ok) MessageBox.Show(this, done, "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            savesNote.Show(ok ? "Save " + save + " is back as it was on " + Backups.When(backup) + "." : "Not restored.", ok ? Gl.Good : Gl.Bad);
            RefreshSaves();
        }

        /// Open the backups, choose their folder, automatic on or off.
        void BackupFolderMenu()
        {
            ContextMenuStrip menu = DarkList();
            bool auto = AutoBackup;
            DarkItem(menu, (auto ? "✓  " : "     ") + "Automatic after each session", delegate
            {
                store.Set("save_backup", auto ? "off" : "on");
                Saved();
                savesNote.Show(auto ? "Automatic backups are off." : "Automatic backups are on.", auto ? Gl.Warn : Gl.Good);
                RefreshBackups();
            });
            DarkItem(menu, "     Open the backups", delegate { OpenFolder(Backups.Mine(store)); });
            DarkItem(menu, "     Choose another folder…", delegate { ChooseBackupFolder(); });
            if (store.Get("save_backup_dir", "").Length > 0)
                DarkItem(menu, "     Back to the standard folder", delegate
                {
                    store.Set("save_backup_dir", "");
                    Saved();
                    savesNote.Show("Backups go to the standard folder again; the others stay where they are.", Gl.Good);
                    RefreshBackups();
                });
            ShowBelow(menu, backupFolder);
        }

        void ChooseBackupFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Where GL0KK keeps the backups of your saves (a OneDrive folder, say, to have them in the cloud as well). GL0KK makes a folder “GL0KK save backups” in it.";
                d.ShowNewFolderButton = true;
                try { d.SelectedPath = Backups.Root(store); } catch (Exception) { }
                if (d.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(d.SelectedPath)) return;
                string picked = d.SelectedPath;
                string dir = string.Equals(Path.GetFileName(picked.TrimEnd('\\')), "GL0KK save backups", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(picked.TrimEnd('\\'), Backups.Root(store).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                    ? picked.TrimEnd('\\') : Path.Combine(picked, "GL0KK save backups");
                // (not in the engine's own data folders: copies there would be copied again with the saves)
                if (dir.StartsWith(Path.Combine(Engine.DataRoot, "data"), StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, "Please pick a folder outside the game's own data folders (AppData\\Local\\GL0KK\\data…).", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try { Directory.CreateDirectory(dir); }
                catch (Exception e)
                {
                    MessageBox.Show(this, "GL0KK cannot make a folder there (" + e.Message + "). The backups stay where they are.", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                store.Set("save_backup_dir", dir);
                Saved();
                savesNote.Show("Backups go to " + dir + " now; the ones made so far stay where they are.", Gl.Good);
                RefreshBackups();
            }
        }

        /// A list in GL0KK's look (as a Choice opens), with entries added by DarkItem.
        static ContextMenuStrip DarkList()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkMenu();
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = false;
            menu.Font = Gl.Body;
            menu.BackColor = Gl.Card;
            menu.ForeColor = Gl.Text;
            return menu;
        }

        /// An entry of a DarkList; what it does runs after the list has closed (a question it asks is not shown
        /// over the list, and the list can go meanwhile).
        void DarkItem(ContextMenuStrip menu, string text, MethodInvoker click)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.ForeColor = Gl.Text;
            item.Padding = new Padding(Gl.P(4), Gl.P(5), Gl.P(10), Gl.P(5));
            item.Click += delegate { BeginInvoke(click); };
            menu.Items.Add(item);
        }

        void ShowBelow(ContextMenuStrip menu, Control under)
        {
            menu.Closed += delegate { BeginInvoke(new MethodInvoker(menu.Dispose)); };
            menu.MinimumSize = new Size(under.Width, 0);
            menu.Show(under, new Point(0, under.Height + Gl.P(4)));
        }

        int ChosenSave()
        {
            int n;
            return int.TryParse(store.Get("profile", "1"), out n) && n >= 1 && n <= 4 ? n : 1;
        }

        void ChooseSave(int n)
        {
            if (ChosenSave() == n) { savesNote.Show("Save " + n + " is already selected.", Gl.Good); return; }
            store.Set("profile", n.ToString());
            Saved();
            savesNote.Show("Save " + n + " selected – the next start plays it." + (game != null ? " (The game is running now.)" : ""), Gl.Good);
        }

        /// GL0KK 1.4.6: whether save `n` holds a save for the renderer that starts next (1.4 to 1.4.5 asked the Classic
        /// renderer's folders also when the engine starts the game, whose saves are in %LOCALAPPDATA%\GL0KK).
        static bool SaveUsed(int n) { return Engine.On ? Engine.SaveUsed(n) : FoxhoundMonitor.Saves.Used(n); }

        /// As Foxhound Monitor: a free profile, else the chosen one's save goes into the archive (nothing is deleted).
        /// GL0KK 1.4.6: with the engine, its saves (Engine.SaveUsed, Engine.ArchiveSave).
        void NewSave()
        {
            if (game != null || preparing) { MessageBox.Show(this, "Quit the game first – then a new save works.", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            FoxhoundMonitor.SaveStats[] stats = FoxhoundMonitor.Saves.Stats();
            int chosen = ChosenSave(), target = 0;
            if (!SaveUsed(chosen)) target = chosen;
            for (int n = 1; n <= 4 && target == 0; n++) if (!SaveUsed(n)) target = n;
            if (target > 0)
            {
                if (MessageBox.Show(this, "Save " + target + " is empty. The game starts with it now – without a save, so from the beginning.\n\nThe other saves stay as they are.",
                    "GL0KK – new save", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                if (stats[target].Sessions > 0) FoxhoundMonitor.Saves.Restart(target, "");
            }
            else
            {
                bool engine = Engine.On;
                if (MessageBox.Show(this, "All 4 slots have a save.\n\nMove the selected save " + chosen + " (" + FoxhoundMonitor.Saves.Describe(stats[chosen]) + ") to the archive and start over with it?\n\n" +
                    "Nothing is deleted: the old save goes to " + (engine ? "AppData\\Local\\GL0KK\\archive" : "AppData\\Local\\victory\\archiv") + " and can be brought back" +
                    (engine ? " (also with Saves → Backups → Restore…). Your settings stay." : "."),
                    "GL0KK – new save", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                string error, moved = engine ? Engine.ArchiveSave(chosen, out error) : FoxhoundMonitor.Saves.Archive(chosen, out error);
                if (moved == null)
                {
                    MessageBox.Show(this, "The save could not be moved (" + error + "). Nothing was changed.", "GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                // (Foxhound Monitor's Archive starts the save's numbers again itself)
                if (engine) FoxhoundMonitor.Saves.Restart(chosen, moved.Length > 0 ? Path.GetFileName(moved) : "");
                target = chosen;
            }
            store.Set("profile", target.ToString());
            Saved();
            RefreshSaves();
            Go("start");
            Play();
        }

        // ---------- System ----------

        void BuildSystem()
        {
            Panel page = NewPage("system");
            Title(page, "System");
            // GL0KK 1.4.5 (7 December 2026): GL0KK's legal notices, in sight at the top right (the GPL's "Appropriate
            // Legal Notices", sections 0 and 5d: a modified version has to show them too; NOTICE.md asks that this
            // credit stays, section 7b).
            LinkButton about = new LinkButton("© 2026 GL0KK Team · About GL0KK & licence →");
            about.Bounds = Gl.R(532, 14, 400, 24);
            about.Click += delegate { ShowAbout(); };
            tips.SetToolTip(about, "Who made GL0KK, its licence (GPL-3.0) and where the original is.");
            page.Controls.Add(about);
            Plate perf = NewCard(page, "Performance & stability", Gl.GBolt, Gl.R(28, 52, 444, 432));
            int y = 54;
            prioSeg = new Seg("Normal", "Above", "High");
            prioSeg.Picked += delegate(int i) { if (filling) return; store.Set("priority", new string[] { "normal", "above", "high" }[i]); Saved(); SetPriority(); };
            y = Row(perf, y, "Priority", "how Windows favours the game", prioSeg, 196, "Applies at once, also in a running game. Higher keeps frame times steadier while other programs (Discord, browser) work.");
            keepSwitch = new Switch();
            keepSwitch.Toggled += delegate(bool on) { if (filling) return; Extra.Set(store, "KEEP_SHOWN", on ? "2" : null); Saved(); };
            y = Row(perf, y, "Keep objects", "against objects vanishing briefly", keepSwitch, 64, "Keeps objects whose texture is being reloaded (KEEP_SHOWN=2) instead of hiding them briefly.");
            roomChoice = new Choice("Default (3 GB)", "2 GB", "1 GB");
            roomChoice.Picked += delegate(int i) { if (filling) return; Extra.Set(store, "CARD_ROOM_FOR_TARGETS_MB", new string[] { null, "2048", "1024" }[i]); Saved(); };
            y = Row(perf, y, "Reserve for render targets", "video memory kept free", roomChoice, 160, "How much video memory is kept free for render targets at the start before textures get it. Less: more room for textures at first.");
            lessCpuSwitch = new Switch();
            lessCpuSwitch.Toggled += delegate(bool on) { if (filling) return; Extra.Set(store, "FG_LESS_CPU", on ? null : "0"); Saved(); };
            portSwitch = new Switch();
            portSwitch.Toggled += delegate(bool on) { if (filling) return; Setup.SetPortConstants(store, card, on); Saved(); };
            y = Row(perf, y, "FG saves CPU", "frame generation waits instead of spinning", lessCpuSwitch, 64, "AMD's frame generation keeps half a CPU core busy between frames (it spins to keep exact time). On: it sleeps instead – more CPU for the game, which is CPU-bound here.");
            y = Row(perf, y, "Direct constants", "more FPS: less copying per frame", portSwitch, 64, "The graphics card reads the game's constants straight from its memory instead of them being copied every frame (PORT_CONSTANTS). Measured on RX 9070 XT + 7800X3D in the same scene: 30 instead of 24 fps (30 is the game's limit), preparing 32 → 22 ms per frame, less CPU load. Default on Radeon RX 9000; on a GeForce with 12 GB it was slower, other cards are not measured.");
            logSeg = new Seg("Full", "Warnings");
            logSeg.Picked += delegate(int i) { if (filling) return; store.Set("log", i == 0 ? "full" : "warn"); Saved(); };
            y = Row(perf, y, "Log", "Full: for the FPS graph and reports", logSeg, 196, "Full writes a line every second (about 50 MB per hour, the last 8 are kept). Without them there are no frame times, stutter or bottlenecks.");
            // GL0KK 1.4: the engine or the renderer of 1.3 ("Classic"), for a PC where the engine makes trouble.
            buildSeg = new Seg("Engine", "Classic");
            buildSeg.Picked += delegate(int i) { if (filling) return; store.Set("renderer", i == 0 ? "engine" : "classic"); Engine.Refresh(store, Setup.Here, card); Saved(); };
            Row(perf, y, "Renderer", "Engine: the new one, much faster", buildSeg, 196, "Engine: GL0KK's new renderer (1.4): about twice the frames, half the RAM, ray tracing, FSR 4 and DLSS with frame generation; in the game, F1 opens GL0KK's menu. Classic: the renderer of GL0KK 1.3, if the engine makes trouble on your PC. Saves are copied for the engine once; the old ones stay.");

            Plate tools = NewCard(page, "Folders & tools", Gl.GFolder, Gl.R(488, 52, 444, 432));
            // GL0KK 1.4.6 (the owner, 7 December 2026): Discord shows "Playing GL0KK Port" while the game runs
            // (DiscordStatus.cs), switched in this card's head as the Controls page's switches are in theirs; applies at
            // once, also in a running game. Only once GL0KK has its application at Discord (DiscordStatus.AppId).
            if (DiscordStatus.Usable)
            {
                const string discordWords = "Discord status";
                discordSwitch = new Switch();
                discordSwitch.Bounds = Gl.R(444 - 20 - 54, 10, 54, 34);
                discordSwitch.Toggled += delegate(bool on) { if (filling) return; store.Set("discord_status", on ? "on" : "off"); Saved(); DiscordSwitched(on); };
                tools.Controls.Add(discordSwitch);
                int dsw = Gl.Measure(discordWords, Gl.SmallBold).Width + Gl.P(4);
                Words dsl = new Words(discordWords, Gl.SmallBold, Gl.Text);
                dsl.Flags = Gl.RightMid;
                dsl.Bounds = new Rectangle(discordSwitch.Left - Gl.P(8) - dsw, Gl.P(17), dsw, Gl.P(20));
                tools.Controls.Add(dsl);
                string discordTip = "On: while the game runs, Discord shows “Playing GL0KK Port”, your frame rate (GL0KK's estimate " +
                    "at first, then measured) and how long you have been playing – on your profile, so your friends see it too, with a " +
                    "button to GL0KK's Discord (Discord shows that button to the others only). Needs the Discord app open on this PC " +
                    "(not Discord in the browser); Discord's own setting for sharing your activity decides who sees it. Off: Discord " +
                    "shows nothing. Applies at once.";
                tips.SetToolTip(dsl, discordTip);
                tips.SetToolTip(discordSwitch, discordTip);
            }
            y = 54;
            gameState = new Words("", Gl.Small, Gl.Sub);
            y = ToolRow(tools, y, "Game", gameState, "Change", delegate { PickGame(); RefreshAll(); });
            ffxState = new Words("", Gl.Small, Gl.Sub);
            y = ToolRow(tools, y, "AMD FidelityFX", ffxState, "Open", delegate { string p = Setup.FfxPath(store); OpenFolder(p ?? Path.Combine(Store.Dir, "fidelityfx")); });
            cacheState = new Words("", Gl.Small, Gl.Sub);
            y = ToolRow(tools, y, "Cache", cacheState, "Change", delegate { PickCache(); RefreshAll(); });
            slState = new Words("", Gl.Small, Gl.Sub);
            y = ToolRow(tools, y, "NVIDIA Streamline", slState, "Change", delegate { ChangeStreamline(); RefreshAll(); });
            string[,] buttons = { { "Recommended", Gl.GStar }, { "Key layout", Gl.GKey }, { "Shortcut", Gl.GLink }, { "Logs", Gl.GDoc } };
            for (int i = 0; i < 4; i++)
            {
                GlButton b = new GlButton(buttons[i, 0], buttons[i, 1], Look.Secondary);
                b.Bounds = Gl.R(20 + (i % 2) * 206, y + 6 + (i / 2) * 46, 196, 38);
                tools.Controls.Add(b);
                int k = i;
                // (GL0KK 1.4.6: the shortcut as a choice, the launcher or "GL0KK Play")
                b.Click += delegate { if (k == 2) ShortcutMenu(b); else ToolButton(k); };
            }
            tips.SetToolTip(tools.Controls[tools.Controls.Count - 4], "Checks graphics card, monitor, RAM and CPU and suggests settings (nothing changes before you agree).");
            tips.SetToolTip(tools.Controls[tools.Controls.Count - 2], "A shortcut on the desktop: to GL0KK, or “GL0KK Play”, which starts the game at once.");
            watchSwitch = new Switch();
            watchSwitch.Toggled += delegate(bool on) { if (filling) return; Extra.Set(store, "POP_WATCH", on ? null : "off"); Saved(); };
            Row(tools, y + 104, "Flicker watch", "texture and flicker trouble into the log", watchSwitch, 64, "A few frames a second are compared on a thread of low priority. Every 5 seconds in which something flickered (trees, objects) or textures came late, never or only up close, the log gets a warning, and the report a section with the times. No picture is kept.");

            Plate extra = NewCard(page, "More switches", Gl.GSettings, Gl.R(28, 500, 904, 160));
            extra.Note = "for pros · one line NAME=value";
            Panel frame = new BorderPanel();
            frame.Bounds = Gl.R(20, 50, 864, 94);
            extra.Controls.Add(frame);
            extraBox = new TextBox();
            extraBox.Multiline = true;
            extraBox.ScrollBars = ScrollBars.Vertical;
            extraBox.BorderStyle = BorderStyle.None;
            extraBox.BackColor = Gl.Well;
            extraBox.ForeColor = Gl.Text;
            extraBox.Font = Gl.Mono;
            extraBox.Bounds = new Rectangle(Gl.P(10), Gl.P(8), frame.Width - Gl.P(14), frame.Height - Gl.P(14));
            extraBox.HandleCreated += delegate { Win.Dark(extraBox); };
            extraBox.Leave += delegate { SaveExtraBox(); };
            frame.Controls.Add(extraBox);
        }

        int ToolRow(Plate c, int y, string name, Words state, string action, Action act)
        {
            Words n = new Words(name, Gl.BodyBold, Gl.Text);
            n.Bounds = Gl.R(20, y, 280, 20);
            state.Bounds = Gl.R(20, y + 21, 300, 18);
            GlButton b = new GlButton(action, "", Look.Secondary);
            b.Bounds = Gl.R(444 - 20 - 96, y + 4, 96, 32);
            b.Click += delegate { act(); };
            c.Controls.Add(n);
            c.Controls.Add(state);
            c.Controls.Add(b);
            return y + 52;
        }

        void ToolButton(int k)
        {
            if (k == 0)
            {
                if (Recommended.Ask(this, store, card, false)) { store.Save(); RefreshAll(); Say("The recommended settings are set.", Gl.Good); }
            }
            else if (k == 1) Go("controls");
            else if (k == 2) Say(MakeShortcut() ? "A shortcut to GL0KK is on the desktop." : "The shortcut could not be made.", Gl.Good);
            else OpenFolder(Store.LogDir);
        }

        /// GL0KK 1.4.5 (7 December 2026): the legal notices (GPL-3.0 section 0: the copyright, no warranty, the licence
        /// and where to read it) and the credit NOTICE.md asks to keep.
        void ShowAbout()
        {
            MessageBox.Show(this,
                "GL0KK " + Program.Version + "\n" +
                "Copyright (C) 2026 GL0KK Team\n" +
                "GL0KK by the GL0KK Team - original: https://github.com/" + Updater.Repo + "\n\n" +
                "GL0KK is free software: you may share it and change it under the GNU General Public License, version 3 or later. It comes with ABSOLUTELY NO WARRANTY.\n\n" +
                "The licence is the file LICENSE in GL0KK's folder. GL0KK's name, its logo and this credit are covered by additional terms (section 7 of the licence): NOTICE.md, beside it. The GL0KK engine and the other parts are their authors' work, under their own licences: THIRD_PARTY_NOTICES.md.",
                "About GL0KK", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// GL0KK 1.4.6: the Shortcut button's choice: GL0KK itself, or "GL0KK Play", which starts the game at once.
        void ShortcutMenu(Control under)
        {
            ContextMenuStrip menu = DarkList();
            DarkItem(menu, "     GL0KK (opens the launcher)", delegate
            {
                bool made = MakeShortcut();
                Say(made ? "A shortcut to GL0KK is on the desktop." : "The shortcut could not be made.", made ? Gl.Good : Gl.Bad);
            });
            DarkItem(menu, "     GL0KK Play (starts the game at once)", delegate
            {
                bool made = MakeShortcut(true);
                Say(made ? "“GL0KK Play” is on the desktop: a double-click starts the game at once." : "The shortcut could not be made.", made ? Gl.Good : Gl.Bad);
            });
            ShowBelow(menu, under);
        }

        void FillSystem()
        {
            prioSeg.Index = Math.Max(0, Array.IndexOf(new string[] { "normal", "above", "high" }, store.Get("priority", "normal")));
            keepSwitch.On = Extra.Get(store, "KEEP_SHOWN") == "2";
            string room = Extra.Get(store, "CARD_ROOM_FOR_TARGETS_MB");
            roomChoice.Index = room == "2048" ? 1 : room == "1024" ? 2 : 0;
            portSwitch.On = Setup.PortConstants(store, card);
            lessCpuSwitch.On = Extra.Get(store, "FG_LESS_CPU") != "0";
            string watch = Extra.Get(store, "POP_WATCH");
            watchSwitch.On = watch == null || watch == "on" || watch == "1";
            if (discordSwitch != null) discordSwitch.On = DiscordStatus.On(store);
            logSeg.Index = store.Get("log", "full") == "warn" ? 1 : 0;
            buildSeg.Index = Engine.Wanted(store) ? 0 : 1;
            buildSeg.Enabled = Engine.Folder(Setup.Here, card) != null;
            string exe = store.Get("game_exe", "");
            bool found = exe.Length > 0 && File.Exists(exe);
            gameState.Show(found ? "✓ found" : "not chosen – please pick the folder", found ? Gl.Good : Gl.Warn);
            bool up = Setup.FfxUpscaler(store), fg = Setup.FfxFramegen(store);
            ffxState.Show(up && fg ? "✓ FSR 4 and frame generation" : up ? "✓ FSR · frame generation missing" : fg ? "✓ frame generation · upscaler missing" : "missing (AMD's DLLs)", up && fg ? Gl.Good : Gl.Warn);
            string cache = Settings.CacheDir(store);
            if (Engine.On) cacheState.Show("Engine: AppData\\Local\\GL0KK\\cache", Gl.Sub);
            else cacheState.Show(cache.Length > 0 ? "own folder" : "Default (AppData\\Local)", Gl.Sub);
            foreach (Control c in new Control[] { keepSwitch, roomChoice, portSwitch, lessCpuSwitch, watchSwitch }) c.Enabled = !Engine.On;
            string sl = Settings.StreamlineDir(store);
            slState.Show(sl.Length > 0 ? "✓ set (DLSS)" : StreamlineGet.Rtx(card) ? "not set – Change gets DLSS" : card.Nvidia ? "not set – no DLSS" : "not needed (no NVIDIA card)",
                sl.Length > 0 ? Gl.Good : StreamlineGet.Rtx(card) ? Gl.Warn : Gl.Sub);
            if (!extraBox.Focused) extraBox.Text = store.Get("extra", "").Replace("\n", "\r\n");
            foreach (Control c in new Control[] { prioSeg, logSeg, buildSeg, roomChoice }) c.Invalidate();
        }

        /// GL0KK 1.4.6: the switch for Discord's status, at once: off takes the activity away, on shows it while the game runs.
        void DiscordSwitched(bool on)
        {
            if (!on) StopDiscordStatus();
            else if (game != null) StartDiscordStatus(false);
        }

        void SaveExtraBox()
        {
            if (extraBox == null) return;
            string now = extraBox.Text.Replace("\r", "");
            if (now == store.Get("extra", "")) return;
            store.Set("extra", now);
            Saved();
        }

        // ---------- all of it ----------

        /// After a change: saved (unless drawing a snapshot), and every page shows it.
        void Saved()
        {
            if (!Program.Snapshot) store.Save();
            RefreshAll();
        }

        void RefreshAll()
        {
            filling = true;
            try
            {
                FillGraphics();
                FillQuality();
                FillSystem();
                FillControls();
                RefreshHome();
                if (current == "saves") RefreshSaves();
            }
            finally { filling = false; }
        }
    }

    /// A rounded frame around a text box.
    class BorderPanel : Panel
    {
        public BorderPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Gl.Card;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (System.Drawing.Drawing2D.GraphicsPath p = Gl.Round(r, 10 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Gl.Well)) g.FillPath(b, p);
                using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
        }
    }
}
