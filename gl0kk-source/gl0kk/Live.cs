// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// While the game runs: Foxhound Monitor's recording in this window (monitor\Monitor.cs, MainForm): one sample a
// second from the layer's log lines, the game's threads, the GPU's engines and memory; the overlay on top of the
// game; marks (Ctrl+Alt+M); at the end a report (crash lines, Windows' entries) and a line in the history.
// When Foxhound Monitor runs on its own, it records and GL0KK only says so.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using FM = FoxhoundMonitor;

namespace GL0KK
{
    partial class MainWindow
    {
        readonly System.Windows.Forms.Timer liveClock = new System.Windows.Forms.Timer();
        FM.GpuCounters gpu;
        FM.OtherPrograms others;
        FM.OverlayForm overlay;
        FM.Session session, lastSession;
        FM.ProcWatch proc;
        DateTime othersAt = DateTime.MinValue, finishAt = DateTime.MaxValue, markedUntil = DateTime.MinValue;
        Mutex monitorLock;
        bool recording, overlayOn = true;
        string overlayCorner = "tl";
        int marks;

        string MonitorIni { get { return Path.Combine(FM.Program.OutDir, "monitor.ini"); } }

        void StartLive()
        {
            bool first = false;
            if (Program.Trial) first = true;   // nothing is recorded in a trial (no game runs), so no lock
            else
            {
                try { monitorLock = new Mutex(true, "FoxhoundMonitor-" + Environment.UserName, out first); }
                catch (Exception) { first = false; }
            }
            recording = first;
            if (!recording)
            {
                if (monitorLock != null) { monitorLock.Dispose(); monitorLock = null; }
                liveState.Show("The recorder runs separately and records there.", Gl.Warn);
                return;
            }
            try
            {
                gpu = new FM.GpuCounters();
                others = new FM.OtherPrograms();
                overlay = new FM.OverlayForm();
                overlay.Corner = overlayCorner;
            }
            catch (Exception e)
            {
                recording = false;
                liveState.Show("Live recording not possible: " + e.Message, Gl.Warn);
                return;
            }
            liveClock.Interval = 1000;
            liveClock.Tick += delegate { LiveTick(); };
            liveClock.Start();
        }

        void StopLive()
        {
            liveClock.Stop();
            if (session != null && !session.Finished)
            {
                session.MonitorClosed = true;
                try { File.WriteAllText(session.ReportPath, FM.Report.Build(session), new UTF8Encoding(false)); }
                catch (Exception) { }
                FM.Saves.Record(session);
                session.Dispose();
                session = null;
            }
            if (overlay != null) { overlay.Close(); overlay = null; }
            if (!Program.Snapshot && IsHandleCreated) Win.UnregisterHotKey(Handle, 1);
            if (monitorLock != null) { try { monitorLock.ReleaseMutex(); } catch (Exception) { } monitorLock.Dispose(); monitorLock = null; }
        }

        void LoadMonitorIni()
        {
            try
            {
                if (File.Exists(MonitorIni))
                    foreach (string line in FM.Util.ReadLinesShared(MonitorIni))
                    {
                        if (line.StartsWith("overlay=", StringComparison.Ordinal)) overlayOn = line.Substring(8).Trim() != "0";
                        if (line.StartsWith("corner=", StringComparison.Ordinal)) overlayCorner = line.Substring(7).Trim();
                    }
            }
            catch (Exception) { }
            if (Array.IndexOf(Corners, overlayCorner) < 0) overlayCorner = "tl";
            overlaySwitch.On = overlayOn;
            cornerChoice.Index = Array.IndexOf(Corners, overlayCorner);
            cornerChoice.Invalidate();
        }

        /// The overlay's settings into Foxhound Monitor's file; its other lines stay.
        void SaveMonitorIni()
        {
            if (Program.Snapshot) return;
            try
            {
                List<string> lines = new List<string>();
                if (File.Exists(MonitorIni))
                    foreach (string line in FM.Util.ReadLinesShared(MonitorIni))
                        if (!line.StartsWith("overlay=", StringComparison.Ordinal) && !line.StartsWith("corner=", StringComparison.Ordinal) && line.Trim().Length > 0) lines.Add(line);
                lines.Insert(0, "corner=" + overlayCorner);
                lines.Insert(0, "overlay=" + (overlayOn ? "1" : "0"));
                File.WriteAllText(MonitorIni, string.Join("\r\n", lines.ToArray()) + "\r\n");
            }
            catch (Exception) { }
        }

        void LiveTick()
        {
            if (session == null)
            {
                bool prep;
                FM.ProcWatch found = FM.ProcWatch.FindGame(out prep);
                if (found != null) Begin(found);
                else
                {
                    if (lastSession == null) liveState.Show(prep ? "Preparing: shaders and pipelines …" : "Waiting for the game.", Gl.Sub);
                    IdleCheck();
                }
            }
            if (session == null) return;
            if (session.Log == null)
            {
                string path = FM.LogWatch.Find(session.Start);
                if (path != null) session.Log = new FM.LogWatch(path);
            }
            if (session.Log != null) session.Log.Poll();
            if (!session.Ended)
            {
                FM.Sample s = new FM.Sample();
                s.At = DateTime.Now;
                s.T = (s.At - session.Start).TotalSeconds;
                proc.Sample(s);
                if (proc.Exited) EndSession();
                else
                {
                    gpu.Sample(proc.Pid, s);
                    if ((DateTime.Now - othersAt).TotalSeconds >= 5)
                    {
                        others.Sample(proc.Pid, gpu.DedicatedByPid);
                        session.AddOthers(others.Now);
                        othersAt = DateTime.Now;
                    }
                    session.TakeLayer(s);
                    TakeTitle(s);
                    // The frames on the screen per frame of the game (frame generation): what GL0KK shows as FPS (the
                    // engine's from its switch, GL0KK_FRAME_GENERATION).
                    s.Shown = engineGame ? engineShownPerFrame : session.Log != null ? session.Log.Gfx.Shown() : 1;
                    session.Add(s);
                    ShowLive(s);
                    DiscordFps(session.Samples);
                }
            }
            if (session.Log != null)
            {
                messages.Lines = session.Log.Messages;
                messages.Invalidate();
            }
            if (session.Ended && DateTime.Now >= finishAt) FinishSession();
            else if (current == "saves" && (DateTime.Now.Second % 10) == 0) RefreshSaves();
        }

        DateTime idleAt = DateTime.MinValue;
        string ramHint = "";
        static readonly Dictionary<int, double> noCard = new Dictionary<int, double>();

        static bool Mine(string name)
        {
            return string.Equals(name, System.Diagnostics.Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase) || name.StartsWith("Foxhound Monitor", StringComparison.Ordinal);
        }

        /// Before the game: how much RAM is free and which programs hold the most (the game stutters when Windows has
        /// to page; Discord, browsers and chat apps were the biggest on this PC). Every 5 s while the window shows.
        void IdleCheck()
        {
            if (WindowState == FormWindowState.Minimized || !Visible || (DateTime.Now - idleAt).TotalSeconds < 5) return;
            idleAt = DateTime.Now;
            FM.Native.MemoryStatus m = new FM.Native.MemoryStatus();
            m.Length = (uint)Marshal.SizeOf(typeof(FM.Native.MemoryStatus));
            if (!FM.Native.GlobalMemoryStatusEx(ref m)) return;
            double free = m.AvailPhys / 1073741824.0, total = m.TotalPhys / 1073741824.0;
            double commit = (m.TotalPageFile - m.AvailPageFile) / 1073741824.0, limit = m.TotalPageFile / 1073741824.0;
            others.Sample(0, noCard);
            List<FM.OtherNow> big = others.Now.Where(o => o.CommitMb >= 600 && !Mine(o.Name)).Take(5).ToList();
            lRam.Set(FM.Util.F(free, 1) + " GB free", "of " + FM.Util.F(total, 0) + " GB · commit " + FM.Util.F(commit, 0) + "/" + FM.Util.F(limit, 0) + " GB", free < 4 ? Gl.Bad : free < 8 ? Gl.Warn : Gl.Good);
            List<FM.LogLine> lines = new List<FM.LogLine>();
            lines.Add(new FM.LogLine("Biggest programs now:", 1));
            foreach (FM.OtherNow o in big) lines.Add(new FM.LogLine(o.Name + ": " + FM.Util.Size(o.CommitMb), o.CommitMb >= 2048 ? 2 : 1));
            if (lastSession == null) { messages.Lines = lines; messages.Invalidate(); }
            string names = string.Join(", ", big.Take(2).Select(o => o.Name + " (" + FM.Util.Size(o.CommitMb) + ")").ToArray());
            string before = ramHint;
            ramHint = free < 6 ? "Tip: only " + FM.Util.F(free, 1) + " GB RAM free" + (names.Length > 0 ? " – closing " + names : " – closing big programs") + " helps against stutter." : "";
            if (lastSession == null) why.Show(ramHint.Length > 0 ? ramHint : "Ready: " + FM.Util.F(free, 0) + " GB RAM free.", ramHint.Length > 0 ? Gl.Warn : Gl.Good);
            if (game == null && !preparing && (hero.Status.Length == 0 || hero.Status == before)) Say(ramHint, Gl.Warn);
            FillRamTile();
            RefreshChips();
        }

        /// GL0KK 1.4.6: the frame rate in Discord's status (DiscordStatus.cs), as GL0KK shows it (frames on the screen,
        /// frame generation's counted), over the last half minute since the game's window showed (not the engine's hidden
        /// preparation); until there are 10 such seconds the status keeps the start page's estimate.
        void DiscordFps(List<FM.Sample> all)
        {
            if (!discordShown || window == IntPtr.Zero || all == null) return;
            double sum = 0, shown = 1;
            int n = 0;
            for (int i = Math.Max(0, all.Count - 30); i < all.Count; i++)
            {
                FM.Sample x = all[i];
                if (x.At < discordFpsFrom || double.IsNaN(x.Fps) || x.Fps <= 0) continue;
                double f = x.Shown > 1 ? x.Shown : 1;
                sum += x.Fps * f;
                shown = f;
                n++;
            }
            if (n >= 10) DiscordStatus.SetState(DiscordStatus.FpsLine(sum / n, shown, false));
        }

        /// The frame rate from the game's title for a second the log has none for.
        void TakeTitle(FM.Sample s)
        {
            if (!double.IsNaN(s.Fps)) { s.FpsFrom = "Log"; return; }
            double fps, ms, draws, still;
            if (!proc.Title(out fps, out ms, out draws, out still) || still >= 3.5) return;
            s.Fps = fps;
            s.MsFrame = ms;
            if (double.IsNaN(s.Draws)) s.Draws = draws;
            s.FpsFrom = "Titel";
            session.TitleSeconds++;
        }

        void Begin(FM.ProcWatch found)
        {
            proc = found;
            proc.FollowTitle();
            others.Prime();
            othersAt = DateTime.Now;
            session = new FM.Session(found.Pid, found.Name, true);
            session.Profile = ChosenSave();
            marks = 0;
            graph.Samples = session.Samples;
            liveState.Show("● Game running – recording since " + session.Start.ToString("HH:mm:ss"), Gl.Good);
            nav["live"].Badge = "LIVE";
            nav["live"].Invalidate();
        }

        void EndSession()
        {
            session.Ended = true;
            session.End = DateTime.Now;
            session.HasExitCode = proc.HasExitCode;
            session.ExitCode = proc.ExitCode;
            finishAt = DateTime.Now.AddSeconds(6);
            if (overlay != null) overlay.Hide();
            liveState.Show("Game ended – analysing …", Gl.Warn);
            nav["live"].Badge = "";
            nav["live"].Invalidate();
        }

        void FinishSession()
        {
            if (session.Log == null)
            {
                string path = FM.LogWatch.Find(session.Start);
                if (path != null) session.Log = new FM.LogWatch(path);
            }
            if (session.Log != null) session.Log.Poll();
            session.CrashFile = FM.CrashLog.Of(session.Pid);
            session.Events = FM.EventScan.Between(session.Start.AddSeconds(-30), DateTime.Now);
            session.Finished = true;
            string text = FM.Report.Build(session);
            try { File.WriteAllText(session.ReportPath, text, new UTF8Encoding(false)); }
            catch (Exception) { }
            FM.Saves.Record(session);
            session.Dispose();
            if (proc != null) { proc.Dispose(); proc = null; }
            lastSession = session;
            session = null;
            finishAt = DateTime.MaxValue;
            bool bad = lastSession.Bad;
            liveState.Show(bad ? "CRASH / ERROR detected – report saved" : "Session ended – report saved", bad ? Gl.Bad : Gl.Good);
            why.Show(bad ? "The game crashed or ended with an error. The report says how: “Report”." : "Session ended. The tiles show the last second; the report is under “Report”.", bad ? Gl.Bad : Gl.Good);
            RefreshHome();
            RefreshSaves();
            if (bad)
            {
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
                new FM.ShareDialog("GL0KK – report (crash)", text, lastSession.ReportPath).Show(this);
            }
        }

        void AddMark()
        {
            if (session == null || session.Ended) { why.Show("Marking works only while the game runs.", Gl.Sub); return; }
            marks++;
            session.Mark("Marker " + marks);
            markedUntil = DateTime.Now.AddSeconds(3);
            why.Show("✓ Marker " + marks + " set (" + FM.Util.Clock((DateTime.Now - session.Start).TotalSeconds) + ").", Gl.Good);
        }

        void ShowReport()
        {
            string text = null, file = null;
            if (session != null) text = FM.Report.Build(session);
            else if (lastSession != null) { file = lastSession.ReportPath; text = File.Exists(file) ? File.ReadAllText(file) : FM.Report.Build(lastSession); }
            else
            {
                try
                {
                    string newest = Directory.Exists(FM.Program.OutDir) ? Directory.GetFiles(FM.Program.OutDir, "bericht-*.txt").OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault() : null;
                    if (newest != null) { file = newest; text = File.ReadAllText(newest); }
                }
                catch (Exception) { }
            }
            if (text == null) { MessageBox.Show(this, "No report yet: it is made once the game has run.", "GL0KK"); return; }
            using (FM.ShareDialog d = new FM.ShareDialog("GL0KK – report", text, file)) d.ShowDialog(this);
        }

        /// One second on the page and in the overlay (as Foxhound Monitor shows it).
        void ShowLive(FM.Sample s)
        {
            List<FM.Sample> all = session.Samples;
            bool layer = session.Log != null && session.Log.RecordsSeen > 0, titled = s.FpsFrom == "Titel";
            // FPS and frame times as on the screen (f: frames shown per frame of the game); colours by the game's own.
            double f = s.Shown > 1 ? s.Shown : 1;
            lFps.Set(FM.Util.F(s.Fps * f, 0), FM.Util.F(s.MsFrame / f, 1) + " ms/frame" + (titled ? " (title)" : ""), Gl.ForFps(s.Fps));
            lTime.Set(double.IsNaN(s.P99) ? "–" : FM.Util.F(s.P99 / f, 0) + " ms", "Median " + FM.Util.F(s.Median / f, 1) + " · max " + FM.Util.F(s.Longest / f, 0),
                double.IsNaN(s.P99) ? Gl.Sub : s.P99 > 50 ? Gl.Bad : s.P99 > 40 ? Gl.Warn : Gl.Good);
            double over50 = 0, over100 = 0;
            for (int i = Math.Max(0, all.Count - 60); i < all.Count; i++)
            {
                if (!all[i].Play) continue;
                if (!double.IsNaN(all[i].Over50)) over50 += all[i].Over50;
                if (!double.IsNaN(all[i].Over100)) over100 += all[i].Over100;
            }
            lStutter.Set(FM.Util.F(over50, 0), "over 50 ms · " + FM.Util.F(over100, 0) + " over 100 ms", over100 > 0 ? Gl.Bad : over50 > 10 ? Gl.Warn : Gl.Good);
            if (!layer && session.TitleSeconds > 0)
            {
                string missing = engineGame ? "not from the engine" : "only with log “Full”";
                lTime.Set("–", missing, Gl.Sub);
                lStutter.Set("–", missing, Gl.Sub);
            }
            string limit = s.Limit;
            lLimit.Set(limit.Length > 0 ? limit : "–", limit == "CPU" ? "CPU limits" : limit == "GPU" ? "GPU limits" : !double.IsNaN(s.Fps) && s.Fps >= 29 ? "target reached" : "nothing clear",
                limit == "CPU" ? Gl.Warn : limit == "GPU" ? Gl.A2 : Gl.Good);
            lCpu.Set(FM.Util.F(s.TopPct, 0) + " %", s.TopName.Length > 0 ? s.TopName : "–", !double.IsNaN(s.TopPct) && s.TopPct >= 90 ? Gl.Warn : Gl.Text);
            lGpu.Set(FM.Util.F(s.Gpu, 0) + " %", gpu.Ok ? "per layer " + FM.Util.F(s.CardBusy, 0) + " %" : "counters missing", !double.IsNaN(s.Gpu) && s.Gpu >= 95 ? Gl.Warn : Gl.Text);
            lVram.Set(FM.Util.Size(s.VramProcMb), "of " + FM.Util.F(FM.Hardware.VramGb, 0) + " GB", FM.Hardware.VramGb > 0 && s.VramProcMb / 1024 > FM.Hardware.VramGb * 0.92 ? Gl.Warn : Gl.Text);
            lRam.Set(FM.Util.Size(s.RamProcMb), FM.Util.Size(s.AvailMb) + " free · commit " + FM.Util.F(s.SysCommitMb / 1024, 0) + "/" + FM.Util.F(s.SysCommitLimitMb / 1024, 0) + " GB",
                s.SysCommitLimitMb > 0 && s.SysCommitMb > s.SysCommitLimitMb * 0.9 ? Gl.Bad : !double.IsNaN(s.AvailMb) && s.AvailMb < 1500 ? Gl.Warn : Gl.Text);

            string text;
            Color color = Gl.Sub;
            if (double.IsNaN(s.Fps))
                text = session.Log == null ? "No frame data yet: no log and no FPS in the window title." : "No frame data yet (loading screen, or shaders are being prepared).";
            else if (!layer && s.Limit == "CPU") { text = string.Format(FM.Util.De, "CPU bottleneck: the thread “{0}” runs at {1} % (details only with log “Full”).", s.TopName, FM.Util.F(s.TopPct, 0)); color = Gl.Warn; }
            else if (!layer) text = engineGame ? "FPS from the engine (its window's title)." : "FPS from the window title – for frame times and stutter: System → Log “Full”.";
            else if (s.Limit == "CPU") { text = string.Format(FM.Util.De, "CPU bottleneck: the submit thread prepares {0} ms per frame (copies {1} ms, {2} MB), the card waits {3} ms.", FM.Util.F(s.PrepMs, 1), FM.Util.F(s.CopyMs, 1), FM.Util.F(s.CopyMb, 0), FM.Util.F(s.BehindMs, 1)); color = Gl.Warn; }
            else if (s.Limit == "GPU") { text = string.Format(FM.Util.De, "GPU bottleneck: the submit thread waits {0} ms per frame for the card ({1} % busy per layer).", FM.Util.F(s.StoodMs, 1), FM.Util.F(s.CardBusy, 0)); color = Gl.A2; }
            else if (s.Fps >= 29) { text = "No bottleneck: the frame rate is at its target."; color = Gl.Good; }
            else text = "No clear bottleneck in this second.";
            bool full = !double.IsNaN(s.SysCommitLimitMb) && s.SysCommitMb > s.SysCommitLimitMb * 0.9;
            if (full || (!double.IsNaN(s.AvailMb) && s.AvailMb < 1500))
            {
                string topOthers = string.Join(", ", others.Now.Where(o => o.CommitMb >= 1024).Take(2).Select(o => o.Name + " " + FM.Util.Size(o.CommitMb)).ToArray());
                text = (full ? string.Format(FM.Util.De, "Memory almost full ({0} of {1} GB committed)", FM.Util.F(s.SysCommitMb / 1024, 0), FM.Util.F(s.SysCommitLimitMb / 1024, 0))
                    : "RAM almost full (" + FM.Util.Size(s.AvailMb) + " free)") + ": Windows is paging, that stutters." + (topOthers.Length > 0 ? " Biggest others: " + topOthers + "." : "");
                color = Gl.Bad;
            }
            if (DateTime.Now < markedUntil) text = "✓ Marker set – " + text;
            if (menu != null && menu.Visible) menu.ShowLive(s.Fps, s.MsFrame, s.Limit, s.T, f);
            why.Show(text, color);
            gfx.Show(GfxText(), Gl.Sub);
            graph.Samples = all;
            graph.Invalidate();

            // (not while the engine's window is still hidden: its pipelines are being made, the launcher shows them)
            IntPtr gw = overlayOn && overlay != null ? proc.Window() : IntPtr.Zero;
            if (overlayOn && overlay != null && engineGame && gw == IntPtr.Zero) { if (overlay.Visible) overlay.Hide(); }
            else if (overlayOn && overlay != null)
            {
                IntPtr w = gw;
                Screen screen = w != IntPtr.Zero ? Screen.FromHandle(w) : Screen.PrimaryScreen;
                string first = "FPS " + FM.Util.F(s.Fps * f, 0) + "  " + FM.Util.F(s.MsFrame / f, 1) + " ms" + (double.IsNaN(s.P99) ? "" : "  p99 " + FM.Util.F(s.P99 / f, 0) + " ms");
                string second = "CPU thread " + FM.Util.F(s.TopPct, 0) + " %  GPU " + FM.Util.F(s.Gpu, 0) + " %" + (s.Limit.Length > 0 ? "  · bottleneck " + s.Limit : "");
                string third = "VRAM " + FM.Util.F(s.VramProcMb / 1024, 1) + "/" + FM.Util.F(FM.Hardware.VramGb, 0) + " GB  RAM " + FM.Util.F(s.RamProcMb / 1024, 1) + " GB";
                List<string> lines = new List<string> { first, second, third };
                List<Color> colors = new List<Color> { FM.Theme.ForFps(s.Fps), !double.IsNaN(s.TopPct) && s.TopPct >= 90 ? FM.Theme.Warn : FM.Theme.Fore, FM.Theme.Muted };
                if (DateTime.Now < markedUntil) { lines.Add("✓ marked"); colors.Add(FM.Theme.Good); }
                if (!overlay.Visible) overlay.Show();
                overlay.SetLines(lines.ToArray(), colors.ToArray(), screen);
            }
        }

        string GfxText()
        {
            if (session == null || session.Log == null) return "";
            FM.GfxStats g = session.Log.Gfx;
            List<string> parts = new List<string>();
            if (g.Looks.Count > 0) parts.Add(g.NoRoomNow ? "Textures: NO ROOM, new ones wait" : "Textures: room ok");
            if (!double.IsNaN(g.BudgetNow)) parts.Add("Windows gives the game " + FM.Util.Size(g.BudgetNow) + " of " + FM.Util.F(FM.Hardware.VramGb, 0) + " GB video memory");
            if (g.PressureNow) parts.Add("RAM brake for textures on (under 3 GB free)");
            if (!double.IsNaN(g.DroppedNow)) parts.Add("without pipeline " + FM.Util.F(g.DroppedNow, 0) + "/frame");
            return parts.Count == 0 ? "" : "Graphics check: " + string.Join(" · ", parts.ToArray());
        }

        // ---------- a page into a PNG (--snapshot) ----------

        public bool RenderTo(string path, string which)
        {
            if (which == "ram")
            {
                List<BigProgram> demo = new List<BigProgram>();
                string[] names = { "opera", "Discord", "claude", "Spotify" };
                double[] mb = { 3480, 2870, 1840, 410 };
                for (int i = 0; i < names.Length; i++) { BigProgram b = new BigProgram(); b.Name = names[i]; b.Mb = mb[i]; b.Kind = Ram.KindOf(names[i]); b.Browser = b.Kind == RamKind.Browser; b.Windows.Add(0); demo.Add(b); }
                using (RamDialog d = new RamDialog(demo, 22.4, Ram.GameNeedGb(false), false))
                {
                    d.StartPosition = FormStartPosition.Manual;
                    d.Location = new Point(-32000, -32000);
                    d.Show();
                    Application.DoEvents();
                    d.Refresh();
                    using (Bitmap bmp = new Bitmap(d.Width, d.Height))
                    {
                        d.DrawToBitmap(bmp, new Rectangle(0, 0, d.Width, d.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    d.Hide();
                }
                return true;
            }
            if (which == "news" || which == "vehicles" || which == "vehicles-off")
            {
                using (Form d = which == "news" ? (Form)new NewsDialog() : new VehicleKeysDialog(which == "vehicles", null)) SnapDialog(d, path);
                return true;
            }
            if (which == "grafik-up" || which == "grafik-fg")
            {
                Choice c = which == "grafik-up" ? upChoice : fgChoice;
                using (ContextMenuStrip menu = c.Menu())
                {
                    menu.Show(new Point(-32000, -32000));
                    Application.DoEvents();
                    menu.Refresh();
                    using (Bitmap bmp = new Bitmap(menu.Width, menu.Height))
                    {
                        menu.DrawToBitmap(bmp, new Rectangle(0, 0, menu.Width, menu.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    menu.Close();
                }
                return true;
            }
            if (which == "menu")
            {
                using (GameMenu m = new GameMenu())
                {
                    m.Location = new Point(-32000, -32000);
                    m.Fill(true, 2, 1.5);
                    m.SetKeys(PcLayout);
                    m.ShowLive(46, 21.7, "CPU", 2520);
                    m.Show();
                    Application.DoEvents();
                    m.Refresh();
                    using (Bitmap b = new Bitmap(m.Width, m.Height))
                    {
                        m.DrawToBitmap(b, new Rectangle(0, 0, m.Width, m.Height));
                        b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    m.Hide();
                }
                return true;
            }
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            ShowInTaskbar = false;
            Show();
            if (which == "start-update")
            {
                // the start page as when the owner's newest release is newer (nothing is fetched)
                update = new UpdateInfo();
                update.Version = "9.9";
                update.Notes.Add("Example");
                which = "start";
            }
            Go(which);
            if (which == "live") Demo();
            if (which == "prepare")
            {
                preparing = true;
                hero.Head = "Preparing …";
                hero.ProgressHead = "Translating shaders";
                hero.ProgressText = "12,345 of about 25,758 shaders, 95 s. Once per version and set of switches.";
                hero.Progress = 0.48;
                cancel.Visible = true;
                skip.Visible = true;
                RefreshHome();
            }
            Application.DoEvents();
            Refresh();
            Application.DoEvents();
            try
            {
                using (Bitmap b = new Bitmap(Width, Height))
                {
                    DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
                    b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                return true;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return false;
            }
            finally { Hide(); }
        }

        public void TrialRun(string path, int seconds)
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            ShowInTaskbar = false;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = seconds * 1000;
            t.Tick += delegate
            {
                t.Stop();
                Go("live");
                Refresh();
                try
                {
                    using (Bitmap b = new Bitmap(Width, Height))
                    {
                        DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
                        b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    StringBuilder o = new StringBuilder();
                    o.AppendLine("Recording ready: " + recording + " · GPU counters: " + (gpu != null && gpu.Ok) + " · Overlay: " + (overlay != null));
                    o.AppendLine("Status: " + liveState.Text);
                    o.AppendLine("Line: " + why.Text);
                    o.AppendLine("RAM tile: " + lRam.Value + " / " + lRam.Note);
                    foreach (FM.LogLine l in messages.Lines) o.AppendLine("Message: " + l.Text);
                    o.AppendLine("Home note: " + hero.Status);
                    File.WriteAllText(path + ".txt", o.ToString(), new UTF8Encoding(false));
                }
                catch (Exception e) { try { File.WriteAllText(path + ".txt", "ERROR: " + e); } catch (Exception) { } }
                Close();
            };
            Shown += delegate { StartLive(); t.Start(); };
            Application.Run(this);
        }

        /// Made-up numbers for a snapshot of the Live page.
        void Demo()
        {
            List<FM.Sample> list = new List<FM.Sample>();
            Random r = new Random(7);
            for (int i = 0; i < 180; i++)
            {
                FM.Sample s = new FM.Sample();
                s.T = i;
                s.Fps = 44 + 6 * Math.Sin(i / 9.0) + r.NextDouble() * 4 - (i > 120 && i < 132 ? 14 : 0);
                list.Add(s);
            }
            graph.Samples = list;
            liveState.Show("● Game running – recording since 23:12:05 (example)", Gl.Good);
            nav["live"].Badge = "LIVE";
            lFps.Set("46", "21.7 ms/frame", Gl.Good);
            lTime.Set("38 ms", "Median 21.5 · max 61", Gl.Good);
            lStutter.Set("3", "over 50 ms · 0 over 100 ms", Gl.Good);
            lLimit.Set("CPU", "CPU limits", Gl.Warn);
            lCpu.Set("88 %", "submit", Gl.Text);
            lGpu.Set("71 %", "per layer 64 %", Gl.Text);
            lVram.Set("11.9 GB", "of 16 GB", Gl.Text);
            lRam.Set("9.8 GB", "4.1 GB free · commit 31/58 GB", Gl.Text);
            why.Show("CPU bottleneck: the submit thread prepares 31.2 ms per frame (copies 14.8 ms, 412 MB), the card waits 6.1 ms. (example)", Gl.Warn);
            gfx.Show("Graphics check: Textures: room ok · Windows gives the game 13.3 GB of 16 GB video memory", Gl.Sub);
            messages.Lines = new List<FM.LogLine> { new FM.LogLine("FSR 3 frame generation: its context was made", 1), new FM.LogLine("texture pool: 412 MB moved", 1), new FM.LogLine("draws without a pipeline: 3", 2) };
        }
    }
}
